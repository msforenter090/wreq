using Wreq.Core.Workflows;

namespace Wreq.Core.Tests.Workflows;

public class WorkflowParserTests
{
    private const string Minimal = """
        schemaVersion: 1
        name: minimal
        itemTypes:
          requirement:
            prefix: REQ
            fields:
              title: { type: string, required: true }
        statuses: [draft, approved]
        initialStatus: draft
        """;

    [Fact]
    public void Example_workflow_file_is_valid()
    {
        var yaml = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "examples", "workflow.yaml"));

        var result = WorkflowParser.Parse(yaml);

        Assert.True(result.IsSuccess, string.Join("\n", result.Error?.Details?.Select(d => $"{d.Path}: {d.Message}") ?? []));
        var workflow = result.Value!;
        Assert.Equal("default", workflow.Name);
        Assert.Equal(["requirement", "acceptanceCriterion"], workflow.ItemTypes.Select(t => t.Name));
        Assert.Equal("REQ", workflow.FindItemType("requirement")!.Prefix);
        var kind = workflow.FindItemType("requirement")!.Fields.Single(f => f.Name == "kind");
        Assert.Equal(FieldType.Enum, kind.Type);
        Assert.True(kind.Required);
        Assert.Equal(["functional", "non-functional", "constraint"], kind.Values);
        var verifies = workflow.FindLinkType("verifies")!;
        Assert.Equal(("acceptanceCriterion", "requirement", true), (verifies.From, verifies.To, verifies.SuspectOnChange));
        Assert.Equal(["draft", "in-review", "approved", "obsolete"], workflow.Statuses);
        Assert.Equal("draft", workflow.InitialStatus);
    }

    [Fact]
    public void Minimal_workflow_without_links_is_valid()
    {
        var result = WorkflowParser.Parse(Minimal);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!.LinkTypes);
    }

    [Theory]
    [InlineData("schemaVersion: 1", "schemaVersion: 2", "schemaVersion")]
    [InlineData("name: minimal", "name: Not Valid", "name")]
    [InlineData("prefix: REQ", "prefix: req", "itemTypes.requirement.prefix")]
    [InlineData("type: string, required: true", "type: number", "itemTypes.requirement.fields.title.type")]
    [InlineData("type: string, required: true", "type: enum", "itemTypes.requirement.fields.title.values")]
    [InlineData("type: string, required: true", "type: string, values: [a]", "itemTypes.requirement.fields.title.values")]
    [InlineData("initialStatus: draft", "initialStatus: done", "initialStatus")]
    [InlineData("statuses: [draft, approved]", "statuses: [draft, draft]", "statuses")]
    [InlineData("statuses: [draft, approved]", "statuses: []", "statuses")]
    public void Invalid_value_is_reported_with_its_path(string original, string replacement, string expectedPath)
    {
        var yaml = Minimal.Replace(original, replacement, StringComparison.Ordinal);

        var result = WorkflowParser.Parse(yaml);

        Assert.False(result.IsSuccess);
        Assert.Contains(result.Error!.Details!, e => e.Path == expectedPath);
    }

    [Fact]
    public void Link_to_unknown_item_type_is_rejected()
    {
        var yaml = Minimal + "\nlinkTypes:\n  verifies: { from: testCase, to: requirement }\n";

        var result = WorkflowParser.Parse(yaml);

        Assert.False(result.IsSuccess);
        Assert.Contains(result.Error!.Details!, e => e.Path == "linkTypes.verifies.from" && e.Message.Contains("testCase", StringComparison.Ordinal));
    }

    [Fact]
    public void Duplicate_prefix_is_rejected()
    {
        var yaml = Minimal.Replace(
            "statuses:",
            "  design:\n    prefix: REQ\n    fields:\n      title: { type: string }\nstatuses:",
            StringComparison.Ordinal);

        var result = WorkflowParser.Parse(yaml);

        Assert.False(result.IsSuccess);
        Assert.Contains(result.Error!.Details!, e => e.Path == "itemTypes.design.prefix");
    }

    [Fact]
    public void Unknown_key_is_rejected()
    {
        var result = WorkflowParser.Parse(Minimal + "\ncolour: blue\n");

        Assert.False(result.IsSuccess);
        Assert.Contains("colour", result.Error!.Details!.Single().Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Broken_yaml_is_reported_with_a_location()
    {
        var result = WorkflowParser.Parse("schemaVersion: 1\nname: [unclosed\n");

        Assert.False(result.IsSuccess);
        Assert.StartsWith("(line ", result.Error!.Details!.Single().Path, StringComparison.Ordinal);
    }

    [Fact]
    public void Empty_file_is_rejected()
    {
        Assert.False(WorkflowParser.Parse("").IsSuccess);
    }

    [Fact]
    public void Hash_ignores_line_endings_but_not_content()
    {
        Assert.Equal(WorkflowHash.Compute("a: 1\nb: 2\n"), WorkflowHash.Compute("a: 1\r\nb: 2\r\n"));
        Assert.NotEqual(WorkflowHash.Compute("a: 1\n"), WorkflowHash.Compute("a: 2\n"));
    }
}
