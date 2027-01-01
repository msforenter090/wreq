using Wreq.Core.Files;
using Wreq.Core.Seeding;
using Wreq.Core.Workflows;

namespace Wreq.Core.Tests.Seeding;

public sealed class ExportFileNamesTests
{
    private static readonly Field _text = new("text", FieldType.Markdown, IsRequired: true, [], null, null);
    private static readonly Field _title = new("title", FieldType.String, IsRequired: true, [], null, null);
    private static readonly Field _rationale = new("rationale", FieldType.Markdown, IsRequired: false, [], null, null);
    private static readonly ItemType _requirement = Type("requirement", ItemKind.Item, _title, _text, _rationale);

    [Fact]
    public void The_main_text_of_a_new_item_gets_a_file()
    {
        var names = new ExportFileNames(null);

        Assert.Equal("requirements/REQ-1.md", names.For(Id(1), _requirement, _text));
        Assert.Equal("docs/REQ-2.md", names.For(Id(2), Type("plan", ItemKind.Document, _title, _text), _text));
        Assert.Null(names.For(Id(3), _requirement, _title));
        Assert.Null(names.For(Id(3), _requirement, _rationale));
    }

    [Fact]
    public void Of_several_long_texts_none_is_the_main_one()
    {
        var then = _text with { Name = "then" };

        Assert.Null(new ExportFileNames(null).For(Id(1), Type("criterion", ItemKind.Item, _title, _text, then), _text));
    }

    [Fact]
    public void An_item_that_was_there_keeps_its_files()
    {
        var names = new ExportFileNames(Earlier((1, "text", "docs/a b.md"), (2, "rationale", "why.md")));

        Assert.Equal("docs/a b.md", names.For(Id(1), _requirement, _text));
        Assert.Equal("why.md", names.For(Id(2), _requirement, _rationale));
        Assert.Null(names.For(Id(2), _requirement, _text));
        Assert.Equal("requirements/REQ-3.md", names.For(Id(3), _requirement, _text));
    }

    // Otherwise the text of one item would replace that of another.
    [Fact]
    public void No_two_fields_get_the_same_file()
    {
        var names = new ExportFileNames(Earlier(
            (1, "text", "docs/shared.md"), (2, "text", "docs/Shared.md"), (3, "text", "./docs/shared.md"), (4, "text", "requirements/REQ-5.md"), (6, "text", "seed.yaml")));

        Assert.Equal("docs/shared.md", names.For(Id(1), _requirement, _text));
        Assert.Equal("requirements/REQ-2.md", names.For(Id(2), _requirement, _text));
        Assert.Equal("requirements/REQ-3.md", names.For(Id(3), _requirement, _text));
        Assert.Null(names.For(Id(5), _requirement, _text));
        Assert.Equal("requirements/REQ-5.md", names.For(Id(4), _requirement, _text));
        Assert.Equal("requirements/REQ-6.md", names.For(Id(6), _requirement, _text));
    }

    [Theory]
    [InlineData("One\n\nTwo", true)]
    [InlineData("  Spaces  ", true)]
    [InlineData("Ends with an empty line\n", false)]
    [InlineData("\uFEFFStarts with a mark", false)]
    [InlineData("Two\r\nLines", false)]
    public void Only_a_text_that_stays_the_same_can_be_in_a_file(string text, bool expected) =>
        Assert.Equal(expected, FieldFile.CanHold(text));

    private static SeedId Id(int number) => new("REQ", number);

    private static ItemType Type(string name, ItemKind kind, params Field[] fields) => new(name, kind, "REQ", fields, ["draft"], "draft", []);

    private static SeedFile Earlier(params (int Number, string Field, string File)[] items) => new(
        "SHOP",
        "Web shop",
        "test",
        null,
        [
            .. items.Select(item => new SeedFileItem(
                Id(item.Number),
                "requirement",
                null,
                null,
                [new(item.Field, new DataMap(1, [new("file", new DataText(1, item.File, IsNothing: false))]))])),
        ],
        []);
}
