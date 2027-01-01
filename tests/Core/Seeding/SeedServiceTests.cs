using System.Text;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Wreq.Core.Items;
using Wreq.Core.Projects;
using Wreq.Core.Seeding;
using Wreq.Core.Tests.Users;
using Wreq.Core.Tests.Workflows;
using Wreq.Core.Users;
using Wreq.Core.Workflows;
using Wreq.Infrastructure.Files;

namespace Wreq.Core.Tests.Seeding;

public sealed class SeedServiceTests
{
    private const string Workflow = """
        schemaVersion: 3
        name: test
        roles: { author: { can: [create, edit, link, review-links, remove] } }
        flow:
          draft: { in-review: [author], approved: [author], obsolete: [author] }
          in-review: { draft: [author] }
          approved: { draft: [author], obsolete: [author] }
        itemTypes:
          requirement:
            prefix: REQ
            fields:
              title: { type: string, required: true }
              estimate: { type: integer, max: 100 }
              text: { type: markdown, required: true }
          acceptanceCriterion:
            prefix: AC
            fields: { title: { type: string, required: true } }
        linkTypes:
          verifies: { from: acceptanceCriterion, to: requirement, suspectOnChange: true, required: true }
          derivesFrom: { from: requirement, to: requirement }
        """;

    private const string Seed = """
        project: { key: SHOP, name: " Web shop ", workflow: { name: test } }
        items:
          - { id: AC-9, type: AC, title: Cancelled }
          - { id: REQ-6, type: requirement, path: ~/a//b, status: approved, title: Cancel, estimate: 5, text: { file: docs/a.md } }
          - { id: REQ-2, type: REQ, status: draft, title: "2027", estimate: , text: Words }
        links:
          - { type: verifies, from: AC-9, to: REQ-6 }
          - { type: derivesFrom, from: REQ-2, to: REQ-6 }
        """;

    private static readonly UserRef _ana = new(Guid.NewGuid(), "Ana");
    private static readonly WorkflowVersion _workflow = new(11, "test", 2, TestUsers.Now, _ana);

    private readonly IWorkflowService _uploads = Substitute.For<IWorkflowService>();
    private readonly IWorkflowRepository _workflows = Substitute.For<IWorkflowRepository>();
    private readonly IProjectRepository _projects = Substitute.For<IProjectRepository>();
    private readonly IItemRepository _items = Substitute.For<IItemRepository>();
    private readonly ISeedRepository _seeds = Substitute.For<ISeedRepository>();
    private readonly IUserRepository _users = Substitute.For<IUserRepository>();
    private readonly ISeedFolder _folder = Substitute.For<ISeedFolder>();
    private readonly User _author = TestUsers.User();
    private readonly SeedService _service;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public SeedServiceTests()
    {
        var time = new FakeTimeProvider(TestUsers.Now);
        _service = new SeedService(
            new SeedReader(new YamlReader()),
            _uploads,
            new WorkflowDefinitions(TestWorkflows.Reader),
            new NewProjectCheck(_workflows),
            _projects,
            _items,
            _seeds,
            new SeedAuthor(_users, time),
            time);
        _workflows.FindAsync("test", null, Arg.Any<CancellationToken>()).Returns(new WorkflowFile(_workflow, Workflow));
        _users.FindByEmailAsync(SeedAuthor.Key, Arg.Any<CancellationToken>()).Returns(_author);
        _seeds.AddAsync(default!, default).ReturnsForAnyArgs(true);
        _folder.ReadTextAsync("docs/a.md", Arg.Any<CancellationToken>()).Returns(("One\n\nTwo\n\n", null));
    }

    // AC-72, AC-75, AC-114, AC-115
    [Fact]
    public async Task Everything_in_the_file_is_stored_at_once()
    {
        SeededProject? stored = null;
        await _seeds.AddAsync(Arg.Do<SeededProject>(seed => stored = seed), Arg.Any<CancellationToken>());
        _seeds.ClearReceivedCalls();

        var summary = (await SeedAsync(Seed)).Value;

        Assert.Equal(new SeedSummary("SHOP", IsNew: true, 3, 2), summary);
        await _seeds.ReceivedWithAnyArgs(1).AddAsync(default!, default);
        Assert.Equal(new NewProject("SHOP", "Web shop", 11, TestUsers.Now, _author.Id), stored!.Project);
        Assert.Null(stored.ExistingId);
        Assert.Equal(
            ["acceptanceCriterion 9 ~ draft", "requirement 6 ~/a/b approved", "requirement 2 ~ draft"],
            stored.Items.Select(i => $"{i.Type} {i.Number} {i.Path} {i.Status}"));
        Assert.Equal(3, stored.Items.Select(i => i.PublicId).Distinct().Count());
        AssertFields(stored.Items[1], ("title", new TextValue("Cancel")), ("estimate", new IntegerValue(5)), ("text", new MarkdownValue("One\n\nTwo")));
        AssertFields(stored.Items[2], ("title", new TextValue("2027")), ("text", new MarkdownValue("Words")));
        Assert.Equal(["verifies 0 1", "derivesFrom 2 1"], stored.Links.Select(l => $"{l.Type} {l.From} {l.To}"));
    }

    // AC-39, AC-76, AC-116
    [Theory]
    [InlineData("title: Cancel,", "", "items.REQ-6.fields.title")]
    [InlineData("estimate: 5", "estimate: 5.5", "items.REQ-6.fields.estimate")]
    [InlineData("estimate: 5", "estimate: 101, version: 3", "items.REQ-6.fields.estimate", "items.REQ-6.fields.version")]
    [InlineData("text: Words", "text: [Words]", "items.REQ-2.fields.text")]
    [InlineData("text: Words", "text: { file: other.md }", "items.REQ-2.fields.text")]
    [InlineData("text: Words", "text: { file: docs/a.md, from: 3 }", "items.REQ-2.fields.text")]
    [InlineData("text: Words", "text: { file: [docs/a.md] }", "items.REQ-2.fields.text")]
    [InlineData("type: AC", "type: REQ", "items.AC-9.id", "items.AC-9.fields.text", "links[0].from")]
    [InlineData("type: AC", "type: XY", "items.AC-9.type")]
    [InlineData("path: ~/a//b, status: approved", "path: x, status: done", "items.REQ-6.path", "items.REQ-6.status")]
    [InlineData("type: verifies", "type: proves", "links[0].type", "items.AC-9.links.verifies")]
    [InlineData("from: AC-9, to: REQ-6", "from: REQ-6, to: AC-9", "links[0].from", "links[0].to", "items.AC-9.links.verifies")]
    [InlineData("from: AC-9, to: REQ-6", "from: AC-9, to: REQ-7", "links[0].to")]
    [InlineData("from: REQ-2, to: REQ-6", "from: REQ-2, to: REQ-2", "links[1].to")]
    [InlineData("type: derivesFrom, from: REQ-2", "type: verifies, from: AC-9", "links[1]")]
    [InlineData("  - { type: verifies, from: AC-9, to: REQ-6 }\n", "", "items.AC-9.links.verifies")]
    [InlineData("key: SHOP", "key: shop", "project.key")]
    [InlineData("name: test", "name: other", "project.workflow.name")]
    public async Task Every_problem_is_reported_and_nothing_is_stored(string part, string replacement, params string[] places)
    {
        _folder.ReadTextAsync("other.md", Arg.Any<CancellationToken>()).Returns((null, "Not read."));
        Assert.Contains(part, Seed);

        var error = (await SeedAsync(ReplaceFirst(Seed, part, replacement))).Error!;

        Assert.Equal((ErrorKind.Invalid, "seed.invalid"), (error.Kind, error.Code));
        Assert.Equal(places.Order(StringComparer.Ordinal), error.Problems!.Keys.Order(StringComparer.Ordinal));
        Assert.All(error.Problems.Values, messages => Assert.Single(messages));
        await _seeds.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
        await _users.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task A_field_whose_file_was_not_read_is_still_in_the_list_of_fields()
    {
        _folder.ReadTextAsync("other.md", Arg.Any<CancellationToken>()).Returns((null, "Not read."));

        var error = (await SeedAsync(Seed.Replace("text: Words", "text: { file: other.md }, texts: x"))).Error!;

        Assert.EndsWith("It has: title, estimate, text.", Assert.Single(error.Problems!["items.REQ-2.fields.texts"]));
    }

    // AC-73
    [Fact]
    public async Task Without_its_workflow_nothing_else_is_checked()
    {
        var error = (await SeedAsync(Seed.Replace("name: test", "name: other").Replace("title: Cancel,", ""))).Error!;

        Assert.Equal(["There is no workflow 'other'. Upload it first."], Assert.Single(error.Problems!).Value);
    }

    // AC-40
    [Theory]
    [InlineData(true, 11, "seed.projectNotEmpty")]
    [InlineData(false, 10, "seed.projectExists")]
    [InlineData(false, 11, null)]
    public async Task Only_an_empty_project_with_the_same_workflow_is_filled(bool hasItems, int workflowId, string? code)
    {
        _projects.FindAsync("SHOP", Arg.Any<CancellationToken>())
            .Returns(new Project(5, "SHOP", "Web shop", _workflow with { Id = workflowId, Version = 1 }, TestUsers.Now, _ana));
        _items.HasAnyAsync(5, Arg.Any<CancellationToken>()).Returns(hasItems);

        var result = await SeedAsync(Seed);

        Assert.Equal(code, result.Error?.Code);
        if (code is null)
        {
            Assert.False(result.Value.IsNew);
            await _seeds.Received(1).AddAsync(Arg.Is<SeededProject>(seed => seed.ExistingId == 5), Arg.Any<CancellationToken>());
        }
        else
        {
            Assert.Equal(ErrorKind.Conflict, result.Error!.Kind);
            await _seeds.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
        }
    }

    [Fact]
    public async Task A_project_that_changes_at_the_same_moment_is_a_conflict()
    {
        _seeds.AddAsync(default!, default).ReturnsForAnyArgs(false);

        Assert.Equal((ErrorKind.Conflict, "seed.projectExists"), ((await SeedAsync(Seed)).Error!.Kind, (await SeedAsync(Seed)).Error!.Code));
    }

    [Fact]
    public async Task A_file_that_is_no_text_is_refused() =>
        Assert.Equal(["yaml"], (await _service.SeedDataAsync(new byte[] { 0xFF, 0xFE, 0x00 }, _folder, Ct)).Error!.Problems!.Keys);

    // AC-38
    [Fact]
    public async Task A_workflow_is_uploaded_by_the_user_of_the_seed_files()
    {
        ReadOnlyMemory<byte> file = Encoding.UTF8.GetBytes(Workflow);
        _uploads.Check(file).Returns(new WorkflowDefinition("test", [], new Flow([]), [], []));
        _uploads.UploadAsync(file, _author, Arg.Any<CancellationToken>()).Returns(new WorkflowUpload(_workflow, IsNew: false));

        Assert.Equal(new WorkflowUpload(_workflow, IsNew: false), (await _service.SeedWorkflowAsync(file, Ct)).Value);
    }

    [Fact]
    public async Task A_workflow_that_is_not_valid_makes_no_user()
    {
        _uploads.Check(default).ReturnsForAnyArgs(new Error(ErrorKind.Invalid, "workflow.invalid", "No."));

        Assert.Equal("workflow.invalid", (await _service.SeedWorkflowAsync(default, Ct)).Error?.Code);
        await _uploads.DidNotReceiveWithAnyArgs().UploadAsync(default, default!, default);
        await _users.DidNotReceiveWithAnyArgs().FindByEmailAsync(default!, default);
    }

    [Fact]
    public async Task The_user_of_the_seed_files_is_made_once_and_nobody_can_sign_in_with_it()
    {
        _users.FindByEmailAsync(SeedAuthor.Key, Arg.Any<CancellationToken>()).Returns(null, null, _author);
        _users.AddAsync(default!, default).ReturnsForAnyArgs(true, false);
        var author = new SeedAuthor(_users, new FakeTimeProvider(TestUsers.Now));

        var added = await author.GetAsync(Ct);
        Assert.Equal(("Seed files", false, "", TestUsers.Now), (added.Name, added.IsActive, added.PasswordHash, added.CreatedAtUtc));
        Assert.NotEqual(SeedAuthor.Key, User.ToEmailKey(SeedAuthor.Key));

        // Another command makes it between looking and adding.
        Assert.Same(_author, await author.GetAsync(Ct));
    }

    private static string ReplaceFirst(string text, string part, string replacement)
    {
        var at = text.IndexOf(part, StringComparison.Ordinal);
        return text[..at] + replacement + text[(at + part.Length)..];
    }

    private static void AssertFields(SeededItem item, params (string Name, FieldValue Value)[] expected) =>
        Assert.Equal(expected.OrderBy(f => f.Name), item.Fields.Select(f => (f.Key, f.Value)).OrderBy(f => f.Key));

    private Task<Result<SeedSummary>> SeedAsync(string file) =>
        _service.SeedDataAsync(Encoding.UTF8.GetBytes(file.ReplaceLineEndings("\n")), _folder, Ct);
}
