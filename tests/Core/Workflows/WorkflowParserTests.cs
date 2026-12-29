using Wreq.Core.Workflows;

namespace Wreq.Core.Tests.Workflows;

public class WorkflowParserTests
{
    // Schema version 1: statuses for the whole workflow. Stored version 1 files must keep parsing.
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

    // Schema version 2: statuses per item type.
    private const string MinimalV2 = """
        schemaVersion: 2
        name: minimal
        itemTypes:
          requirement:
            prefix: REQ
            fields:
              title:    { type: string, required: true }
              text:     { type: markdown, required: true }
              estimate: { type: integer, min: 0, max: 100 }
            statuses: [draft, approved]
            initialStatus: draft
          plan:
            kind: document
            prefix: TP
            fields:
              title: { type: string, required: true }
              text:  { type: markdown, required: true }
            statuses: [draft, final]
            initialStatus: draft
        """;

    [Fact]
    public void Example_workflow_file_is_valid()
    {
        var yaml = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "examples", "wreq", "workflow.yaml"));

        var result = WorkflowParser.Parse(yaml);

        Assert.True(result.IsSuccess, string.Join("\n", result.Error?.Details?.Select(d => $"{d.Path}: {d.Message}") ?? []));
        var workflow = result.Value!;
        Assert.Equal(2, workflow.SchemaVersion);
        Assert.Equal("wreq", workflow.Name);
        Assert.Equal(
            ["requirement", "acceptanceCriterion", "behavioralTest", "testStrategy", "testPlan", "testReport",
             "visionAndScope", "designDocument", "environments", "decision"],
            workflow.ItemTypes.Select(t => t.Name));
        var requirement = workflow.FindItemType("requirement")!;
        Assert.Equal(("REQ", ItemKind.Item), (requirement.Prefix, requirement.Kind));
        var kind = requirement.Fields.Single(f => f.Name == "kind");
        Assert.Equal(FieldType.Enum, kind.Type);
        Assert.True(kind.Required);
        Assert.Equal(["functional", "non-functional", "constraint"], kind.Values);
        var estimate = requirement.Fields.Single(f => f.Name == "estimate");
        Assert.Equal((FieldType.Integer, 0L, (long?)null), (estimate.Type, estimate.Min, estimate.Max));
        Assert.Equal(["draft", "in-review", "approved", "obsolete"], requirement.Statuses);
        Assert.Equal("draft", requirement.InitialStatus);
        Assert.Equal(["draft", "ready", "automated", "obsolete"], workflow.FindItemType("behavioralTest")!.Statuses);
        Assert.Equal(["verifies", "tests"], workflow.LinkTypes.Where(l => l.Required).Select(l => l.Name));
        var decision = workflow.FindItemType("decision")!;
        Assert.Equal(("proposed", ItemKind.Item), (decision.InitialStatus, decision.Kind));
        Assert.Equal(
            ["testStrategy", "testPlan", "testReport", "visionAndScope", "designDocument", "environments"],
            workflow.ItemTypes.Where(t => t.Kind == ItemKind.Document).Select(t => t.Name));
        var verifies = workflow.FindLinkType("verifies")!;
        Assert.Equal(("acceptanceCriterion", "requirement", true), (verifies.From, verifies.To, verifies.SuspectOnChange));
        var tests = workflow.FindLinkType("tests")!;
        Assert.Equal(("behavioralTest", "acceptanceCriterion"), (tests.From, tests.To));
    }

    [Fact]
    public void Example_workflow_file_for_a_user_interface_is_valid()
    {
        var yaml = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "examples", "wreq-ui", "workflow.yaml"));

        var result = WorkflowParser.Parse(yaml);

        Assert.True(result.IsSuccess, string.Join("\n", result.Error?.Details?.Select(d => $"{d.Path}: {d.Message}") ?? []));
        var workflow = result.Value!;
        Assert.Equal("wreq-ui", workflow.Name); // a name of its own, or it would become the next version of the other example
        Assert.Equal(
            ["requirement", "acceptanceCriterion", "screen", "behavioralTest", "testReport", "designDocument", "decision"],
            workflow.ItemTypes.Select(t => t.Name));
        var implements = workflow.FindLinkType("implements")!;
        Assert.Equal(("screen", "requirement", true, false), (implements.From, implements.To, implements.SuspectOnChange, implements.Required));
    }

    [Fact]
    public void Version_1_statuses_are_given_to_every_item_type()
    {
        var yaml = Minimal.Replace(
            "statuses:",
            "  design:\n    prefix: DES\n    fields:\n      title: { type: string }\nstatuses:",
            StringComparison.Ordinal);

        var result = WorkflowParser.Parse(yaml);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value!.SchemaVersion);
        Assert.All(result.Value.ItemTypes, t =>
        {
            Assert.Equal(["draft", "approved"], t.Statuses);
            Assert.Equal("draft", t.InitialStatus);
            Assert.Equal(ItemKind.Item, t.Kind);
        });
    }

    [Fact]
    public void Minimal_version_2_workflow_is_valid()
    {
        var result = WorkflowParser.Parse(MinimalV2);

        Assert.True(result.IsSuccess, string.Join("\n", result.Error?.Details?.Select(d => $"{d.Path}: {d.Message}") ?? []));
        var plan = result.Value!.FindItemType("plan")!;
        Assert.Equal((ItemKind.Document, "draft"), (plan.Kind, plan.InitialStatus));
        Assert.Equal(["draft", "final"], plan.Statuses);
        var estimate = result.Value.FindItemType("requirement")!.Fields.Single(f => f.Name == "estimate");
        Assert.Equal((FieldType.Integer, 0L, 100L), (estimate.Type, estimate.Min, estimate.Max));
    }

    [Theory]
    [InlineData("    kind: document\n", "    kind: folder\n", "itemTypes.plan.kind")]
    [InlineData("    statuses: [draft, final]\n", "    statuses: []\n", "itemTypes.plan.statuses")]
    [InlineData("    statuses: [draft, final]\n", "    statuses: [draft, draft]\n", "itemTypes.plan.statuses")]
    [InlineData("    statuses: [draft, final]\n", "", "itemTypes.plan.statuses")]
    [InlineData("    statuses: [draft, final]\n    initialStatus: draft", "    statuses: [draft, final]\n    initialStatus: done", "itemTypes.plan.initialStatus")]
    [InlineData("    statuses: [draft, final]\n    initialStatus: draft", "    statuses: [draft, final]", "itemTypes.plan.initialStatus")]
    [InlineData("      title: { type: string, required: true }\n      text:  { type: markdown", "      text:  { type: markdown", "itemTypes.plan.fields.title")]
    [InlineData("      title: { type: string, required: true }\n      text:  { type: markdown", "      title: { type: string }\n      text:  { type: markdown", "itemTypes.plan.fields.title")]
    [InlineData("      title: { type: string, required: true }\n      text:  { type: markdown", "      title: { type: markdown, required: true }\n      text:  { type: markdown", "itemTypes.plan.fields.title")]
    [InlineData("      text:  { type: markdown, required: true }\n    statuses: [draft, final]", "      text:  { type: string }\n    statuses: [draft, final]", "itemTypes.plan.fields")]
    [InlineData("estimate: { type: integer, min: 0, max: 100 }", "estimate: { type: integer, min: 10, max: 1 }", "itemTypes.requirement.fields.estimate.min")]
    [InlineData("estimate: { type: integer, min: 0, max: 100 }", "estimate: { type: string, min: 0 }", "itemTypes.requirement.fields.estimate.min")]
    [InlineData("estimate: { type: integer, min: 0, max: 100 }", "estimate: { type: markdown, max: 5 }", "itemTypes.requirement.fields.estimate.max")]
    [InlineData("estimate: { type: integer, min: 0, max: 100 }", "estimate: { type: integer, values: [a] }", "itemTypes.requirement.fields.estimate.values")]
    [InlineData("estimate: { type: integer, min: 0, max: 100 }", "estimate: { type: number }", "itemTypes.requirement.fields.estimate.type")]
    [InlineData("name: minimal\n", "name: minimal\nstatuses: [draft]\n", "statuses")]
    [InlineData("name: minimal\n", "name: minimal\ninitialStatus: draft\n", "initialStatus")]
    public void Invalid_version_2_value_is_reported_with_its_path(string original, string replacement, string expectedPath)
    {
        var yaml = MinimalV2.Replace(original, replacement, StringComparison.Ordinal);
        Assert.NotEqual(MinimalV2, yaml);

        var result = WorkflowParser.Parse(yaml);

        Assert.False(result.IsSuccess);
        Assert.Contains(result.Error!.Details!, e => e.Path == expectedPath);
    }

    [Theory]
    [InlineData("id")]
    [InlineData("type")]
    [InlineData("status")]
    [InlineData("version")]
    [InlineData("path")]
    [InlineData("links")]
    [InlineData("createdAtUtc")]
    [InlineData("createdBy")]
    [InlineData("updatedAtUtc")]
    [InlineData("updatedBy")]
    [InlineData("createdatutc")]
    public void Reserved_field_name_is_rejected(string name)
    {
        var yaml = MinimalV2.Replace("estimate:", $"{name}:", StringComparison.Ordinal);

        var result = WorkflowParser.Parse(yaml);

        Assert.False(result.IsSuccess);
        Assert.Contains(result.Error!.Details!, e => e.Path == $"itemTypes.requirement.fields.{name}" && e.Message.Contains("system", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("    prefix: REQ\n", "    kind: document\n    prefix: REQ\n", "itemTypes.requirement.kind")]
    [InlineData("statuses: [draft, approved]\ninitialStatus", "    statuses: [draft]\nstatuses: [draft, approved]\ninitialStatus", "itemTypes.requirement.statuses")]
    [InlineData("title: { type: string, required: true }", "title: { type: string, required: true }\n      estimate: { type: integer }", "itemTypes.requirement.fields.estimate.type")]
    [InlineData("title: { type: string, required: true }", "title: { type: string, required: true }\n      size: { type: string, min: 1 }", "itemTypes.requirement.fields.size.min")]
    public void Version_2_keys_are_rejected_in_version_1(string original, string replacement, string expectedPath)
    {
        var yaml = Minimal.Replace(original, replacement, StringComparison.Ordinal);
        Assert.NotEqual(Minimal, yaml);

        var result = WorkflowParser.Parse(yaml);

        Assert.False(result.IsSuccess);
        Assert.Contains(result.Error!.Details!, e => e.Path == expectedPath && e.Message.Contains("schema version 2", StringComparison.Ordinal));
    }

    [Fact]
    public void Version_1_allows_reserved_names_and_no_title()
    {
        var yaml = Minimal.Replace("title: { type: string, required: true }", "status: { type: string }", StringComparison.Ordinal);

        Assert.True(WorkflowParser.Parse(yaml).IsSuccess);
    }

    [Fact]
    public void Minimal_workflow_without_links_is_valid()
    {
        var result = WorkflowParser.Parse(Minimal);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!.LinkTypes);
    }

    [Theory]
    [InlineData("schemaVersion: 1", "schemaVersion: 3", "schemaVersion")]
    [InlineData("name: minimal", "name: Not Valid", "name")]
    [InlineData("prefix: REQ", "prefix: req", "itemTypes.requirement.prefix")]
    [InlineData("type: string, required: true", "type: number", "itemTypes.requirement.fields.title.type")]
    [InlineData("type: string, required: true", "type: enum", "itemTypes.requirement.fields.title.values")]
    [InlineData("type: string, required: true", "type: string, values: [a]", "itemTypes.requirement.fields.title.values")]
    [InlineData("initialStatus: draft", "initialStatus: done", "initialStatus")]
    [InlineData("statuses: [draft, approved]", "statuses: [draft, draft]", "statuses")]
    [InlineData("statuses: [draft, approved]", "statuses: []", "statuses")]
    public void Invalid_version_1_value_is_reported_with_its_path(string original, string replacement, string expectedPath)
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

    [Fact]
    public void Link_type_is_optional_unless_it_says_required()
    {
        var yaml = MinimalV2 + "\nlinkTypes:\n  covers: { from: plan, to: requirement, required: true }\n  derivesFrom: { from: requirement, to: requirement }\n";

        var links = WorkflowParser.Parse(yaml).Value!.LinkTypes;

        Assert.Equal([("covers", true), ("derivesFrom", false)], links.Select(l => (l.Name, l.Required)));
    }

    // AC-55: the first item could never be created.
    [Theory]
    [InlineData("  a: { from: plan, to: plan, required: true }", "a")]
    [InlineData("  a: { from: plan, to: requirement, required: true }\n  b: { from: requirement, to: plan, required: true }", "a,b")]
    public void Required_links_in_a_circle_are_rejected(string links, string names)
    {
        var result = WorkflowParser.Parse(MinimalV2 + "\nlinkTypes:\n" + links + "\n");

        Assert.Equal(names.Split(',').Select(n => $"linkTypes.{n}.required"), result.Error!.Details!.Select(e => e.Path));
    }

    [Fact]
    public void Required_link_needs_schema_version_2()
    {
        var result = WorkflowParser.Parse(Minimal + "\nlinkTypes:\n  derivesFrom: { from: requirement, to: requirement, required: false }\n");

        Assert.Equal("linkTypes.derivesFrom.required", Assert.Single(result.Error!.Details!).Path);
    }
}
