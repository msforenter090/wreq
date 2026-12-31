using Wreq.Core;
using Wreq.Core.Files;
using Wreq.Core.Seeding;
using Wreq.Infrastructure.Files;
using Wreq.Infrastructure.Seeding;

namespace Wreq.Integration.Tests.Seeding;

public sealed class SeedWriterTests
{
    private static readonly YamlReader _yaml = new();
    private static readonly SeedWriter _writer = new(_yaml);

    [Fact]
    public void A_file_looks_as_if_a_person_had_written_it()
    {
        var file = new SeedFile(
            "SHOP",
            "Web shop",
            "wreq",
            2,
            [
                Item(6, "approved", "~/orders", ("title", Text("Cancel: an order")), ("text", File("requirements/REQ-6.md"))),
                Item(7, null, null, ("title", Text("It's \"done\"")), ("text", Text("First line\n\n  - moved in\nLast line"))),
            ],
            [new SeedFileLink("derivesFrom", "REQ-7", "REQ-6"), new SeedFileLink("mentions", "REQ-6", "REQ-7")]);

        Assert.Equal(
            """
            project:
              key: SHOP
              name: Web shop
              workflow: { name: wreq, version: 2 }

            items:
              - id: REQ-6
                type: requirement
                status: approved
                path: ~/orders
                title: "Cancel: an order"
                text: { file: requirements/REQ-6.md }

              - id: REQ-7
                type: requirement
                title: It's "done"
                text: |-
                  First line

                    - moved in
                  Last line

            links:
              - { type: derivesFrom, from: REQ-7, to: REQ-6 }
              - { type: mentions, from: REQ-6, to: REQ-7 }

            """,
            _writer.Write(file));
    }

    [Fact]
    public void An_empty_project_can_be_read_again()
    {
        var read = Read(_writer.Write(new SeedFile("SHOP", "~", "wreq", null, [], [])));

        Assert.Equal(("SHOP", "~", "wreq", null), (read.ProjectKey, read.ProjectName, read.WorkflowName, read.WorkflowVersion));
        Assert.Empty(read.Items);
    }

    // AC-112
    [Theory]
    [InlineData("null")]
    [InlineData("~")]
    [InlineData("true")]
    [InlineData(" space before")]
    [InlineData("space after ")]
    [InlineData("a # b")]
    [InlineData("a: b")]
    [InlineData("- a")]
    [InlineData("---")]
    [InlineData("{ file: secret.md }")]
    [InlineData("[a, b]")]
    [InlineData("&a")]
    [InlineData("*a")]
    [InlineData("!a b")]
    [InlineData("%a")]
    [InlineData("@a")]
    [InlineData("`a`")]
    [InlineData("|")]
    [InlineData("\"")]
    [InlineData("'a'")]
    [InlineData("a\\nb")]
    [InlineData("a\tb")]
    [InlineData("\ta")]
    [InlineData("Größe 🐈 漢字")]
    [InlineData("a\u2028b")]
    [InlineData("\uFEFFa")]
    [InlineData("a\uFFFFb")]
    [InlineData("a\nb")]
    [InlineData("a\n")]
    [InlineData("a\n\n")]
    [InlineData("\na")]
    [InlineData("  a\nb")]
    [InlineData("a\n  b\n\n c ")]
    [InlineData("a\n\tb")]
    [InlineData("a \n \nb")]
    [InlineData("a\n# b\n--- \n...")]
    [InlineData("a\rb")]
    [InlineData("a\u2028b\nc")]
    public void Every_value_is_read_as_it_was(string value) => Assert.Equal(value, Again(value));

    // What nobody has thought of. The start of the random numbers is fixed, so it is the same test each time.
    [Fact]
    public void Random_values_are_read_as_they_were()
    {
        string[] parts = ["a", "b c", " ", "  ", "\n", "\n\n", "\t", "\r", ":", ": ", " #", "-", "- ", "\"", "'", "\\", "{", "}", "[", "]", ",", "|", ">", "?", "? ", "&", "*", "!", "%", "@", "`", "~", "=", "\u2028", "🐈", "ä", "0", "."];
        var random = new Random(20270101);
        for (var i = 0; i < 3000; i++)
        {
            var value = string.Concat(Enumerable.Range(0, random.Next(1, 9)).Select(_ => parts[random.Next(parts.Length)]));
            Assert.Equal(value, Again(value));
        }
    }

    private static string Again(string value)
    {
        var file = new SeedFile(
            "SHOP",
            "Web shop",
            "wreq",
            null,
            [Item(1, null, null, ("title", Text(value)), ("text", Text(value)), ("other", File("a.md"))), Item(2, null, null, ("title", File(value)))],
            []);
        var read = Read(_writer.Write(file));
        Assert.Equal(["title", "text", "other"], read.Items[0].Fields.Select(field => field.Key));
        var name = Assert.IsType<DataText>(Assert.IsType<DataMap>(read.Items[1].Fields[0].Value).Find("file")).Value;
        Assert.Equal(value, name);
        Assert.Equal(value, Assert.IsType<DataText>(read.Items[0].Fields[1].Value).Value);
        return Assert.IsType<DataText>(read.Items[0].Fields[0].Value).Value;
    }

    private static SeedFile Read(string text)
    {
        var problems = new Problems();
        var file = new SeedReader(_yaml).Read(TextFile.Decode(System.Text.Encoding.UTF8.GetBytes(text))!, problems);
        Assert.False(problems.Any, text);
        return file!;
    }

    private static SeedFileItem Item(int number, string? status, string? path, params (string Name, DataNode Value)[] fields) =>
        new(new SeedId("REQ", number), "requirement", path, status, [.. fields.Select(f => KeyValuePair.Create(f.Name, f.Value))]);

    private static DataText Text(string value) => new(0, value, IsNothing: false);

    private static DataMap File(string name) => new(0, [new("file", Text(name))]);
}
