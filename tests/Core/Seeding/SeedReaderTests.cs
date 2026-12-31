using Wreq.Core.Files;
using Wreq.Core.Seeding;
using Wreq.Infrastructure.Files;

namespace Wreq.Core.Tests.Seeding;

public sealed class SeedReaderTests
{
    private const string Complete = """
        project:
          key: SHOP
          name: Web shop
          workflow: { name: test, version: 2 }
        items:
          - id: REQ-6
            type: requirement
            path: ~/orders
            status: approved
            title: Cancel an order
            text: { file: docs/a.md }
          - { id: AC-9, type: AC }
        links:
          - { type: verifies, from: AC-9, to: REQ-6 }
        """;

    private readonly Problems _problems = new();

    [Fact]
    public void A_seed_file_is_read()
    {
        var seed = new SeedReader(new YamlReader()).Read(Complete, _problems)!;

        Assert.False(_problems.Any);
        Assert.Equal(("SHOP", "Web shop", "test", 2), (seed.ProjectKey, seed.ProjectName, seed.WorkflowName, seed.WorkflowVersion));
        Assert.Equal([new SeedId("REQ", 6), new SeedId("AC", 9)], seed.Items.Select(item => item.Id));
        Assert.Equal(("requirement", "~/orders", "approved"), (seed.Items[0].Type, seed.Items[0].Path, seed.Items[0].Status));
        Assert.Equal(["title", "text"], seed.Items[0].Fields.Select(field => field.Key));
        Assert.IsType<DataMap>(seed.Items[0].Fields[1].Value);
        Assert.Equal(("AC", null, null, 0), (seed.Items[1].Type, seed.Items[1].Path, seed.Items[1].Status, seed.Items[1].Fields.Count));
        Assert.Equal([new SeedFileLink("verifies", "AC-9", "REQ-6")], seed.Links);
    }

    [Theory]
    [InlineData(", version: 2", "")]
    [InlineData("path: ~/orders", "path: ~")]
    [InlineData("  - { type: verifies, from: AC-9, to: REQ-6 }", "")]
    [InlineData("id: REQ-6", "id: REQ-999999999")]
    public void What_is_optional_can_be_left_out(string part, string replacement)
    {
        Assert.NotNull(Read(part, replacement));
        Assert.False(_problems.Any);
    }

    // AC-116 for the id that is there twice
    [Theory]
    [InlineData("  key: SHOP\n", "", "project.key")]
    [InlineData("workflow: { name: test, version: 2 }", "workflow: test", "project.workflow")]
    [InlineData("version: 2", "version: 0", "project.workflow.version")]
    [InlineData("version: 2", "version: 99999999999", "project.workflow.version")]
    [InlineData("version: 2", "version: two, latest: true", "project.workflow.version", "project.workflow.latest")]
    [InlineData("name: Web shop", "name: Web shop\n  description: x", "project.description")]
    [InlineData("AC-9, type", "REQ-6, type", "items[1].id")]
    [InlineData("id: AC-9, type: AC", "id: AC-09", "items[1].id", "items[1].type")]
    [InlineData("AC-9, type", "AC-0, type", "items[1].id")]
    [InlineData("AC-9, type", "AC-1000000000, type", "items[1].id")]
    [InlineData("AC-9, type", "ac-9, type", "items[1].id")]
    [InlineData("AC-9, type", "AC9, type", "items[1].id")]
    [InlineData("status: approved", "status: [approved]", "items[0].status")]
    [InlineData("- { id: AC-9, type: AC }", "- AC-9", "items[1]")]
    [InlineData("from: AC-9", "source: AC-9", "links[0].from", "links[0].source")]
    [InlineData("links:", "link:", "link")]
    [InlineData("    title: Cancel an order", "    title: Cancel an order\n    title: Twice", "yaml")]
    public void Every_problem_is_at_its_place(string part, string replacement, params string[] places)
    {
        Assert.Null(Read(part, replacement));

        Assert.Equal(places.Order(), _problems.ToError("", "").Problems!.Keys.Order());
    }

    [Fact]
    public void An_id_that_is_there_twice_is_named_with_its_first_place()
    {
        Read("AC-9, type", "REQ-6, type");

        Assert.Equal(["The id REQ-6 is there twice. The other one is at items[0]."], _problems.ToError("", "").Problems!["items[1].id"]);
    }

    private SeedFile? Read(string part, string replacement)
    {
        Assert.Contains(part, Complete);
        return new SeedReader(new YamlReader()).Read(Complete.Replace(part, replacement), _problems);
    }
}
