using System.Text;

namespace Wreq.Core.Files;

public static class TextFile
{
    private static readonly UTF8Encoding _strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>
    /// Reads a text in UTF-8. Whether its lines end with <c>\n</c> or <c>\r\n</c> makes no difference: afterwards it is always
    /// <c>\n</c>, so the same file is the same on every system.
    /// </summary>
    /// <returns>Null when the file is no text in UTF-8.</returns>
    public static string? Decode(ReadOnlySpan<byte> file)
    {
        try
        {
            return _strict.GetString(file).TrimStart('\uFEFF').Replace("\r\n", "\n");
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }
}
