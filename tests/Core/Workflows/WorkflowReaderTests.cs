using System.Text;
using Wreq.Core.Workflows;

namespace Wreq.Core.Tests.Workflows;

public sealed class WorkflowReaderTests
{
    private const string Complete = """
        schemaVersion: 3
        name: my-workflow-1
        roles:
          author: { can: [create, edit, link, review-links, remove] }
          reviewer: { can: [] }
        flow:
          draft:     { in-review: [author], obsolete: [author] }
          in-review: { draft: [author, reviewer], approved: [reviewer] }
          approved:  { obsolete: [author] }
        itemTypes:
          requirement:
            prefix: REQ
            fields:
              title: { type: string, required: true }
              kind: { type: enum, values: [functional, non-functional], required: true }
              estimate: { type: integer, min: -1, max: 9223372036854775807 }
          testPlan:
            kind: document
            prefix: TP
            fields:
              title: { type: string, required: true }
              text: { type: markdown }
        linkTypes:
          checks: { from: testPlan, to: requirement, suspectOnChange: true, required: true }
          derivesFrom: { from: requirement, to: requirement }
        """;

    private const string Flow = "roles: { a: { can: [] } }\nflow: { draft: { approved: [a] }, approved: { obsolete: [a] } }\n";

    [Fact]
    public void A_file_is_read_completely_and_in_its_order()
    {
        var workflow = TestWorkflows.Reader.Read(Complete).Value;

        Assert.Equal("my-workflow-1", workflow.Name);
        Assert.Equal(["requirement", "testPlan"], workflow.ItemTypes.Select(type => type.Name));

        var requirement = workflow.ItemTypes[0];
        Assert.Equal((ItemKind.Item, "REQ"), (requirement.Kind, requirement.Prefix));
        Assert.Equal(["title", "kind", "estimate"], requirement.Fields.Select(field => field.Name));
        Assert.Equal((FieldType.String, true), (requirement.Fields[0].Type, requirement.Fields[0].IsRequired));
        Assert.Equal(FieldType.Enum, requirement.Fields[1].Type);
        Assert.Equal(["functional", "non-functional"], requirement.Fields[1].Values);
        Assert.Equal(new { Type = FieldType.Integer, Min = (long?)-1, Max = (long?)long.MaxValue, IsRequired = false }, new
        {
            requirement.Fields[2].Type,
            requirement.Fields[2].Min,
            requirement.Fields[2].Max,
            requirement.Fields[2].IsRequired,
        });

        Assert.Equal((ItemKind.Document, FieldType.Markdown), (workflow.ItemTypes[1].Kind, workflow.ItemTypes[1].Fields[1].Type));
        Assert.Equal(
            [
                new LinkType("checks", "testPlan", "requirement", SuspectOnChange: true, IsRequired: true),
                new LinkType("derivesFrom", "requirement", "requirement", SuspectOnChange: false, IsRequired: false),
            ],
            workflow.LinkTypes);
    }

    // AC-130
    [Fact]
    public void Roles_and_the_flow_are_read_in_the_order_of_the_file()
    {
        var workflow = TestWorkflows.Reader.Read(Complete).Value;

        Assert.Equal(["author: create edit link review-links remove", "reviewer: "], workflow.Roles.Select(r => $"{r.Name}: {string.Join(' ', r.Can)}"));
        Assert.Equal(
            [
                "draft to in-review by author",
                "draft to obsolete by author",
                "in-review to draft by author reviewer",
                "in-review to approved by reviewer",
                "approved to obsolete by author",
            ],
            workflow.Flow.Steps.Select(Describe));
    }

    // AC-129
    [Fact]
    public void Without_a_review_in_the_flow_an_item_that_has_this_status_can_go_back()
    {
        var flow = ReadWithFlow("{ draft: { approved: [author, reviewer], obsolete: [author] }, approved: { obsolete: [reviewer] } }").Value.Flow;

        Assert.Equal("in-review to draft by author reviewer", Describe(flow.Steps[^1]));
        Assert.Equal(4, flow.Steps.Count);
    }

    // AC-128
    [Theory]
    [InlineData("{ draft: { approved: [author] } }", "flow.draft", "flow.approved")]
    [InlineData("{ draft: { obsolete: [author] } }", "flow.approved")]
    [InlineData("{ draft: { obsolete: [author] }, approved: { obsolete: [author] } }", "flow.approved")]
    [InlineData("{ approved: { obsolete: [author] } }", "flow.draft", "flow.approved")]
    [InlineData("{ draft: { approved: [author] }, approved: { in-review: [author], obsolete: [author] } }", "flow.approved.in-review")]
    [InlineData("{ draft: { approved: [author] }, in-review: { approved: [author] }, approved: { obsolete: [author] } }", "flow.in-review")]
    [InlineData("{ draft: { in-review: [author] }, in-review: { draft: [author] }, approved: { obsolete: [author] } }",
        "flow.draft", "flow.in-review", "flow.approved")]
    [InlineData("{ draft: { in-review: [author] }, in-review: { approved: [author] }, approved: { draft: [author] } }",
        "flow.draft", "flow.in-review", "flow.approved")]
    public void A_flow_in_which_an_item_gets_stuck_is_refused(string flow, params string[] places) =>
        Assert.Equal(places.Order(), ReadWithFlow(flow).Error!.Problems!.Keys.Order());

    [Fact]
    public void A_way_to_the_end_can_go_through_other_statuses_and_in_circles() => Assert.True(ReadWithFlow(
        "{ draft: { in-review: [author] }, in-review: { draft: [author], approved: [author] }, approved: { draft: [author], obsolete: [author] } }")
        .IsSuccess);

    // Each case changes one thing in the complete file, and names every place where a problem is expected.
    // AC-7, AC-11, AC-12, AC-14, AC-15
    [Theory]
    [InlineData("schemaVersion: 3\n", "", "schemaVersion")]
    [InlineData("schemaVersion: 3", "schemaVersion: 2", "schemaVersion")]
    [InlineData("name: my-workflow-1", "name: My Workflow", "name")]
    [InlineData("name: my-workflow-1", "name: -my", "name")]
    [InlineData("name: my-workflow-1", "name: [a]", "name")]
    [InlineData("name: my-workflow-1", "", "name")]
    [InlineData("name: my-workflow-1", "name: a\nnmae: b", "nmae")]
    [InlineData("  requirement:\n    prefix: REQ\n", "  Requirement:\n    prefix: REQ\n",
        "itemTypes.Requirement", "linkTypes.checks.to", "linkTypes.derivesFrom.from", "linkTypes.derivesFrom.to")]
    [InlineData("    prefix: REQ\n", "", "itemTypes.requirement.prefix")]
    [InlineData("prefix: REQ", "prefix: Req", "itemTypes.requirement.prefix")]
    [InlineData("prefix: REQ", "prefix: ABCDEFGHIJK", "itemTypes.requirement.prefix")]
    [InlineData("prefix: REQ", "prefix: TP", "itemTypes.testPlan.prefix")]
    [InlineData("prefix: REQ", "prefix: REQ\n    colour: red", "itemTypes.requirement.colour")]
    [InlineData("kind: document", "kind: file", "itemTypes.testPlan.kind")]
    [InlineData("      text: { type: markdown }\n", "", "itemTypes.testPlan.fields")]
    [InlineData("      title: { type: string, required: true }\n      kind", "      kind", "itemTypes.requirement.fields.title")]
    [InlineData("      title: { type: string, required: true }\n      kind", "      title: { type: string }\n      kind",
        "itemTypes.requirement.fields.title")]
    [InlineData("      title: { type: string, required: true }\n      kind",
        "      title: { type: markdown, required: true }\n      kind", "itemTypes.requirement.fields.title")]
    [InlineData("      estimate:", "      status:", "itemTypes.requirement.fields.status")]
    [InlineData("      estimate:", "      createdatutc:", "itemTypes.requirement.fields.createdatutc")]
    [InlineData("      estimate:", "      my-estimate:", "itemTypes.requirement.fields.my-estimate")]
    [InlineData("type: markdown }", "type: html }", "itemTypes.testPlan.fields.text.type", "itemTypes.testPlan.fields")]
    [InlineData("text: { type: markdown }", "text: { type: markdown, required: maybe }", "itemTypes.testPlan.fields.text.required")]
    [InlineData("text: { type: markdown }", "text: { type: markdown, min: 1 }", "itemTypes.testPlan.fields.text.min")]
    [InlineData("text: { type: markdown }", "text: { type: markdown, values: [a] }", "itemTypes.testPlan.fields.text.values")]
    [InlineData("text: { type: markdown }", "text: { type: markdown, max: 1, size: 2 }",
        "itemTypes.testPlan.fields.text.max", "itemTypes.testPlan.fields.text.size")]
    [InlineData("values: [functional, non-functional], ", "", "itemTypes.requirement.fields.kind.values")]
    [InlineData("values: [functional, non-functional]", "values: []", "itemTypes.requirement.fields.kind.values")]
    [InlineData("values: [functional, non-functional]", "values: [a, b, a]", "itemTypes.requirement.fields.kind.values[2]")]
    [InlineData("values: [functional, non-functional]", "values: a", "itemTypes.requirement.fields.kind.values")]
    [InlineData("min: -1", "min: 1.5", "itemTypes.requirement.fields.estimate.min")]
    [InlineData("min: -1, max: 9223372036854775807", "min: 2, max: 1", "itemTypes.requirement.fields.estimate.min")]
    [InlineData("max: 9223372036854775807", "max: 9223372036854775808", "itemTypes.requirement.fields.estimate.max")]

    // AC-130, AC-131
    [InlineData("  reviewer: { can: [] }\n", "", "flow.in-review.draft[1]", "flow.in-review.approved[0]")]
    [InlineData("reviewer: { can: [] }", "reviewer: { can: [approve] }", "roles.reviewer.can[0]")]
    [InlineData("reviewer: { can: [] }", "reviewer: { can: [edit, edit] }", "roles.reviewer.can[1]")]
    [InlineData("reviewer: { can: [] }", "reviewer: { can: edit }", "roles.reviewer.can")]
    [InlineData("reviewer: { can: [] }", "reviewer: {}", "roles.reviewer.can")]
    [InlineData("reviewer: { can: [] }", "reviewer: { can: [], may: [] }", "roles.reviewer.may")]
    [InlineData("reviewer: { can: [] }", "reviewer: [edit]", "roles.reviewer")]
    [InlineData("  reviewer: { can: [] }", "  reviewer: { can: [] }\n  Main Tester: { can: [] }", "roles.Main Tester")]
    [InlineData("roles:\n  author: { can: [create, edit, link, review-links, remove] }\n  reviewer: { can: [] }\n", "", "roles")]
    [InlineData("roles:\n  author: { can: [create, edit, link, review-links, remove] }\n  reviewer: { can: [] }\n", "roles: {}\n",
        "roles", "flow.draft.in-review[0]", "flow.draft.obsolete[0]", "flow.in-review.draft[0]", "flow.in-review.draft[1]",
        "flow.in-review.approved[0]", "flow.approved.obsolete[0]")]

    // AC-128
    [InlineData("  draft:     {", "  drft:      {", "flow.drft")]
    [InlineData("approved: [reviewer]", "aproved: [reviewer]", "flow.in-review.aproved")]
    [InlineData("approved: [reviewer]", "in-review: [reviewer]", "flow.in-review.in-review")]
    [InlineData("approved: [reviewer]", "approved: []", "flow.in-review.approved")]
    [InlineData("approved: [reviewer]", "approved:", "flow.in-review.approved")]
    [InlineData("approved: [reviewer]", "approved: reviewer", "flow.in-review.approved")]
    [InlineData("approved: [reviewer]", "approved: [reviewer, reviewer]", "flow.in-review.approved[1]")]
    [InlineData("  approved:  { obsolete: [author] }", "  approved: { obsolete: [author] }\n  obsolete: { draft: [author] }", "flow.obsolete")]
    [InlineData("  approved:  { obsolete: [author] }", "  approved: obsolete", "flow.approved")]
    [InlineData("    prefix: REQ\n", "    prefix: REQ\n    statuses: [draft]\n", "itemTypes.requirement.statuses")]
    [InlineData("from: testPlan", "from: plan", "linkTypes.checks.from")]
    [InlineData("from: testPlan, ", "", "linkTypes.checks.from")]
    [InlineData("suspectOnChange: true", "suspectOnChanges: true", "linkTypes.checks.suspectOnChanges")]

    // AC-55
    [InlineData("from: requirement, to: requirement", "from: requirement, to: requirement, required: true", "linkTypes.derivesFrom")]
    [InlineData("from: requirement, to: requirement", "from: requirement, to: testPlan, required: true",
        "linkTypes.checks", "linkTypes.derivesFrom")]
    public void Every_problem_is_at_its_place(string part, string replacement, params string[] places)
    {
        var file = Complete.ReplaceLineEndings("\n");
        Assert.Contains(part, file);
        var start = file.IndexOf(part, StringComparison.Ordinal);

        var result = TestWorkflows.Reader.Read(file[..start] + replacement + file[(start + part.Length)..]);

        Assert.Equal("workflow.invalid", result.Error?.Code);
        Assert.Equal(places.Order(), result.Error!.Problems!.Keys.Order());
    }

    [Theory]
    [InlineData("a: [")]
    [InlineData("just a text")]
    [InlineData("- a list")]
    [InlineData("")]
    public void A_file_that_is_no_map_has_one_problem(string file) =>
        Assert.Equal(["yaml"], TestWorkflows.Reader.Read(file).Error!.Problems!.Keys);

    [Fact]
    public void Without_item_types_there_is_no_workflow() =>
        Assert.Equal(["itemTypes"], TestWorkflows.Reader.Read($"schemaVersion: 3\nname: a\n{Flow}itemTypes: {{}}").Error!.Problems!.Keys);

    [Fact]
    public void Required_links_without_a_circle_are_fine()
    {
        var file = Complete.Replace("derivesFrom: { from: requirement, to: requirement }", "also: { from: testPlan, to: requirement, required: true }");

        Assert.True(TestWorkflows.Reader.Read(file).IsSuccess);
    }

    // The largest file that the API accepts, made to be expensive: the program must not end, and nobody should wait for long.
    [Fact]
    public void A_long_chain_of_required_links_is_read()
    {
        var file = new StringBuilder($"schemaVersion: 3\nname: long\n{Flow}itemTypes:\n");
        const int Types = 1500;
        for (var i = 0; i < Types; i++)
        {
            var prefix = $"{(char)('A' + (i / 676))}{(char)('A' + (i / 26 % 26))}{(char)('A' + (i % 26))}";
            file.Append($"  t{i}: {{prefix: {prefix}, fields: {{title: {{type: string, required: true}}}}}}\n");
        }

        file.Append("linkTypes:\n");
        for (var i = 1; i < Types; i++)
        {
            file.Append($"  l{i}: {{from: t{i - 1}, to: t{i}, required: true}}\n");
        }

        Assert.True(TestWorkflows.Reader.Read(file.ToString()).IsSuccess);
        file.Append($"  back: {{from: t{Types - 1}, to: t0, required: true}}\n");
        Assert.Equal(Types, TestWorkflows.Reader.Read(file.ToString()).Error!.Problems!.Count);
    }

    private static Result<WorkflowDefinition> ReadWithFlow(string flow)
    {
        var file = Complete.ReplaceLineEndings("\n");
        var (start, end) = (file.IndexOf("flow:", StringComparison.Ordinal), file.IndexOf("itemTypes:", StringComparison.Ordinal));
        return TestWorkflows.Reader.Read($"{file[..start]}flow: {flow}\n{file[end..]}");
    }

    private static string Describe(FlowStep step) => $"{step.From} to {step.To} by {string.Join(' ', step.Roles)}";
}
