namespace Wreq.Core.Seeding;

/// <summary>The folder that a project is written to. Nothing outside of it is read or written.</summary>
public interface IExportFolder : ISeedFolder
{
    /// <summary>Whether there is something in it. Hidden files, such as those of Git, do not count.</summary>
    /// <returns>Also why this cannot be found out.</returns>
    (bool HasFiles, string? Problem) Look();

    bool Has(string name);

    /// <summary>Writes a file, and the folders it is in. A file that has this text already is left alone.</summary>
    /// <returns>Whether something was written, or why that was not possible.</returns>
    Task<(bool IsWritten, string? Problem)> WriteTextAsync(string name, string text, CancellationToken ct);
}
