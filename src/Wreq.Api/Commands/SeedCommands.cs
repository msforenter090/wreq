using Microsoft.EntityFrameworkCore;
using Wreq.Core.Common;
using Wreq.Core.Seeding;
using Wreq.Core.Workflows;
using Wreq.Infrastructure.Persistence;

namespace Wreq.Api.Commands;

/// <summary>
/// Commands that fill the database and exit, without starting the web server:
/// <list type="bullet">
/// <item><c>dotnet run --project src/Wreq.Api -- seed-workflow &lt;workflow.yaml&gt;</c>: uploads a workflow file, like <c>POST /workflows</c>.</item>
/// <item><c>dotnet run --project src/Wreq.Api -- seed-data &lt;seed.yaml&gt;</c>: creates a project on a stored workflow, with its items and links,
/// in one transaction, so a failing seed leaves nothing behind. Files it names, such as Markdown documents, are read from its own folder.</item>
/// </list>
/// </summary>
public static class SeedCommands
{
    public const string Workflow = "seed-workflow";

    public const string Data = "seed-data";

    /// <summary>
    /// True when the first argument is a command word rather than a host option (<c>--urls ...</c>, <c>/urls ...</c>, <c>urls=...</c>).
    /// Unknown words count too, so a mistyped command gets the usage message instead of starting the web server.
    /// </summary>
    public static bool IsCommand(IReadOnlyList<string> args) =>
        args is [var first, ..] && !first.StartsWith('-') && !first.StartsWith('/') && !first.Contains('=', StringComparison.Ordinal);

    /// <param name="args">The command name, then its arguments.</param>
    /// <returns>The process exit code: 0 when done, 1 when the command failed, 2 when it was used wrongly.</returns>
    public static async Task<int> RunAsync(
        IServiceProvider services,
        IReadOnlyList<string> args,
        TextWriter output,
        TextWriter error,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);

        if (args is not [Workflow or Data, _])
        {
            await error.WriteLineAsync($"""
                Usage: {Workflow} <workflow file>
                       {Data} <seed file>
                       {UserCommands.Add} <email> <name>
                       {UserCommands.SetPassword} | {UserCommands.Deactivate} | {UserCommands.Activate} <email>
                       {UserCommands.Copy} <older database>
                """);
            return 2;
        }

        var path = Path.GetFullPath(args[1]);
        if (!File.Exists(path))
        {
            await error.WriteLineAsync($"File not found: {path}");
            return 2;
        }

        var yaml = await File.ReadAllTextAsync(path, ct);
        using var scope = services.CreateScope();
        return args[0] == Workflow
            ? await SeedWorkflowAsync(scope.ServiceProvider, yaml, output, error, ct)
            : await SeedDataAsync(scope.ServiceProvider, yaml, Path.GetDirectoryName(path)!, output, error, ct);
    }

    private static async Task<int> SeedWorkflowAsync(IServiceProvider services, string yaml, TextWriter output, TextWriter error, CancellationToken ct)
    {
        var result = await services.GetRequiredService<IWorkflowService>().UploadAsync(yaml, ct);
        if (!result.IsSuccess)
        {
            await WriteAsync(error, result.Error!);
            return 1;
        }

        var uploaded = result.Value!;
        await output.WriteLineAsync(
            $"Workflow {uploaded.Workflow.Name} version {uploaded.Workflow.Version} " +
            (uploaded.Created ? "(created)." : "(unchanged: the file is the same as the latest version)."));
        await WriteDatabaseAsync(services, output);
        return 0;
    }

    private static async Task<int> SeedDataAsync(
        IServiceProvider services, string yaml, string folder, TextWriter output, TextWriter error, CancellationToken ct)
    {
        var seed = SeedParser.Parse(yaml, name => Path.Combine(folder, name) is var file && File.Exists(file) ? File.ReadAllText(file) : null);
        if (!seed.IsSuccess)
        {
            await WriteAsync(error, seed.Error!);
            return 1;
        }

        var db = services.GetRequiredService<WreqDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var result = await services.GetRequiredService<ISeedService>().SeedAsync(seed.Value!, ct);
        if (!result.IsSuccess)
        {
            await transaction.RollbackAsync(ct);
            await WriteAsync(error, result.Error!);
            if (result.Error!.Code == "workflow.notFound")
            {
                await error.WriteLineAsync($"Upload the workflow first: {Workflow} <workflow file>");
            }

            await error.WriteLineAsync("Nothing was stored.");
            return 1;
        }

        await transaction.CommitAsync(ct);
        var r = result.Value!;
        await output.WriteLineAsync(
            $"Seeded project {r.ProjectKey} ({(r.ProjectCreated ? "created" : "existing, was empty")}), " +
            $"pinned to workflow {r.WorkflowName} version {r.WorkflowVersion}: {r.Items} items, {r.Links} links.");
        await WriteDatabaseAsync(services, output);
        return 0;
    }

    private static async Task WriteDatabaseAsync(IServiceProvider services, TextWriter output)
    {
        var dataSource = services.GetRequiredService<WreqDbContext>().Database.GetDbConnection().DataSource;
        await output.WriteLineAsync($"Database: {(dataSource.Contains(":memory:", StringComparison.Ordinal) ? dataSource : Path.GetFullPath(dataSource))}");
    }

    internal static async Task WriteAsync(TextWriter writer, Error error)
    {
        await writer.WriteLineAsync($"{error.Code}: {error.Message}");
        foreach (var detail in error.Details ?? [])
        {
            await writer.WriteLineAsync($"  {detail.Path}: {detail.Message}");
        }
    }
}
