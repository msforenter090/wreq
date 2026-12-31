using System.Diagnostics.CodeAnalysis;
using System.Text;
using Wreq.Core.Files;
using Wreq.Core.Seeding;

namespace Wreq.Infrastructure.Seeding;

/// <param name="folder">A full path. To write, it does not have to exist.</param>
public sealed class SeedFolder(string folder) : IExportFolder
{
    public (bool HasFiles, string? Problem) Look()
    {
        try
        {
            return (
                Directory.Exists(folder)
                && Directory.EnumerateFileSystemEntries(folder).Any(entry => !Path.GetFileName(entry).StartsWith('.')),
                null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return (false, $"The folder cannot be read: {e.Message}");
        }
    }

    public bool Has(string name) => Path.Exists(Path.Combine(folder, name));

    public async Task<(string? Text, string? Problem)> ReadTextAsync(string name, CancellationToken ct)
    {
        if (!TryFind(name, out var path, out var problem))
        {
            return (null, $"{problem} It was not read.");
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

    public async Task<(bool IsWritten, string? Problem)> WriteTextAsync(string name, string text, CancellationToken ct)
    {
        if (!TryFind(name, out var path, out var problem))
        {
            return (false, $"{problem} It was not written.");
        }

        try
        {
            // How the lines end is left as it is, because Git can have changed that for this system.
            if (File.Exists(path) && TextFile.Decode(await File.ReadAllBytesAsync(path, ct)) == text)
            {
                return (false, null);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllBytesAsync(path, Encoding.UTF8.GetBytes(text), ct);
            return (true, null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return (false, $"The file '{name}' cannot be written: {e.Message}");
        }
    }

    /// <summary>Finds the full path of a file, unless that leads out of the folder.</summary>
    private bool TryFind(string name, [NotNullWhen(true)] out string? path, [NotNullWhen(false)] out string? problem)
    {
        path = null;

        // On Windows a \ is between the parts too, and elsewhere it is part of a name. So the same file would not work everywhere.
        if (name.Length == 0 || name.Contains('\\') || name.Contains('\0') || Path.IsPathRooted(name))
        {
            problem = $"'{name}' is no name of a file in the folder of the seed file, such as docs/architecture.md.";
            return false;
        }

        var found = Path.GetFullPath(name, folder);
        var relative = Path.GetRelativePath(folder, found);
        var parts = relative.Split(Path.DirectorySeparatorChar);
        if (parts[0] == ".." || Path.IsPathRooted(relative))
        {
            problem = $"'{name}' is outside of the folder of the seed file.";
            return false;
        }

        // A symbolic link can lead out of the folder, also one that is a folder on the way to the file.
        var current = folder;
        foreach (var part in parts)
        {
            current = Path.Combine(current, part);
            if (new FileInfo(current).LinkTarget is not null)
            {
                problem = $"'{name}' goes through a symbolic link, which can lead out of the folder.";
                return false;
            }
        }

        (path, problem) = (found, null);
        return true;
    }
}
