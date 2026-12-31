using System.Text;
using Wreq.Core.Files;

namespace Wreq.Core.Seeding;

/// <summary>How a field is kept in a file of its own. Line breaks at the end belong to the file, and not to the text.</summary>
public static class FieldFile
{
    public static string Read(string file) => file.TrimEnd('\n', '\r');

    public static string Write(string text) => $"{text}\n";

    /// <summary>Not for a text that would be another one when it is read again, because it ends with an empty line.</summary>
    public static bool CanHold(string text) =>
        TextFile.Decode(Encoding.UTF8.GetBytes(Write(text))) is { } file && Read(file) == text;
}
