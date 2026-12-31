using System.Text;
using Wreq.Core.Files;
using Wreq.Infrastructure.Files;

namespace Wreq.Core.Tests.Files;

public sealed class YamlReaderTests
{
    private readonly YamlReader _reader = new();

    [Fact]
    public void Texts_lists_and_maps_keep_their_order_and_lines()
    {
        var file = Assert.IsType<DataMap>(_reader.Read("# comment\nb: 1\na:\n  - x\n  - 'y z'\n"));

        Assert.Equal(["b", "a"], file.Entries.Select(entry => entry.Key));
        Assert.Equal(new DataText(2, "1", IsNothing: false), file.Find("b"));
        var list = Assert.IsType<DataList>(file.Find("a"));
        Assert.Equal([new DataText(4, "x", false), new DataText(5, "y z", false)], list.Items);
    }

    [Theory]
    [InlineData("a:", true)]
    [InlineData("a: ~", true)]
    [InlineData("a: null", true)]
    [InlineData("a: ''", false)]
    [InlineData("a: 'null'", false)]
    [InlineData("a: \"~\"", false)]
    public void Only_a_value_without_quotes_can_be_nothing(string text, bool isNothing) =>
        Assert.Equal(isNothing, Assert.IsType<DataText>(((DataMap)_reader.Read(text)).Find("a")).IsNothing);

    // AC-7
    [Theory]
    [InlineData("a: 1\nb: [1, 2\nc: 3", "Line 3, column 1: This does not fit here. Perhaps a [ or { before it is not closed.")]
    [InlineData("a: { b: c\nd: 3", "Line 2, column 1: This does not fit here.")]
    [InlineData("a: 1\n b\nc: 2\n d: 3", "Line 4, column ")]
    [InlineData("a: 'x\nb: 2", "Line 1, column 4: While scanning a quoted scalar, found unexpected end of stream. That is at line 2, ")]
    [InlineData("a: 1\nb: 2\na: 3", "Line 3, column 1: The key 'a' is there twice.")]
    [InlineData("a: 1\n[b]: 2", "Line 2, column 1: ")]
    [InlineData("a: *b", "Line 1, column 4: There is no part '&b' before this.")]
    [InlineData("a: &a [*a]", "Line 1, column 8: There is no part '&a' before this.")]
    [InlineData("a: 1\n---\nb: 2", "Line 2, column 1: Only one document")]
    [InlineData("", "The file is empty.")]
    [InlineData("# only a comment\n", "The file is empty.")]
    public void What_is_no_YAML_says_where(string text, string message) =>
        Assert.StartsWith(message, Assert.Throws<DataFormatException>(() => _reader.Read(text)).Message);

    [Fact]
    public void A_part_can_be_used_again_with_an_alias()
    {
        var file = Assert.IsType<DataMap>(_reader.Read("a: &statuses [draft, done]\nb: *statuses"));

        Assert.Same(file.Find("a"), file.Find("b"));
    }

    [Fact]
    public void Aliases_cannot_make_a_small_file_huge()
    {
        var text = new StringBuilder("a0: &a0 [x, x, x, x, x, x, x, x, x, x]\n");
        for (var i = 1; i < 10; i++)
        {
            text.AppendLine($"a{i}: &a{i} [{string.Join(", ", Enumerable.Repeat($"*a{i - 1}", 10))}]");
        }

        var error = Assert.Throws<DataFormatException>(() => _reader.Read(text.ToString()));

        Assert.Contains("Too much is repeated", error.Message);
    }

    [Theory]
    [InlineData("[")]
    [InlineData("{a: ")]
    [InlineData("- ")]
    public void Deep_nesting_is_refused_and_does_not_end_the_program(string open)
    {
        var text = string.Concat(Enumerable.Repeat(open, 256 * 1024 / open.Length));

        Assert.Throws<DataFormatException>(() => _reader.Read(text));
    }
}
