namespace Wreq.Core.Seeding;

/// <summary>The folder with a seed file, which can take texts from the files beside it. Nothing outside of it is read.</summary>
public interface ISeedFolder
{
    /// <param name="name">Relative to the folder, with <c>/</c> between the parts.</param>
    /// <returns>The text, or why there is none.</returns>
    Task<(string? Text, string? Problem)> ReadTextAsync(string name, CancellationToken ct);
}
