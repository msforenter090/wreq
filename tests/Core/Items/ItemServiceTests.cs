using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Wreq.Core.Items;
using Wreq.Core.Links;
using Wreq.Core.Projects;
using Wreq.Core.Tests.Users;
using Wreq.Core.Tests.Workflows;
using Wreq.Core.Users;
using Wreq.Core.Workflows;

namespace Wreq.Core.Tests.Items;

public sealed class ItemServiceTests
{
    private const string Workflow = """
        schemaVersion: 2
        name: test
        itemTypes:
          requirement:
            prefix: REQ
            fields:
              title: { type: string, required: true }
              rationale: { type: markdown }
            statuses: [draft, approved, dropped, replaced]
            initialStatus: draft
            obsoleteStatuses: [dropped, replaced]
          acceptanceCriterion:
            prefix: AC
            fields: { title: { type: string, required: true } }
            statuses: [draft]
            initialStatus: draft
        linkTypes:
          verifies: { from: acceptanceCriterion, to: requirement, required: true }
          mentions: { from: acceptanceCriterion, to: requirement }
          derivesFrom: { from: requirement, to: requirement }
        """;

    private static readonly DateTime _created = TestUsers.Now.AddDays(-7);
    private static readonly UserRef _ana = new(Guid.NewGuid(), "Ana");

    private readonly IItemRepository _items = Substitute.For<IItemRepository>();
    private readonly ILinkRepository _links = Substitute.For<ILinkRepository>();
    private readonly User _ben = TestUsers.User();
    private readonly ItemService _service;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ItemServiceTests()
    {
        var projects = Substitute.For<IProjectRepository>();
        var workflows = Substitute.For<IWorkflowRepository>();
        var workflow = new WorkflowVersion(11, "test", 1, _created, _ana);
        projects.FindAsync("SHOP", Arg.Any<CancellationToken>())
            .Returns(new Project(5, "SHOP", "Web shop", workflow, _created, _ana));
        workflows.FindAsync("test", 1, Arg.Any<CancellationToken>()).Returns(new WorkflowFile(workflow, Workflow));
        var loader = new ProjectLoader(projects, workflows, new WorkflowDefinitions(TestWorkflows.Reader));
        _service = new ItemService(loader, _items, _links, new FakeTimeProvider(TestUsers.Now));
        _items.AddAsync(default!, default).ReturnsForAnyArgs(new StoredItem(40, 8));
        _items.UpdateAsync(default!, default).ReturnsForAnyArgs(true);
        _items.ChangeStatusAsync(default!, default).ReturnsForAnyArgs(true);
        _items.RemoveAsync(default!, default).ReturnsForAnyArgs(new ItemRemoval(true, []));
    }

    // AC-21, AC-92, AC-106
    [Theory]
    [InlineData("REQ")]
    [InlineData("requirement")]
    public async Task A_new_item_starts_in_the_initial_status_of_its_type(string type)
    {
        var created = (await _service.CreateAsync("SHOP", type, Content("Search", path: "~/a//b"), null, _ben, Ct)).Value;

        Assert.Equal("REQ-8", created.Number);
        Assert.Equal((1, "~/a/b"), (created.Item.Revision, created.Item.Path));
        Assert.Equal(new ItemVersion(1, "draft", IsOpen: true, TestUsers.Now, UserRef.To(_ben)), created.Item.Version);
        Assert.Equal((TestUsers.Now, UserRef.To(_ben)), (created.Item.CreatedAtUtc, created.Item.CreatedBy));
        Assert.Equal((TestUsers.Now, UserRef.To(_ben)), (created.Item.UpdatedAtUtc, created.Item.UpdatedBy));
        await _items.Received(1).AddAsync(
            Arg.Is<NewItem>(i => i.ProjectId == 5
                && i.PublicId == created.Item.PublicId
                && i.Type == "requirement"
                && i.Path == "~/a/b"
                && i.Status == "draft"
                && i.Fields.Count == 1
                && i.CreatedAtUtc == TestUsers.Now
                && i.CreatedById == _ben.Id),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Without_a_path_a_new_item_is_at_the_root() =>
        Assert.Equal("~", (await _service.CreateAsync("SHOP", "REQ", Content("Search"), null, _ben, Ct)).Value.Item.Path);

    // AC-22, AC-26
    [Theory]
    [InlineData("REQ", "", "a b", "fields.title,path")]
    [InlineData("XYZ", "Search", "a b", "path,type")]
    [InlineData(null, "Search", "~", "type")]
    public async Task An_item_that_is_not_right_is_not_stored(string? type, string title, string path, string places)
    {
        var result = await _service.CreateAsync("SHOP", type, Content(title, path: path), null, _ben, Ct);

        Assert.Equal((ErrorKind.Invalid, "item.invalid"), (result.Error!.Kind, result.Error.Code));
        Assert.Equal(places, string.Join(',', result.Error.Problems!.Keys.Order()));
        await _items.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task An_item_of_a_project_that_was_deleted_meanwhile_is_not_stored()
    {
        _items.AddAsync(default!, default).ReturnsForAnyArgs((StoredItem?)null);

        Assert.Equal("project.notFound", (await _service.CreateAsync("SHOP", "REQ", Content("Search"), null, _ben, Ct)).Error?.Code);
    }

    // AC-45, AC-23, AC-44
    [Fact]
    public async Task An_open_version_is_overwritten()
    {
        var id = Stored(version: 1, "draft", isOpen: true);

        var updated = (await _service.UpdateAsync("SHOP", id, 3, Content("New"), _ben, Ct)).Value.Item;

        Assert.Equal((4, 1, "draft", true), (updated.Revision, updated.Version.Version, updated.Version.Status, updated.Version.IsOpen));
        Assert.Equal(["title"], updated.Fields.Keys);
        Assert.Equal("~/old", updated.Path);
        Assert.Equal((_created, _ana), (updated.CreatedAtUtc, updated.CreatedBy));
        Assert.Equal((TestUsers.Now, UserRef.To(_ben)), (updated.UpdatedAtUtc, updated.UpdatedBy));
        await _items.Received(1).UpdateAsync(
            Arg.Is<ItemUpdate>(u => u.ItemId == 40
                && u.Revision == 3
                && u.Path == "~/old"
                && u.Version == 1
                && u.NewVersionStatus == null
                && u.Fields!.Count == 1
                && u.UpdatedAtUtc == TestUsers.Now
                && u.UpdatedById == _ben.Id),
            Arg.Any<CancellationToken>());
    }

    // AC-1, AC-46, AC-77
    [Theory]
    [InlineData("approved")]
    [InlineData("draft")]
    public async Task A_version_that_has_left_its_initial_status_once_is_kept(string status)
    {
        var id = Stored(version: 2, status, isOpen: false);

        var updated = (await _service.UpdateAsync("SHOP", id, 3, Content("New"), _ben, Ct)).Value.Item;

        Assert.Equal(new ItemVersion(3, "draft", IsOpen: true, TestUsers.Now, UserRef.To(_ben)), updated.Version);
        await _items.Received(1).UpdateAsync(
            Arg.Is<ItemUpdate>(u => u.Version == 3 && u.NewVersionStatus == "draft" && u.Fields != null), Arg.Any<CancellationToken>());
    }

    // AC-63
    [Fact]
    public async Task Moving_an_item_starts_no_version()
    {
        var id = Stored(version: 2, "approved", isOpen: false);

        var moved = (await _service.UpdateAsync("SHOP", id, 3, Content("Old", "Because", "~/new"), _ben, Ct)).Value.Item;

        Assert.Equal(("~/new", 2, "approved", 4), (moved.Path, moved.Version.Version, moved.Version.Status, moved.Revision));
        await _items.Received(1).UpdateAsync(
            Arg.Is<ItemUpdate>(u => u.Path == "~/new" && u.Version == 2 && u.NewVersionStatus == null && u.Fields == null),
            Arg.Any<CancellationToken>());
    }

    // AC-64
    [Theory]
    [InlineData(null)]
    [InlineData("~/old")]
    [InlineData("~//old/")]
    public async Task An_update_that_changes_nothing_writes_nothing(string? path)
    {
        var id = Stored(version: 2, "approved", isOpen: false);

        var result = (await _service.UpdateAsync("SHOP", id, 3, Content("Old", "Because", path), _ben, Ct)).Value.Item;

        Assert.Equal((3, 2, _ana), (result.Revision, result.Version.Version, result.UpdatedBy));
        await _items.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default);
    }

    // AC-4, AC-65
    [Theory]
    [InlineData(2, "item.staleRevision")]
    [InlineData(4, "item.staleRevision")]
    [InlineData(null, "item.invalid")]
    public async Task A_change_has_to_be_based_on_the_current_revision(int? revision, string code)
    {
        var id = Stored(version: 1, "draft", isOpen: true);

        var update = await _service.UpdateAsync("SHOP", id, revision, Content("New"), _ben, Ct);
        var status = await _service.ChangeStatusAsync("SHOP", id, revision, "approved", _ben, Ct);

        Assert.Equal((code, code), (update.Error?.Code, status.Error?.Code));
        Assert.Equal(revision is null ? ["revision"] : [], update.Error!.Problems?.Keys ?? []);
        await _items.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default);
        await _items.DidNotReceiveWithAnyArgs().ChangeStatusAsync(default!, default);
    }

    [Fact]
    public async Task A_change_at_the_same_moment_is_a_conflict()
    {
        var id = Stored(version: 1, "draft", isOpen: true);
        _items.UpdateAsync(default!, default).ReturnsForAnyArgs(false);
        _items.ChangeStatusAsync(default!, default).ReturnsForAnyArgs(false);

        var update = await _service.UpdateAsync("SHOP", id, 3, Content("New"), _ben, Ct);
        var status = await _service.ChangeStatusAsync("SHOP", id, 3, "approved", _ben, Ct);

        Assert.Equal((ErrorKind.Conflict, "item.concurrentUpdate"), (update.Error!.Kind, update.Error.Code));
        Assert.Equal((ErrorKind.Conflict, "item.concurrentUpdate"), (status.Error!.Kind, status.Error.Code));
    }

    // AC-47, AC-109
    [Fact]
    public async Task A_status_is_changed_without_a_new_version()
    {
        var id = Stored(version: 1, "draft", isOpen: true);

        var changed = (await _service.ChangeStatusAsync("SHOP", id, 3, "approved", _ben, Ct)).Value.Item;

        Assert.Equal((4, 1, "approved", false), (changed.Revision, changed.Version.Version, changed.Version.Status, changed.Version.IsOpen));
        Assert.Equal(UserRef.To(_ben), changed.UpdatedBy);
        await _items.Received(1).ChangeStatusAsync(
            new ItemStatusUpdate(40, 3, 1, "draft", "approved", TestUsers.Now, _ben.Id), Arg.Any<CancellationToken>());
    }

    // AC-77
    [Fact]
    public async Task Setting_back_does_not_open_the_version_again()
    {
        var id = Stored(version: 1, "approved", isOpen: false);

        Assert.False((await _service.ChangeStatusAsync("SHOP", id, 3, "draft", _ben, Ct)).Value.Item.Version.IsOpen);
    }

    // AC-48
    [Theory]
    [InlineData("done")]
    [InlineData("Approved")]
    [InlineData("")]
    [InlineData(null)]
    public async Task A_status_the_type_does_not_have_is_refused(string? status)
    {
        var id = Stored(version: 1, "draft", isOpen: true);

        var result = await _service.ChangeStatusAsync("SHOP", id, 3, status, _ben, Ct);

        Assert.Equal(["status"], result.Error!.Problems!.Keys);
        await _items.DidNotReceiveWithAnyArgs().ChangeStatusAsync(default!, default);
    }

    [Fact]
    public async Task The_status_it_already_has_is_no_change()
    {
        var id = Stored(version: 1, "draft", isOpen: true);

        var result = (await _service.ChangeStatusAsync("SHOP", id, 3, "draft", _ben, Ct)).Value.Item;

        Assert.Equal((3, true), (result.Revision, result.Version.IsOpen));
        await _items.DidNotReceiveWithAnyArgs().ChangeStatusAsync(default!, default);
    }

    // AC-118
    [Theory]
    [InlineData("dropped")]
    [InlineData("replaced")]
    public async Task An_obsolete_item_is_removed(string status)
    {
        var id = Stored(version: 2, status, isOpen: false);

        Assert.True((await _service.RemoveAsync("SHOP", id, 3, _ben, Ct)).IsSuccess);

        // Of the link types, only the one that a criterion always needs can keep the item here.
        await _items.Received(1).RemoveAsync(
            Arg.Is<RemovedItem>(r => r.ItemId == 40
                && r.Revision == 3
                && r.RequiredLinkTypes.SequenceEqual(new[] { "verifies" })
                && r.RemovedAtUtc == TestUsers.Now
                && r.RemovedById == _ben.Id),
            Arg.Any<CancellationToken>());
    }

    // AC-119
    [Theory]
    [InlineData("draft")]
    [InlineData("approved")]
    public async Task An_item_that_is_not_obsolete_stays(string status)
    {
        var id = Stored(version: 1, status, isOpen: status == "draft");

        var error = (await _service.RemoveAsync("SHOP", id, 3, _ben, Ct)).Error!;

        Assert.Equal((ErrorKind.Conflict, "item.notObsolete"), (error.Kind, error.Code));
        Assert.Equal($"REQ-8 has the status '{status}'. It can only be removed with one of these: dropped, replaced.", error.Message);
        await _items.DidNotReceiveWithAnyArgs().RemoveAsync(default!, default);
    }

    // AC-119
    [Fact]
    public async Task Without_obsolete_statuses_in_the_workflow_an_item_stays()
    {
        var item = Item(1, "draft", isOpen: false) with { Type = "acceptanceCriterion" };
        _items.FindAsync(5, item.PublicId, Arg.Any<CancellationToken>()).Returns(item);

        var error = (await _service.RemoveAsync("SHOP", item.PublicId.ToString(), 3, _ben, Ct)).Error!;

        Assert.Equal("item.notObsolete", error.Code);
        Assert.Contains("The workflow does not say with which status", error.Message);
        await _items.DidNotReceiveWithAnyArgs().RemoveAsync(default!, default);
    }

    // AC-121
    [Theory]
    [InlineData(new[] { 3 }, "REQ-8 has to stay, because AC-3 needs its link to it. Link it to another item first, or remove it too.")]
    [InlineData(new[] { 3, 12 },
        "REQ-8 has to stay, because AC-3, AC-12 need their links to it. Link them to another item first, or remove them too.")]
    public async Task An_item_that_others_need_stays_and_they_are_named(int[] criteria, string message)
    {
        var id = Stored(version: 1, "dropped", isOpen: false);
        _items.RemoveAsync(default!, default).ReturnsForAnyArgs(
            new ItemRemoval(false, [.. criteria.Select(number => new ItemNumber("acceptanceCriterion", number))]));

        var error = (await _service.RemoveAsync("SHOP", id, 3, _ben, Ct)).Error!;

        Assert.Equal((ErrorKind.Conflict, "item.needed", message), (error.Kind, error.Code, error.Message));
    }

    // AC-123
    [Fact]
    public async Task Removing_needs_the_current_revision()
    {
        var id = Stored(version: 1, "dropped", isOpen: false);

        Assert.Equal(["revision"], (await _service.RemoveAsync("SHOP", id, null, _ben, Ct)).Error!.Problems!.Keys);
        Assert.Equal("item.staleRevision", (await _service.RemoveAsync("SHOP", id, 2, _ben, Ct)).Error?.Code);
        await _items.DidNotReceiveWithAnyArgs().RemoveAsync(default!, default);

        _items.RemoveAsync(default!, default).ReturnsForAnyArgs(new ItemRemoval(false, []));
        Assert.Equal("item.concurrentUpdate", (await _service.RemoveAsync("SHOP", id, 3, _ben, Ct)).Error?.Code);
    }

    // AC-125
    [Fact]
    public async Task A_new_item_whose_target_was_removed_meanwhile_is_a_conflict()
    {
        var target = new LinkEnd(41, Guid.NewGuid(), "requirement", 9, "Old", 1, "dropped", 1);
        _links.FindEndsAsync(5, default!, default).ReturnsForAnyArgs([target]);
        _items.AddAsync(default!, default).ReturnsForAnyArgs((StoredItem?)null);

        var links = new Dictionary<string, IReadOnlyList<string?>?> { ["verifies"] = [target.PublicId.ToString()] };
        var content = new ItemContent(null, new Dictionary<string, object?> { ["title"] = "Checks" });
        var error = (await _service.CreateAsync("SHOP", "AC", content, links, _ben, Ct)).Error!;

        Assert.Equal((ErrorKind.Conflict, "link.itemGone"), (error.Kind, error.Code));
        Assert.Equal("project.notFound", (await _service.CreateAsync("SHOP", "REQ", Content("x"), null, _ben, Ct)).Error?.Code);
    }

    [Theory]
    [InlineData("REQ-8")]
    [InlineData("7f0c4e0e-6d0a-4b8e-9a53-0b9e2f0f5a11")]
    public async Task An_item_that_does_not_exist_is_not_found(string id)
    {
        Stored(version: 1, "draft", isOpen: true);

        Assert.Equal("item.notFound", (await _service.GetAsync("SHOP", id, Ct)).Error?.Code);
        Assert.Equal("item.notFound", (await _service.UpdateAsync("SHOP", id, 1, Content("x"), _ben, Ct)).Error?.Code);
        Assert.Equal("item.notFound", (await _service.ChangeStatusAsync("SHOP", id, 1, "draft", _ben, Ct)).Error?.Code);
        Assert.Equal("item.notFound", (await _service.RemoveAsync("SHOP", id, 1, _ben, Ct)).Error?.Code);
        Assert.Equal("item.notFound", (await _service.ListVersionsAsync("SHOP", id, Ct)).Error?.Code);
        Assert.Equal("item.notFound", (await _service.GetVersionAsync("SHOP", id, "1", Ct)).Error?.Code);
        Assert.Equal("item.notFound", (await _service.ListStatusChangesAsync("SHOP", id, Ct)).Error?.Code);
    }

    [Fact]
    public async Task Nothing_is_found_in_a_project_that_does_not_exist()
    {
        Assert.Equal("project.notFound", (await _service.SearchAsync("NONE", [], Ct)).Error?.Code);
        Assert.Equal("project.notFound", (await _service.GetAsync("NONE", "x", Ct)).Error?.Code);
        Assert.Equal("project.notFound", (await _service.RemoveAsync("NONE", "x", 1, _ben, Ct)).Error?.Code);
        Assert.Equal("project.notFound", (await _service.CreateAsync("NONE", "REQ", Content("x"), null, _ben, Ct)).Error?.Code);
    }

    [Theory]
    [InlineData("2")]
    [InlineData("0")]
    [InlineData("x")]
    public async Task A_version_that_does_not_exist_is_not_found(string version)
    {
        var id = Stored(version: 1, "draft", isOpen: true);

        Assert.Equal("item.versionNotFound", (await _service.GetVersionAsync("SHOP", id, version, Ct)).Error?.Code);
    }

    [Fact]
    public async Task A_search_that_is_not_valid_does_not_reach_the_database()
    {
        Assert.Equal("items.invalidQuery", (await _service.SearchAsync("SHOP", [new("type", "XYZ")], Ct)).Error?.Code);
        await _items.DidNotReceiveWithAnyArgs().SearchAsync(default, default!, default);

        _items.SearchAsync(5, Arg.Any<ItemFilter>(), Arg.Any<CancellationToken>()).Returns([Item(1, "draft", true)]);
        Assert.Equal("REQ-8", Assert.Single((await _service.SearchAsync("SHOP", [new("status", "draft")], Ct)).Value).Number);
        await _items.Received(1).SearchAsync(5, Arg.Is<ItemFilter>(f => f.Status == "draft"), Arg.Any<CancellationToken>());
    }

    private static ItemContent Content(string title, string? rationale = null, string? path = null) =>
        new(path, new Dictionary<string, object?> { ["title"] = title, ["rationale"] = rationale });

    private static Item Item(int version, string status, bool isOpen) => new(
        40,
        Guid.NewGuid(),
        "requirement",
        8,
        "~/old",
        3,
        new ItemVersion(version, status, isOpen, _created, _ana),
        new Dictionary<string, FieldValue> { ["title"] = new TextValue("Old"), ["rationale"] = new MarkdownValue("Because") },
        _created,
        _ana,
        _created,
        _ana);

    /// <summary>An item at revision 3.</summary>
    private string Stored(int version, string status, bool isOpen)
    {
        var item = Item(version, status, isOpen);
        _items.FindAsync(5, item.PublicId, Arg.Any<CancellationToken>()).Returns(item);
        return item.PublicId.ToString();
    }
}
