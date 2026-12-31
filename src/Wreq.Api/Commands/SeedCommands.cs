using Wreq.Core;
using Wreq.Core.Seeding;
using Wreq.Infrastructure.Seeding;

namespace Wreq.Api.Commands;

/// <summary>Each command returns what it has done, in words. That the file exists was checked before.</summary>
internal static class SeedCommands
{
    public static async Task<Result<string>> SeedWorkflowAsync(
        IServiceProvider services, ITerminal terminal, string[] values, CancellationToken ct)
    {
        var file = await ReadAsync(values[0], ct);
        if (!file.IsSuccess)
        {
            return file.Error;
        }

        var seeded = await services.GetRequiredService<ISeedService>().SeedWorkflowAsync(file.Value, ct);
        if (!seeded.IsSuccess)
        {
            return seeded.Error;
        }

        var (workflow, isNew) = seeded.Value;
        return isNew
            ? $"The workflow '{workflow.Name}' was stored as version {workflow.Version}."
            : $"The workflow '{workflow.Name}' is unchanged: the file is the same as version {workflow.Version}.";
    }

    public static async Task<Result<string>> SeedDataAsync(
        IServiceProvider services, ITerminal terminal, string[] values, CancellationToken ct)
    {
        var file = await ReadAsync(values[0], ct);
        if (!file.IsSuccess)
        {
            return file.Error;
        }

        var folder = new SeedFolder(Path.GetDirectoryName(Path.GetFullPath(values[0]))!);
        var seeded = await services.GetRequiredService<ISeedService>().SeedDataAsync(file.Value, folder, ct);
        return seeded.IsSuccess
            ? $"The project {seeded.Value.ProjectKey} was {(seeded.Value.IsNew ? "created" : "filled")}, "
                + $"with {seeded.Value.Items} items and {seeded.Value.Links} links."
            : seeded.Error;
    }

    private static async Task<Result<ReadOnlyMemory<byte>>> ReadAsync(string path, CancellationToken ct)
    {
        try
        {
            return new ReadOnlyMemory<byte>(await File.ReadAllBytesAsync(path, ct));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new Error(ErrorKind.Invalid, "file.notReadable", $"The file cannot be read: {e.Message}");
        }
    }
}
