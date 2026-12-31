using Wreq.Core.Items;
using Wreq.Core.Tests.Workflows;
using Wreq.Core.Workflows;

namespace Wreq.Core.Tests.Items;

public sealed class ItemQueryTests
{
    private static readonly WorkflowDefinition _workflow = TestWorkflows.Reader.Read("""
        schemaVersion: 2
        name: test
        itemTypes:
          requirement:
            prefix: REQ
            fields:
              title: { type: string, required: true }
              kind: { type: enum, values: [functional, constraint] }
              estimate: { type: integer }
              text: { type: markdown }
            statuses: [draft, approved]
            initialStatus: draft
          testReport:
            kind: document
            prefix: TR
            fields:
              title: { type: string, required: true }
              kind: { type: enum, values: [manual] }
              estimate: { type: string }
              notes: { type: markdown }
            statuses: [draft, final]
            initialStatus: draft
          decision:
            prefix: ADR
            fields:
              title: { type: string, required: true }
              text: { type: string }
            statuses: [proposed]
            initialStatus: proposed
        """).Value;

    [Fact]
    public void Without_conditions_everything_is_found()
    {
        var filter = Read();

        Assert.Equal(["requirement", "testReport", "decision"], filter.Types);
        Assert.Equal((null, null), (filter.Path, filter.Status));
        Assert.Empty(filter.Words);
        Assert.Empty(filter.Fields);
    }

    [Theory]
    [InlineData("type", "REQ", "requirement")]
    [InlineData("type", "requirement", "requirement")]
    [InlineData("kind", "document", "testReport")]
    [InlineData("kind", "item", "requirement,decision")]
    [InlineData("REQ:field.kind", "functional", "requirement")]
    [InlineData("*:field.kind", "functional", "requirement,testReport")]
    [InlineData("*:field.title", "anything", "requirement,testReport,decision")]
    [InlineData("*:field.text", "x", "decision")]
    public void A_condition_leaves_the_types_that_can_match(string name, string value, string types) =>
        Assert.Equal(types, string.Join(',', Read((name, value)).Types));

    // AC-66
    [Fact]
    public void All_conditions_are_kept_together()
    {
        var filter = Read(
            ("q", " delete  Project "), ("type", "REQ"), ("path", "~/a//b/"), ("status", "approved"),
            ("REQ:field.kind", "constraint"), ("REQ:field.estimate", "3"));

        Assert.Equal(["requirement"], filter.Types);
        Assert.Equal(("~/a/b", "approved"), (filter.Path, filter.Status));
        Assert.Equal([new SearchWord("delete", null), new SearchWord("Project", null)], filter.Words);
        Assert.Equal([new FieldCondition("kind", "constraint", null), new FieldCondition("estimate", "3", 3)], filter.Fields);
    }

    // AC-108
    [Theory]
    [InlineData("REQ-7", "requirement", 7)]
    [InlineData("req-70", "requirement", 70)]
    [InlineData("Adr-1", "decision", 1)]
    [InlineData("REQ-07", null, 0)]
    [InlineData("REQ-", null, 0)]
    [InlineData("REQ-99999999999", null, 0)]
    [InlineData("XYZ-7", null, 0)]
    [InlineData("REQ-7,", null, 0)]
    public void A_word_can_be_the_number_of_an_item(string word, string? type, int number) =>
        Assert.Equal(type is null ? null : new ItemNumber(type, number), Assert.Single(Read(("q", word)).Words).Number);

    [Theory]
    [InlineData("type", "XYZ")]
    [InlineData("type", "")]
    [InlineData("kind", "documents")]
    [InlineData("path", "functional")]
    [InlineData("status", "aproved")]
    [InlineData("size", "5")]
    [InlineData("Type", "REQ")]
    [InlineData("REQ:kind", "functional")]
    [InlineData("REQ:field.", "functional")]
    [InlineData("XYZ:field.kind", "functional")]
    [InlineData("REQ:field.colour", "red")]
    [InlineData("*:field.colour", "red")]
    [InlineData("REQ:field.kind", "functionnal")]
    [InlineData("REQ:field.estimate", "five")]
    public void A_condition_that_can_never_hold_is_refused(string name, string value)
    {
        var error = ItemQuery.Read([KeyValuePair.Create(name, value)], _workflow).Error;

        Assert.Equal("items.invalidQuery", error?.Code);
        Assert.Equal([name], error!.Problems!.Keys);
    }

    // AC-30
    [Theory]
    [InlineData("REQ:field.text")]
    [InlineData("*:field.notes")]
    public void Markdown_fields_cannot_be_filtered(string name) => Assert.Contains(
        "Markdown fields cannot be filtered",
        Assert.Single(ItemQuery.Read([KeyValuePair.Create(name, "login")], _workflow).Error!.Problems![name]));

    [Fact]
    public void Conditions_for_fields_need_the_same_prefix() =>
        Assert.Equal(["TR:field.kind"], Problems(("REQ:field.kind", "functional"), ("TR:field.kind", "manual")));

    [Fact]
    public void Everything_that_is_wrong_is_said_at_once() => Assert.Equal(
        ["kind", "path", "q", "type"],
        Problems(("type", "X"), ("kind", "X"), ("path", "X"), ("q", new string('x', 201))).Order());

    [Fact]
    public void The_same_condition_twice_is_refused() => Assert.Equal(["type"], Problems(("type", "REQ"), ("type", "TR")));

    [Fact]
    public void A_status_has_to_exist_for_the_types_that_are_left()
    {
        Assert.Equal("final", Read(("status", "final")).Status);
        Assert.Equal(["status"], Problems(("status", "final"), ("type", "REQ")));
        Assert.Empty(Read(("status", "final"), ("type", "REQ"), ("kind", "document")).Types);
    }

    private static ItemFilter Read(params (string Name, string Value)[] conditions) =>
        ItemQuery.Read([.. conditions.Select(c => KeyValuePair.Create(c.Name, c.Value))], _workflow).Value;

    private static IEnumerable<string> Problems(params (string Name, string Value)[] conditions) =>
        ItemQuery.Read([.. conditions.Select(c => KeyValuePair.Create(c.Name, c.Value))], _workflow).Error!.Problems!.Keys;
}
