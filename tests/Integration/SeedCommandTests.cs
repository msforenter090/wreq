using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Wreq.Api.Commands;
using Wreq.Core;
using Wreq.Core.Projects;
using Wreq.Core.Seeding;
using Wreq.Infrastructure;
using Wreq.Infrastructure.Persistence;

namespace Wreq.IntegrationTests;

/// <summary>The seed-workflow and seed-data commands with the real services and a real SQLite file, as <c>dotnet run</c> runs them.</summary>
public sealed class SeedCommandTests : IDisposable
{
    private static readonly SeedDefinition Example =
        SeedParser.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "examples", "seed.yaml"))).Value!;

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"wreq-seed-{Guid.NewGuid():N}");
    private readonly ServiceProvider _services;
    private readonly StringWriter _output = new();
    private readonly StringWriter _error = new();

    public SeedCommandTests()
    {
        Directory.CreateDirectory(_folder);
        _services = new ServiceCollection()
            .AddWreqCore()
            .AddWreqInfrastructure($"Data Source={Path.Combine(_folder, "wreq.db")};Pooling=False")
            .BuildServiceProvider();
        using var scope = _services.CreateScope();
        scope.ServiceProvider.GetRequiredService<WreqDbContext>().Database.Migrate();
    }

    public void Dispose()
    {
        _services.Dispose();
        _output.Dispose();
        _error.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    /// <summary>Writes an example file (optionally changed) to the test folder and returns its path.</summary>
    private string Write(string example, Func<string, string>? change = null)
    {
        var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "examples", example));
        var path = Path.Combine(_folder, example);
        File.WriteAllText(path, change?.Invoke(text) ?? text);
        return path;
    }

    private Task<int> RunAsync(params string[] args) => SeedCommands.RunAsync(_services, args, _output, _error);

    private Task<int> SeedWorkflowAsync() => RunAsync(SeedCommands.Workflow, Write("workflow.yaml"));

    private (int Workflows, int Projects, int Items, int Links) Count()
    {
        using var scope = _services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<WreqDbContext>();
        return (db.Workflows.Count(), db.Projects.Count(), db.Items.Count(), db.Links.Count());
    }

    [Fact]
    public async Task Seed_workflow_uploads_the_example_workflow()
    {
        var exit = await SeedWorkflowAsync();

        Assert.Equal(0, exit);
        Assert.Equal((1, 0, 0, 0), Count());
        Assert.Contains("Workflow default version 1 (created).", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Seed_workflow_again_with_the_same_file_creates_no_new_version()
    {
        await SeedWorkflowAsync();

        var exit = await SeedWorkflowAsync();

        Assert.Equal(0, exit);
        Assert.Equal((1, 0, 0, 0), Count());
        Assert.Contains("Workflow default version 1 (unchanged", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Seed_workflow_with_an_invalid_file_stores_nothing()
    {
        var exit = await RunAsync(SeedCommands.Workflow, Write("workflow.yaml", w => w.Replace("schemaVersion: 2", "schemaVersion: 9", StringComparison.Ordinal)));

        Assert.Equal(1, exit);
        Assert.Equal((0, 0, 0, 0), Count());
        Assert.Contains("schemaVersion: Unsupported schema version 9", _error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Seed_data_after_seed_workflow_creates_the_example_project()
    {
        await SeedWorkflowAsync();

        var exit = await RunAsync(SeedCommands.Data, Write("seed.yaml"));

        Assert.Equal(0, exit);
        Assert.Equal((1, 1, Example.Items.Count, Example.Links.Count), Count());
        Assert.Contains($"Seeded project WREQ (created), pinned to workflow default version 1: {Example.Items.Count} items, {Example.Links.Count} links.", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Seed_data_without_the_workflow_says_to_upload_it_first()
    {
        var exit = await RunAsync(SeedCommands.Data, Write("seed.yaml"));

        Assert.Equal(1, exit);
        Assert.Equal((0, 0, 0, 0), Count());
        Assert.Contains("Upload the workflow first: seed-workflow <workflow file>", _error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Seed_data_again_is_refused_and_changes_nothing()
    {
        await SeedWorkflowAsync();
        var seed = Write("seed.yaml");
        await RunAsync(SeedCommands.Data, seed);

        var exit = await RunAsync(SeedCommands.Data, seed);

        Assert.Equal(1, exit);
        Assert.Equal((1, 1, Example.Items.Count, Example.Links.Count), Count());
        Assert.Contains("seed.projectNotEmpty", _error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failing_seed_data_leaves_nothing_behind()
    {
        await SeedWorkflowAsync();

        // An item in the middle breaks: the project and the items before it must all be rolled back.
        var exit = await RunAsync(SeedCommands.Data, Write("seed.yaml",
            s => s.Replace("title: Workflow edit does not affect existing project", "title: \"\"", StringComparison.Ordinal)));

        Assert.Equal(1, exit);
        Assert.Equal((1, 0, 0, 0), Count());
        Assert.Contains("items.AC-5.fields.title: Required.", _error.ToString(), StringComparison.Ordinal);
        Assert.Contains("Nothing was stored.", _error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Seed_data_fills_an_existing_empty_project_pinned_to_the_seed_workflow()
    {
        await SeedWorkflowAsync();
        using (var scope = _services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IProjectService>().CreateAsync(new CreateProject("WREQ", "wreq", "default", 1));
        }

        var exit = await RunAsync(SeedCommands.Data, Write("seed.yaml"));

        Assert.Equal(0, exit);
        Assert.Equal((1, 1, Example.Items.Count, Example.Links.Count), Count());
        Assert.Contains("(existing, was empty)", _output.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("seed-data")]
    [InlineData("seed-data a.yaml b.yaml")]
    [InlineData("seed-workflow missing.yaml")]
    [InlineData("seed missing.yaml")]
    public async Task Wrong_arguments_exit_with_2(string args)
    {
        Assert.Equal(2, await RunAsync(args.Split(' ', StringSplitOptions.RemoveEmptyEntries)));
        Assert.Equal((0, 0, 0, 0), Count());
    }

    [Theory]
    [InlineData("seed-workflow workflow.yaml", true)]
    [InlineData("seed-data seed.yaml", true)]
    [InlineData("seed seed.yaml", true)]
    [InlineData("seed-dta", true)]
    [InlineData("", false)]
    [InlineData("--urls http://localhost:5999", false)]
    [InlineData("/urls http://localhost:5999", false)]
    [InlineData("urls=http://localhost:5999", false)]
    public void Any_word_is_a_command_but_host_options_are_not(string args, bool expected) =>
        Assert.Equal(expected, SeedCommands.IsCommand(args.Split(' ', StringSplitOptions.RemoveEmptyEntries)));
}
