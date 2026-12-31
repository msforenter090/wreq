using Wreq.Core.Files;
using Wreq.Core.Seeding;

namespace Wreq.Infrastructure.Seeding;

/// <param name="folder">A full path.</param>
public sealed class SeedFolder(string folder) : ISeedFolder
{
    public async Task<(string? Text, string? Problem)> ReadTextAsync(string name, CancellationToken ct)
    {
        // On Windows a \ is between the parts too, and elsewhere it is part of a name. So the same file would not work everywhere.
        if (name.Length == 0 || name.Contains('\\') || name.Contains('\0') || Path.IsPathRooted(name))
        {
            return (null, $"'{name}' is no name of a file in the folder of the seed file, such as docs/architecture.md.");
        }

        var path = Path.GetFullPath(name, folder);
        var relative = Path.GetRelativePath(folder, path);
        var parts = relative.Split(Path.DirectorySeparatorChar);
        if (parts[0] == ".." || Path.IsPathRooted(relative))
        {
            return (null, $"'{name}' is outside of the folder of the seed file. It was not read.");
        }

        // A symbolic link can lead out of the folder, also one that is a folder on the way to the file.
        var current = folder;
        foreach (var part in parts)
        {
            current = Path.Combine(current, part);
            if (new FileInfo(current).LinkTarget is not null)
            {
                return (null, $"'{name}' goes through a symbolic link, which can lead out of the folder. It was not read.");
            }
        }

        if (!File.Exists(path))
        {
            return (null, $"There is no file '{name}' in the folder of the seed file.");
        }

        try
        {
            return TextFile.Decode(await File.ReadAllBytesAsync(path, ct)) is { } text
                ? (text, null)
                : (null, $"The file '{name}' is no text in UTF-8.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return (null, $"The file '{name}' cannot be read: {e.Message}");
        }
    }
}
