using Wreq.Core.Items;
using Wreq.Core.Workflows;

namespace Wreq.Core.Tests.Items;

public sealed class FieldCheckTests
{
    private static readonly ItemType _type = new(
        "requirement",
        ItemKind.Item,
        "REQ",
        [
            new Field("title", FieldType.String, true, [], null, null),
            new Field("kind", FieldType.Enum, false, ["functional", "constraint"], null, null),
            new Field("estimate", FieldType.Integer, false, [], 0, 10),
            new Field("text", FieldType.Markdown, false, [], null, null),
        ],
        ["draft"],
        "draft",
        []);

    [Fact]
    public void Each_value_is_read_as_the_type_of_its_field()
    {
        var (fields, problems) = Read(new()
        {
            ["title"] = "Search items",
            ["kind"] = "functional",
            ["estimate"] = 5L,
            ["text"] = "Items can be\r\r\n**searched**\t",
        });

        Assert.Empty(problems);
        Assert.Equal(new TextValue("Search items"), fields["title"]);
        Assert.Equal(new TextValue("functional"), fields["kind"]);
        Assert.Equal(new IntegerValue(5), fields["estimate"]);
        Assert.Equal(new MarkdownValue("Items can be\n**searched**\t"), fields["text"]);
    }

    // AC-31
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \n ")]
    public void An_empty_optional_field_has_no_value(string? empty)
    {
        var (fields, problems) = Read(new() { ["title"] = "x", ["kind"] = empty, ["estimate"] = empty, ["text"] = empty });

        Assert.Empty(problems);
        Assert.Equal(["title"], fields.Keys);
    }

    // AC-22
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void An_empty_text_does_not_fill_a_required_field(string? empty)
    {
        Assert.Equal(["fields.title"], Read(new() { ["title"] = empty }).Problems);
        Assert.Equal(["fields.title"], Read(null).Problems);
    }

    // AC-13
    [Theory]
    [InlineData("title", "two\nlines")]
    [InlineData("title", "two\u2028lines")]
    [InlineData("title", "bell\a")]
    [InlineData("title", 5L)]
    [InlineData("title", true)]
    [InlineData("kind", "Functional")]
    [InlineData("kind", 5L)]
    [InlineData("estimate", -1L)]
    [InlineData("estimate", 11L)]
    [InlineData("estimate", "5")]
    [InlineData("estimate", 1.5)]
    [InlineData("text", 5L)]
    [InlineData("text", "zero\0")]
    [InlineData("txet", "a typing mistake")]
    public void A_value_that_does_not_fit_is_a_problem_at_its_field(string field, object value)
    {
        var given = new Dictionary<string, object?> { ["title"] = "x", [field] = value };

        Assert.Equal([$"fields.{field}"], Read(given).Problems);
    }

    // AC-22
    [Fact]
    public void All_problems_are_found_at_once() => Assert.Equal(
        ["fields.estimate", "fields.kind", "fields.title", "fields.txet"],
        Read(new() { ["kind"] = "x", ["estimate"] = -1L, ["txet"] = "x" }).Problems.Order());

    [Fact]
    public void Fields_are_compared_by_their_values()
    {
        var one = Read(new() { ["title"] = "x", ["estimate"] = 1L }).Fields;

        Assert.True(FieldCheck.AreSame(one, Read(new() { ["estimate"] = 1L, ["title"] = "x", ["text"] = "" }).Fields));
        Assert.False(FieldCheck.AreSame(one, Read(new() { ["title"] = "x" }).Fields));
        Assert.False(FieldCheck.AreSame(one, Read(new() { ["title"] = "x", ["estimate"] = 2L }).Fields));
        Assert.False(FieldCheck.AreSame(one, Read(new() { ["title"] = "x", ["text"] = "1" }).Fields));
    }

    private static (IReadOnlyDictionary<string, FieldValue> Fields, IEnumerable<string> Problems) Read(
        Dictionary<string, object?>? given)
    {
        var problems = new Problems();
        var fields = FieldCheck.Read(given, _type, problems);
        return (fields, problems.ToError("x", "x").Problems!.Keys);
    }
}
