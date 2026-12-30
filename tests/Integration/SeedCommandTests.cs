using Microsoft.Extensions.DependencyInjection;
using Wreq.Api.Commands;
using Wreq.Core;
using Wreq.Core.Items;
using Wreq.Core.Projects;
using Wreq.Core.Seeding;
using Wreq.Core.Users;
using Wreq.Core.Workflows;
using Wreq.Infrastructure;
using Wreq.Infrastructure.Persistence;

namespace Wreq.IntegrationTests;

/// <summary>The seed-workflow and seed-data commands with the real services and a real SQLite file, as <c>dotnet run</c> runs them.</summary>
public sealed class SeedCommandTests : IDisposable
{
    private static readonly SeedDefinition Example = Parse("wreq");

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
            .AddSingleton<ICurrentUser>(new FixedCurrentUser(SeedUser.Reference))
            .BuildServiceProvider();
        using var scope = _services.CreateScope();
        DatabaseSetup.CreateOrCheck(scope.ServiceProvider.GetRequiredService<WreqDbContext>());
    }

    public void Dispose()
    {
        _services.Dispose();
        _output.Dispose();
        _error.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    private static string ExamplePath(string project, string file) => Path.Combine(AppContext.BaseDirectory, "examples", project, file);

    private static SeedDefinition Parse(string project) =>
        SeedParser.Parse(File.ReadAllText(ExamplePath(project, "seed.yaml")), name => File.ReadAllText(ExamplePath(project, name))).Value!;

    /// <summary>Writes a file of the wreq example (optionally changed) to the test folder, with the documents it names, and returns its path.</summary>
    private string Write(string example, Func<string, string>? change = null)
    {
        foreach (var document in Directory.EnumerateFiles(ExamplePath("wreq", ""), "*.md", SearchOption.AllDirectories))
        {
            var copy = Path.Combine(_folder, Path.GetRelativePath(ExamplePath("wreq", ""), document));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(document, copy, overwrite: true);
        }

        var text = File.ReadAllText(ExamplePath("wreq", example));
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
        Assert.Contains("Workflow wreq version 1 (created).", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Seed_workflow_again_with_the_same_file_creates_no_new_version()
    {
        await SeedWorkflowAsync();

        var exit = await SeedWorkflowAsync();

        Assert.Equal(0, exit);
        Assert.Equal((1, 0, 0, 0), Count());
        Assert.Contains("Workflow wreq version 1 (unchanged", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Seed_workflow_with_an_invalid_file_stores_nothing()
    {
        var exit = await RunAsync(SeedCommands.Workflow, Write("workflow.yaml", w => w.Replace("schemaVersion: 2", "schemaVersion: 9", StringComparison.Ordinal)));

        Assert.Equal(1, exit);
        Assert.Equal((0, 0, 0, 0), Count());
        Assert.Contains("schemaVersion: Unsupported schema version 9", _error.ToString(), StringComparison.Ordinal);
    }

    // AC-72
    [Fact]
    public async Task Seed_data_after_seed_workflow_creates_the_example_project()
    {
        await SeedWorkflowAsync();

        var exit = await RunAsync(SeedCommands.Data, Write("seed.yaml"));

        Assert.Equal(0, exit);
        Assert.Equal((1, 1, Example.Items.Count, Example.Links.Count), Count());
        Assert.Contains($"Seeded project WREQ (created), pinned to workflow wreq version 1: {Example.Items.Count} items, {Example.Links.Count} links.", _output.ToString(), StringComparison.Ordinal);
        using var scope = _services.CreateScope();
        var items = (await scope.ServiceProvider.GetRequiredService<IItemService>().ListAsync("WREQ", ItemSearch.All)).Value!;
        Assert.All(items, i => Assert.Equal((SeedUser.Reference, SeedUser.Reference), (i.CreatedBy, i.UpdatedBy)));
    }

    // AC-75
    [Fact]
    public async Task The_text_of_a_document_comes_from_its_file()
    {
        await SeedWorkflowAsync();

        await RunAsync(SeedCommands.Data, Write("seed.yaml"));

        using var scope = _services.CreateScope();
        var documents = (await scope.ServiceProvider.GetRequiredService<IItemService>().ListAsync("WREQ", ItemSearch.All with { Kind = ItemKind.Document })).Value!;
        Assert.Contains(
            (await File.ReadAllTextAsync(ExamplePath("wreq", "docs/architecture.md"))).TrimEnd(),
            documents.Select(d => d.Fields["text"].MarkdownValue));
    }

    [Fact]
    public async Task A_seed_whose_document_is_missing_stores_nothing()
    {
        await SeedWorkflowAsync();
        var seed = Write("seed.yaml");
        File.Delete(Path.Combine(_folder, "docs", "architecture.md"));

        var exit = await RunAsync(SeedCommands.Data, seed);

        Assert.Equal(1, exit);
        Assert.Equal((1, 0, 0, 0), Count());
        Assert.Contains("text.file: 'docs/architecture.md' does not exist", _error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Both_example_projects_fit_in_one_database()
    {
        var ui = Parse("wreq-ui");

        foreach (var project in new[] { "wreq", "wreq-ui" })
        {
            Assert.Equal(0, await RunAsync(SeedCommands.Workflow, ExamplePath(project, "workflow.yaml")));
            Assert.Equal(0, await RunAsync(SeedCommands.Data, ExamplePath(project, "seed.yaml")));
        }

        Assert.Equal("", _error.ToString());
        Assert.Equal((2, 2, Example.Items.Count + ui.Items.Count, Example.Links.Count + ui.Links.Count), Count());
        Assert.Contains($"Seeded project WREQUI (created), pinned to workflow wreq-ui version 1: {ui.Items.Count} items, {ui.Links.Count} links.", _output.ToString(), StringComparison.Ordinal);
    }

    // AC-73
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
            await scope.ServiceProvider.GetRequiredService<IProjectService>().CreateAsync(new CreateProject("WREQ", "wreq", "wreq", 1));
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
