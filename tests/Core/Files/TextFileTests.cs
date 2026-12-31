using System.Text;
using Wreq.Core.Files;

namespace Wreq.Core.Tests.Files;

public sealed class TextFileTests
{
    [Theory]
    [InlineData("a\r\nb\r\n", "a\nb\n")]
    [InlineData("a\nb", "a\nb")]
    [InlineData("\uFEFFa", "a")]
    [InlineData("a\u2028b\fc", "a\u2028b\fc")]
    [InlineData("Größe ✓", "Größe ✓")]
    public void Only_the_ends_of_lines_and_the_mark_at_the_start_are_changed(string file, string expected) =>
        Assert.Equal(expected, TextFile.Decode(Encoding.UTF8.GetBytes(file)));

    [Fact]
    public void Another_encoding_is_not_guessed() => Assert.Null(TextFile.Decode([0x47, 0x72, 0xF6, 0xDF, 0x65]));
}
