using Wreq.Core;
using Wreq.Infrastructure;

namespace Wreq.Api.Commands;

/// <summary>Runs one command and ends, without starting the web server.</summary>
public static class CommandLine
{
    public const int Done = 0;
    public const int Failed = 1;
    public const int UsedWrongly = 2;

    private const string File = "file";

    private static readonly Command[] _commands =
    [
        new("add-user", ["email", "name"], "Add a user. Asks for the password", UserCommands.AddAsync),
        new("set-password", ["email"], "Give a user a new password, which ends their sign-ins", UserCommands.SetPasswordAsync),
        new("deactivate-user", ["email"], "Make a user inactive: they are signed out, and their tokens stop", UserCommands.DeactivateAsync),
        new("activate-user", ["email"], "Make a user active again, with the tokens of their agents", UserCommands.ActivateAsync),
        new("copy-users", ["older database"], "Take over users and tokens, after the database was made again", UserCommands.CopyAsync),
        new("seed-workflow", [File], "Store a workflow file, unless it is the same as the latest version", SeedCommands.SeedWorkflowAsync),
        new("seed-data", [File], "Create a project with its items and links from a seed file", SeedCommands.SeedDataAsync),
        new("export-project", ["project key", "folder"], "Write a project with its workflow as seed files", SeedCommands.ExportAsync)
        {
            NeedsDatabase = true,
        },
    ];

    private delegate Task<Result<string>> Run(IServiceProvider services, ITerminal terminal, string[] values, CancellationToken ct);

    public static async Task<int> RunAsync(string[] args, ITerminal terminal, CancellationToken ct)
    {
        var command = _commands.SingleOrDefault(c => c.Name == args[0]);

        // Settings can be given like to the web server, for example --ConnectionStrings:Wreq="Data Source=other.db".
        var settings = args.Where(arg => arg.StartsWith("--", StringComparison.Ordinal)).ToArray();
        var values = args[1..].Where(arg => !settings.Contains(arg)).ToArray();
        if (command is null || values.Length != command.Values.Length)
        {
            await terminal.Error.WriteLineAsync(command is null ? $"There is no command '{args[0]}'." : "This command is used like this:");
            foreach (var shown in command is null ? _commands : [command])
            {
                await terminal.Error.WriteLineAsync($"  {shown.Usage}\n      {shown.Help}");
            }

            return UsedWrongly;
        }

        // Before anything else, so that a typing mistake makes no database.
        if (command.Values is [File] && !System.IO.File.Exists(values[0]))
        {
            await terminal.Error.WriteLineAsync($"There is no file {Path.GetFullPath(values[0])}.");
            return UsedWrongly;
        }

        var builder = WreqApp.CreateBuilder(settings);
        builder.Logging.ClearProviders();
        await using var app = builder.Build();
        await using var scope = app.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;

        var database = services.GetRequiredService<DatabaseFile>().Path;
        if (command.NeedsDatabase && !System.IO.File.Exists(database))
        {
            await terminal.Error.WriteLineAsync($"There is no database {database}.");
            return UsedWrongly;
        }

        var ready = await services.GetRequiredService<DatabaseSetup>().EnsureReadyAsync(ct);
        var result = ready.IsSuccess ? await command.Run(services, terminal, values, ct) : ready.Error;
        if (!result.IsSuccess)
        {
            await terminal.Error.WriteLineAsync(Describe(result.Error));
            return Failed;
        }

        await terminal.Out.WriteLineAsync(result.Value);
        await terminal.Out.WriteLineAsync($"Database: {database}");
        return Done;
    }

    private static string Describe(Error error) => string.Join(
        '\n',
        [error.Message, .. (error.Problems ?? new Dictionary<string, string[]>())
            .SelectMany(place => place.Value.Select(message => $"  {place.Key}: {message}"))]);

    private sealed record Command(string Name, string[] Values, string Help, Run Run)
    {
        /// <summary>The command only reads, so a new and empty database would be of no use.</summary>
        public bool NeedsDatabase { get; init; }

        public string Usage => string.Join(' ', [Name, .. Values.Select(value => $"<{value}>")]);
    }
}
