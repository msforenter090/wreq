using NSubstitute;
using Wreq.Core.Common;
using Wreq.Core.Items;
using Wreq.Core.Links;
using Wreq.Core.Projects;
using Wreq.Core.Workflows;

namespace Wreq.Core.Tests.Items;

/// <summary>ItemService with mocked data providers: what it asks them to do, and how often.</summary>
public class ItemServiceTests
{
    private static readonly Guid ItemId = Guid.Parse("3f2b8c1e-0000-4000-8000-000000000001");
    private readonly IItemRepository _items = Substitute.For<IItemRepository>();
    private readonly IProjectRepository _projects = Substitute.For<IProjectRepository>();
    private readonly IWorkflowRepository _workflows = Substitute.For<IWorkflowRepository>();
    private readonly FixedClock _clock = new();

    public ItemServiceTests()
    {
        TestProject.Setup(_projects, _workflows);
        _items.UpdateAsync(Arg.Any<StoredItem>(), Arg.Any<CancellationToken>()).Returns(true);
        _items.AddVersionAsync(Arg.Any<StoredItem>(), Arg.Any<CancellationToken>()).Returns(true);
        _items.SetStatusAsync(Arg.Any<StoredItem>(), Arg.Any<CancellationToken>()).Returns(true);
        _items.ListVersionsAsync(Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns([]);
    }

    private ItemService CreateService() => new(_items, _projects, _workflows, TestUser.Current, _clock);

    private static Dictionary<string, object?> RequirementFields() => new()
    {
        ["title"] = "Pin a project",
        ["kind"] = "functional",
        ["text"] = "A project is pinned.",
    };

    private static StoredItem Existing() => new(
        ItemId, TestProject.Key, "requirement", ItemPath.Parse("~/requirements").Value!, 1, 5, "draft",
        new Dictionary<string, FieldValue> { ["title"] = FieldValue.Text("Old") },
        FixedClock.Default.UtcDateTime.AddDays(-1), TestUser.Reference, FixedClock.Default.UtcDateTime.AddDays(-1), TestUser.Reference);

    // Approved at version 2, with the same field values RequirementFields() gives.
    private static StoredItem Approved() => Existing() with
    {
        Version = 2,
        Status = "approved",
        LeftInitialStatus = true,
        Fields = new Dictionary<string, FieldValue>
        {
            ["title"] = FieldValue.Text("Pin a project"),
            ["kind"] = FieldValue.Text("functional"),
            ["text"] = FieldValue.Markdown("A project is pinned."),
        },
    };

    private void Stored(StoredItem item) => _items.GetAsync(TestProject.Key, ItemId, Arg.Any<CancellationToken>()).Returns(item);

    private async Task AssertPinnedWorkflowReadOnce()
    {
        await _projects.Received(1).GetAsync(TestProject.Key, Arg.Any<CancellationToken>());
        await _workflows.Received(1).GetAsync("items", 1, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Create_by_prefix_adds_the_item_once_in_its_initial_status()
    {
        var result = await CreateService().CreateAsync(TestProject.Key, new CreateItem("REQ", "~/requirements/", RequirementFields()));

        var item = result.Value!;
        Assert.Equal(("requirement", "/requirements", 1, "draft"), (item.Type, item.Path.Value, item.Version, item.Status));
        Assert.Equal(FieldValue.Markdown("A project is pinned."), item.Fields["text"]);
        Assert.Equal((_clock.Now.UtcDateTime, TestUser.Reference), (item.CreatedAtUtc, item.CreatedBy));
        Assert.Equal((_clock.Now.UtcDateTime, TestUser.Reference), (item.UpdatedAtUtc, item.UpdatedBy));
        Assert.Equal(1, item.Revision);
        Assert.NotEqual(Guid.Empty, item.Id);
        await _items.Received(1).AddAsync(item, Arg.Is<IReadOnlyList<NewLink>>(l => l.Count == 0), Arg.Any<CancellationToken>());
        Assert.Single(_items.ReceivedCalls());
        await AssertPinnedWorkflowReadOnce();
    }

    [Fact]
    public async Task Create_by_type_name_without_path_puts_the_item_at_the_root()
    {
        var result = await CreateService().CreateAsync(
            TestProject.Key, new CreateItem("acceptanceCriterion", null, new Dictionary<string, object?> { ["title"] = "Pinned" }));

        Assert.True(result.Value!.Path.IsRoot);
        Assert.Equal("proposed", result.Value.Status);
    }

    [Theory]
    [InlineData("", "type")]
    [InlineData("XX", "type")]
    public async Task Create_with_unknown_type_writes_nothing(string type, string errorPath)
    {
        var result = await CreateService().CreateAsync(TestProject.Key, new CreateItem(type, null, RequirementFields()));

        Assert.Contains(result.Error!.Details!, e => e.Path == errorPath);
        Assert.Empty(_items.ReceivedCalls());
    }

    [Fact]
    public async Task Create_with_invalid_fields_and_path_reports_all_errors_and_writes_nothing()
    {
        var fields = RequirementFields();
        fields["kind"] = "other";

        var result = await CreateService().CreateAsync(TestProject.Key, new CreateItem("REQ", "~/-x", fields));

        Assert.Equal(["path", "fields.kind"], result.Error!.Details!.Select(e => e.Path));
        Assert.Empty(_items.ReceivedCalls());
    }

    [Fact]
    public async Task Create_in_unknown_project_does_not_query_workflows_or_items()
    {
        _projects.GetAsync("NOPE", Arg.Any<CancellationToken>()).Returns((StoredProject?)null);

        var result = await CreateService().CreateAsync("NOPE", new CreateItem("REQ", null, RequirementFields()));

        Assert.Equal(ErrorKind.NotFound, result.Error!.Kind);
        Assert.Empty(_workflows.ReceivedCalls());
        Assert.Empty(_items.ReceivedCalls());
    }

    [Fact]
    public async Task Get_asks_the_repository_once()
    {
        _items.GetAsync(TestProject.Key, ItemId, Arg.Any<CancellationToken>()).Returns(Existing());

        var result = await CreateService().GetAsync(TestProject.Key, ItemId);

        Assert.Equal(ItemId, result.Value!.Id);
        await _items.Received(1).GetAsync(TestProject.Key, ItemId, Arg.Any<CancellationToken>());
        Assert.Single(_items.ReceivedCalls());
    }

    [Fact]
    public async Task Get_missing_item_is_not_found()
    {
        var result = await CreateService().GetAsync(TestProject.Key, ItemId);

        Assert.Equal(ErrorKind.NotFound, result.Error!.Kind);
    }

    [Fact]
    public async Task Update_in_the_initial_status_overwrites_once_and_keeps_path_version_status_and_creation()
    {
        _items.GetAsync(TestProject.Key, ItemId, Arg.Any<CancellationToken>()).Returns(Existing());

        var result = await CreateService().UpdateAsync(TestProject.Key, ItemId, new UpdateItem(5, null, RequirementFields()));

        var item = result.Value!;
        Assert.Equal(("/requirements", 1, 6, "draft"), (item.Path.Value, item.Version, item.Revision, item.Status));
        Assert.Equal(FieldValue.Text("Pin a project"), item.Fields["title"]);
        Assert.Equal(Existing().CreatedAtUtc, item.CreatedAtUtc);
        Assert.Equal(_clock.Now.UtcDateTime, item.UpdatedAtUtc);
        await _items.Received(1).GetAsync(TestProject.Key, ItemId, Arg.Any<CancellationToken>());
        await _items.Received(1).UpdateAsync(item, Arg.Any<CancellationToken>());
        Assert.Equal(2, _items.ReceivedCalls().Count());
        await AssertPinnedWorkflowReadOnce();
    }

    [Fact]
    public async Task Update_with_a_path_moves_the_item()
    {
        _items.GetAsync(TestProject.Key, ItemId, Arg.Any<CancellationToken>()).Returns(Existing());

        var result = await CreateService().UpdateAsync(TestProject.Key, ItemId, new UpdateItem(5, "~/moved", RequirementFields()));

        Assert.Equal("/moved", result.Value!.Path.Value);
    }

    [Fact]
    public async Task Update_of_missing_item_is_not_found_and_writes_nothing()
    {
        var result = await CreateService().UpdateAsync(TestProject.Key, ItemId, new UpdateItem(5, null, RequirementFields()));

        Assert.Equal(ErrorKind.NotFound, result.Error!.Kind);
        await _items.DidNotReceive().UpdateAsync(Arg.Any<StoredItem>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Update_with_invalid_fields_writes_nothing()
    {
        _items.GetAsync(TestProject.Key, ItemId, Arg.Any<CancellationToken>()).Returns(Existing());

        var result = await CreateService().UpdateAsync(TestProject.Key, ItemId, new UpdateItem(5, null, new Dictionary<string, object?>()));

        Assert.Equal(ErrorKind.Validation, result.Error!.Kind);
        await _items.DidNotReceive().UpdateAsync(Arg.Any<StoredItem>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task List_without_filters_asks_for_every_type_once()
    {
        _items.ListAsync(Arg.Any<ItemQuery>(), Arg.Any<CancellationToken>()).Returns([Existing()]);

        var result = await CreateService().ListAsync(TestProject.Key, ItemSearch.All);

        Assert.Single(result.Value!);
        await _items.Received(1).ListAsync(
            Arg.Is<ItemQuery>(q => q.ProjectKey == TestProject.Key &&
                q.Types.SequenceEqual(new[] { "requirement", "acceptanceCriterion", "testPlan", "behavioralTest" }) &&
                q.Under == null && q.Conditions.Count == 0),
            Arg.Any<CancellationToken>());
        await AssertPinnedWorkflowReadOnce();
    }

    [Fact]
    public async Task List_with_a_prefix_condition_searches_only_that_type()
    {
        var search = ItemSearch.All with { Fields = [new FieldFilter("REQ", "kind", "functional")] };

        await CreateService().ListAsync(TestProject.Key, search);

        await _items.Received(1).ListAsync(
            Arg.Is<ItemQuery>(q => q.Types.SequenceEqual(new[] { "requirement" }) &&
                q.Conditions.Single() == new FieldCondition("kind", "functional", null)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task List_with_a_star_condition_searches_every_type_that_has_the_field()
    {
        var search = ItemSearch.All with { Fields = [new FieldFilter(FieldFilter.AnyType, "kind", "functional")] };

        await CreateService().ListAsync(TestProject.Key, search);

        await _items.Received(1).ListAsync(
            Arg.Is<ItemQuery>(q => q.Types.SequenceEqual(new[] { "requirement", "acceptanceCriterion" })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task List_passes_integer_conditions_and_the_path()
    {
        var path = ItemPath.Parse("~/requirements").Value!;
        var search = new ItemSearch("requirement", null, path, [new FieldFilter("REQ", "estimate", "3")]);

        await CreateService().ListAsync(TestProject.Key, search);

        await _items.Received(1).ListAsync(
            Arg.Is<ItemQuery>(q => q.Under == path && q.Conditions.Single() == new FieldCondition("estimate", "3", 3)),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("XX", "kind", "x", "No item type has the prefix 'XX'.")]
    [InlineData("REQ", "colour", "x", "Item type 'requirement' has no field 'colour'.")]
    [InlineData("*", "colour", "x", "No item type has a field 'colour'.")]
    [InlineData("REQ", "text", "x", "Markdown fields cannot be filtered.")]
    [InlineData("REQ", "estimate", "three", "Must be a whole number.")]
    public async Task List_with_an_invalid_condition_does_not_query_items(string prefix, string field, string value, string message)
    {
        var filter = new FieldFilter(prefix, field, value);

        var result = await CreateService().ListAsync(TestProject.Key, ItemSearch.All with { Fields = [filter] });

        Assert.Contains(new Wreq.Core.Common.ValidationError(filter.Key, message), result.Error!.Details!);
        Assert.Empty(_items.ReceivedCalls());
    }

    [Fact]
    public async Task List_passes_the_words_of_the_text_and_the_ids()
    {
        Guid[] ids = [Guid.NewGuid()];

        await CreateService().ListAsync(TestProject.Key, ItemSearch.All with { Text = " delete  a\tproject ", Ids = ids });

        await _items.Received(1).ListAsync(
            Arg.Is<ItemQuery>(q => q.Words!.SequenceEqual(new[] { "delete", "a", "project" }) && q.Ids == ids && q.Types.Count == 4),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task List_with_a_status_searches_only_types_that_have_it()
    {
        await CreateService().ListAsync(TestProject.Key, ItemSearch.All with { Status = "proposed" });

        await _items.Received(1).ListAsync(
            Arg.Is<ItemQuery>(q => q.Status == "proposed" && q.Types.SequenceEqual(new[] { "acceptanceCriterion" })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task List_with_an_unknown_status_and_no_words_reports_both_and_does_not_query_items()
    {
        var result = await CreateService().ListAsync(TestProject.Key, ItemSearch.All with { Status = "done", Text = "  " });

        Assert.Equal(["status", "q"], result.Error!.Details!.Select(d => d.Path));
        Assert.Empty(_items.ReceivedCalls());
    }

    [Theory]
    [InlineData(ItemSearch.MaxTextLength, true)]
    [InlineData(ItemSearch.MaxTextLength + 1, false)]
    public async Task List_limits_the_length_of_the_text(int length, bool allowed)
    {
        _items.ListAsync(Arg.Any<ItemQuery>(), Arg.Any<CancellationToken>()).Returns([]);

        var result = await CreateService().ListAsync(TestProject.Key, ItemSearch.All with { Text = new string('x', length) });

        Assert.Equal(allowed, result.IsSuccess);
        await _items.Received(allowed ? 1 : 0).ListAsync(Arg.Any<ItemQuery>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task List_with_an_unknown_type_does_not_query_items()
    {
        var result = await CreateService().ListAsync(TestProject.Key, ItemSearch.All with { Type = "XX" });

        Assert.Equal("type", Assert.Single(result.Error!.Details!).Path);
        Assert.Empty(_items.ReceivedCalls());
    }

    [Fact]
    public async Task List_whose_filters_exclude_every_type_returns_nothing_without_querying_items()
    {
        var result = await CreateService().ListAsync(TestProject.Key, ItemSearch.All with { Type = "AC", Kind = ItemKind.Document });

        Assert.Empty(result.Value!);
        Assert.Empty(_items.ReceivedCalls());
    }

    // AC-1, AC-46: a changed approved item gets a new version, back in the initial status.
    [Fact]
    public async Task Update_in_another_status_adds_one_version_in_the_initial_status()
    {
        Stored(Approved());
        var fields = RequirementFields();
        fields["title"] = "Changed";

        var result = await CreateService().UpdateAsync(TestProject.Key, ItemId, new UpdateItem(5, "~/moved", fields));

        var item = result.Value!;
        Assert.Equal((3, 6, "draft", "/moved"), (item.Version, item.Revision, item.Status, item.Path.Value));
        Assert.Equal(FieldValue.Text("Changed"), item.Fields["title"]);
        Assert.Equal((Approved().CreatedAtUtc, _clock.Now.UtcDateTime), (item.CreatedAtUtc, item.UpdatedAtUtc));
        await _items.Received(1).AddVersionAsync(item, Arg.Any<CancellationToken>());
        Assert.Equal(2, _items.ReceivedCalls().Count()); // the read and the new version, no overwrite
        await AssertPinnedWorkflowReadOnce();
    }

    // AC-77: back in the initial status, the text that was approved is still kept.
    [Fact]
    public async Task Update_of_an_item_set_back_to_the_initial_status_adds_one_version()
    {
        Stored(Approved() with { Status = "draft" });
        var fields = RequirementFields();
        fields["title"] = "Changed";

        var result = await CreateService().UpdateAsync(TestProject.Key, ItemId, new UpdateItem(5, null, fields));

        var item = result.Value!;
        Assert.Equal((3, 6, "draft", false), (item.Version, item.Revision, item.Status, item.LeftInitialStatus));
        await _items.Received(1).AddVersionAsync(item, Arg.Any<CancellationToken>());
        Assert.Equal(2, _items.ReceivedCalls().Count()); // the read and the new version, no overwrite
    }

    [Fact]
    public async Task Moving_an_item_set_back_to_the_initial_status_adds_no_version()
    {
        Stored(Approved() with { Status = "draft" });

        var result = await CreateService().UpdateAsync(TestProject.Key, ItemId, new UpdateItem(5, "~/moved", RequirementFields()));

        Assert.Equal((2, true), (result.Value!.Version, result.Value.LeftInitialStatus));
        await _items.Received(1).UpdateAsync(result.Value, Arg.Any<CancellationToken>());
        await _items.DidNotReceive().AddVersionAsync(Arg.Any<StoredItem>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Update_that_removes_an_optional_field_adds_a_version()
    {
        Stored(Approved() with { Fields = new Dictionary<string, FieldValue>(Approved().Fields) { ["estimate"] = FieldValue.Integer(3) } });

        var result = await CreateService().UpdateAsync(TestProject.Key, ItemId, new UpdateItem(5, null, RequirementFields()));

        Assert.Equal(3, result.Value!.Version);
        await _items.Received(1).AddVersionAsync(result.Value, Arg.Any<CancellationToken>());
    }

    // AC-63
    [Fact]
    public async Task Update_of_only_the_path_keeps_version_and_status()
    {
        Stored(Approved());

        var result = await CreateService().UpdateAsync(TestProject.Key, ItemId, new UpdateItem(5, "~/moved", RequirementFields()));

        Assert.Equal((2, 6, "approved", "/moved"), (result.Value!.Version, result.Value.Revision, result.Value.Status, result.Value.Path.Value));
        await _items.Received(1).UpdateAsync(result.Value, Arg.Any<CancellationToken>());
        await _items.DidNotReceive().AddVersionAsync(Arg.Any<StoredItem>(), Arg.Any<CancellationToken>());
    }

    // AC-64
    [Fact]
    public async Task Update_that_changes_nothing_writes_nothing()
    {
        Stored(Approved());

        var result = await CreateService().UpdateAsync(TestProject.Key, ItemId, new UpdateItem(5, "~/requirements/", RequirementFields()));

        Assert.Equal((2, 5, "approved"), (result.Value!.Version, result.Value.Revision, result.Value.Status));
        Assert.Single(_items.ReceivedCalls()); // only the read
    }

    [Theory]
    [InlineData("draft")]
    [InlineData("approved")]
    public async Task Update_that_loses_a_race_is_a_conflict(string status)
    {
        Stored(Existing() with { Status = status, LeftInitialStatus = status != "draft" });
        _items.UpdateAsync(Arg.Any<StoredItem>(), Arg.Any<CancellationToken>()).Returns(false);
        _items.AddVersionAsync(Arg.Any<StoredItem>(), Arg.Any<CancellationToken>()).Returns(false);

        var result = await CreateService().UpdateAsync(TestProject.Key, ItemId, new UpdateItem(5, null, RequirementFields()));

        Assert.Equal((ErrorKind.Conflict, "item.concurrentUpdate"), (result.Error!.Kind, result.Error.Code));
    }

    // AC-47: any declared status can follow any other, on the same version. AC-77: the version is final from then on.
    [Theory]
    [InlineData("draft", "approved")]
    [InlineData("approved", "draft")]
    public async Task Set_status_writes_it_once_and_keeps_version_and_fields(string from, string to)
    {
        Stored(Approved() with { Status = from, LeftInitialStatus = from != "draft" });

        var result = await CreateService().SetStatusAsync(TestProject.Key, ItemId, 5, to);

        var item = result.Value!;
        Assert.Equal((2, 6, to, _clock.Now.UtcDateTime), (item.Version, item.Revision, item.Status, item.UpdatedAtUtc));
        Assert.True(item.LeftInitialStatus);
        Assert.Equal(Approved().Fields, item.Fields);
        await _items.Received(1).SetStatusAsync(item, Arg.Any<CancellationToken>());
        Assert.Equal(2, _items.ReceivedCalls().Count());
        await AssertPinnedWorkflowReadOnce();
    }

    [Fact]
    public async Task Set_the_status_it_already_has_writes_nothing()
    {
        Stored(Approved());

        var result = await CreateService().SetStatusAsync(TestProject.Key, ItemId, 5, "approved");

        Assert.True(result.IsSuccess);
        Assert.Single(_items.ReceivedCalls());
    }

    // AC-48: "accepted" is a status, but of another item type.
    [Theory]
    [InlineData("accepted", "Must be one of: draft, approved.")]
    [InlineData("", "Required.")]
    public async Task Set_a_status_the_type_does_not_have_writes_nothing(string status, string message)
    {
        Stored(Approved());

        var result = await CreateService().SetStatusAsync(TestProject.Key, ItemId, 5, status);

        Assert.Equal([new ValidationError("status", message)], result.Error!.Details!);
        Assert.Single(_items.ReceivedCalls());
    }

    [Fact]
    public async Task Set_status_of_missing_item_is_not_found_and_writes_nothing()
    {
        var result = await CreateService().SetStatusAsync(TestProject.Key, ItemId, 5, "approved");

        Assert.Equal(ErrorKind.NotFound, result.Error!.Kind);
        Assert.Single(_items.ReceivedCalls());
    }

    [Fact]
    public async Task Set_status_that_loses_a_race_is_a_conflict()
    {
        Stored(Approved());
        _items.SetStatusAsync(Arg.Any<StoredItem>(), Arg.Any<CancellationToken>()).Returns(false);

        var result = await CreateService().SetStatusAsync(TestProject.Key, ItemId, 5, "draft");

        Assert.Equal(ErrorKind.Conflict, result.Error!.Kind);
    }

    [Fact]
    public async Task List_versions_asks_the_repository_once()
    {
        ItemVersionSummary[] versions = [new(1, "approved", FixedClock.Default.UtcDateTime, TestUser.Reference)];
        _items.ListVersionsAsync(TestProject.Key, ItemId, Arg.Any<CancellationToken>()).Returns(versions);

        var result = await CreateService().ListVersionsAsync(TestProject.Key, ItemId);

        Assert.Equal(versions, result.Value!);
        await _items.Received(1).ListVersionsAsync(TestProject.Key, ItemId, Arg.Any<CancellationToken>());
        Assert.Single(_items.ReceivedCalls());
    }

    [Fact]
    public async Task List_versions_of_missing_item_is_not_found()
    {
        var result = await CreateService().ListVersionsAsync(TestProject.Key, ItemId);

        Assert.Equal("item.notFound", result.Error!.Code);
    }

    [Fact]
    public async Task Get_version_asks_the_repository_once()
    {
        var version = new ItemVersionDetails(1, "approved", Approved().Fields, FixedClock.Default.UtcDateTime, TestUser.Reference);
        _items.GetVersionAsync(TestProject.Key, ItemId, 1, Arg.Any<CancellationToken>()).Returns(version);

        var result = await CreateService().GetVersionAsync(TestProject.Key, ItemId, 1);

        Assert.Same(version, result.Value);
        await _items.Received(1).GetVersionAsync(TestProject.Key, ItemId, 1, Arg.Any<CancellationToken>());
        Assert.Single(_items.ReceivedCalls());
    }

    [Fact]
    public async Task Get_missing_version_is_not_found()
    {
        var result = await CreateService().GetVersionAsync(TestProject.Key, ItemId, 9);

        Assert.Equal((ErrorKind.NotFound, "item.versionNotFound"), (result.Error!.Kind, result.Error.Code));
    }

    // AC-4: checked before the fields, which are invalid here too.
    [Theory]
    [InlineData(4)]
    [InlineData(6)]
    public async Task Update_not_based_on_the_current_revision_is_a_conflict_and_writes_nothing(int revision)
    {
        Stored(Approved());

        var result = await CreateService().UpdateAsync(
            TestProject.Key, ItemId, new UpdateItem(revision, null, new Dictionary<string, object?>()));

        Assert.Equal((ErrorKind.Conflict, "item.staleRevision"), (result.Error!.Kind, result.Error.Code));
        Assert.Contains("is at revision 5", result.Error.Message, StringComparison.Ordinal);
        Assert.Single(_items.ReceivedCalls()); // only the read
    }

    // AC-65
    [Fact]
    public async Task Update_without_a_revision_is_reported_with_the_other_errors_and_writes_nothing()
    {
        Stored(Approved());
        var fields = RequirementFields();
        fields["kind"] = "other";

        var result = await CreateService().UpdateAsync(TestProject.Key, ItemId, new UpdateItem(null, null, fields));

        Assert.Equal(["revision", "fields.kind"], result.Error!.Details!.Select(e => e.Path));
        Assert.Single(_items.ReceivedCalls());
    }

    // AC-51: also when the status is the one it already has, or unknown.
    [Theory]
    [InlineData("draft")]
    [InlineData("approved")]
    [InlineData("done")]
    public async Task Set_status_not_based_on_the_current_revision_is_a_conflict_and_writes_nothing(string status)
    {
        Stored(Approved());

        var result = await CreateService().SetStatusAsync(TestProject.Key, ItemId, 4, status);

        Assert.Equal((ErrorKind.Conflict, "item.staleRevision"), (result.Error!.Kind, result.Error.Code));
        Assert.Single(_items.ReceivedCalls());
    }

    [Fact]
    public async Task Set_status_without_a_revision_is_reported_with_the_other_errors_and_writes_nothing()
    {
        Stored(Approved());

        var result = await CreateService().SetStatusAsync(TestProject.Key, ItemId, null, "done");

        Assert.Equal(["revision", "status"], result.Error!.Details!.Select(e => e.Path));
        Assert.Single(_items.ReceivedCalls());
    }

    private static readonly Guid TargetA = Guid.Parse("00000000-0000-4000-8000-00000000000a");
    private static readonly Guid TargetB = Guid.Parse("00000000-0000-4000-8000-00000000000b");

    private static CreateItem Create(string type, params (string LinkType, Guid[] Ids)[] links) => new(
        type, null, new Dictionary<string, object?> { ["title"] = "T" },
        links.ToDictionary(l => l.LinkType, l => (IReadOnlyList<Guid>)l.Ids));

    private void Targets(params LinkEnd[] ends) =>
        _items.GetLinkEndsAsync(TestProject.Key, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(ends);

    // AC-52: all targets are looked up with one query, and the item and its links are stored with one call.
    [Fact]
    public async Task Create_with_links_stores_them_with_the_item_in_one_call()
    {
        Targets(new LinkEnd(TargetA, "requirement", 3), new LinkEnd(TargetB, "requirement", 1));

        var result = await CreateService().CreateAsync(TestProject.Key, Create("AC", ("verifies", [TargetA, TargetB])));

        var item = result.Value!;
        await _items.Received(1).GetLinkEndsAsync(
            TestProject.Key, Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.SequenceEqual(new[] { TargetA, TargetB })), Arg.Any<CancellationToken>());
        await _items.Received(1).AddAsync(
            item,
            Arg.Is<IReadOnlyList<NewLink>>(l => l.Count == 2 && l[0].Id != l[1].Id &&
                l[0] == new NewLink(l[0].Id, TestProject.Key, "verifies", item.Id, TargetA, 3, _clock.Now.UtcDateTime, TestUser.Reference) &&
                l[1] == new NewLink(l[1].Id, TestProject.Key, "verifies", item.Id, TargetB, 1, _clock.Now.UtcDateTime, TestUser.Reference)),
            Arg.Any<CancellationToken>());
        Assert.Equal(2, _items.ReceivedCalls().Count());
    }

    // AC-53
    [Fact]
    public async Task Create_without_a_required_link_is_reported_with_the_other_errors_and_writes_nothing()
    {
        foreach (var links in new IReadOnlyDictionary<string, IReadOnlyList<Guid>>?[] { null, new Dictionary<string, IReadOnlyList<Guid>> { ["tests"] = [] } })
        {
            var result = await CreateService().CreateAsync(TestProject.Key, new CreateItem("BT", null, new Dictionary<string, object?>(), links));

            Assert.Equal(["fields.title", "links.tests"], result.Error!.Details!.Select(e => e.Path));
        }

        Assert.Empty(_items.ReceivedCalls());
    }

    [Theory]
    [InlineData("relatesTo", "Unknown link type 'relatesTo'.")]
    [InlineData("tests", "A 'tests' link goes from behavioralTest, not acceptanceCriterion.")]
    public async Task Create_with_a_link_type_the_item_cannot_have_queries_no_targets(string linkType, string message)
    {
        var result = await CreateService().CreateAsync(TestProject.Key, Create("AC", (linkType, [TargetA])));

        Assert.Equal([new ValidationError($"links.{linkType}", message)], result.Error!.Details!);
        Assert.Empty(_items.ReceivedCalls());
    }

    // AC-70
    [Fact]
    public async Task Create_reports_each_wrong_target_and_writes_nothing()
    {
        Targets(new LinkEnd(TargetA, "testPlan", 1));

        var result = await CreateService().CreateAsync(TestProject.Key, Create("AC", ("verifies", [TargetA, TargetB, TargetA])));

        Assert.Equal(
            [
                new ValidationError("links.verifies[2]", $"Item {TargetA} is listed twice."),
                new ValidationError("links.verifies[0]", "A 'verifies' link goes to requirement, not testPlan."),
                new ValidationError("links.verifies[1]", $"Item {TargetB} does not exist in project 'WREQ'."),
            ],
            result.Error!.Details!);
        Assert.Single(_items.ReceivedCalls()); // only the lookup
    }
}
