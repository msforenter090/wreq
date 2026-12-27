using NSubstitute;
using Wreq.Core.Common;
using Wreq.Core.Items;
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
    }

    private ItemService CreateService() => new(_items, _projects, _workflows, _clock);

    private static Dictionary<string, object?> RequirementFields() => new()
    {
        ["title"] = "Pin a project",
        ["kind"] = "functional",
        ["text"] = "A project is pinned.",
    };

    private static StoredItem Existing() => new(
        ItemId, TestProject.Key, "requirement", ItemPath.Parse("~/requirements").Value!, 1, "draft",
        new Dictionary<string, FieldValue> { ["title"] = FieldValue.Text("Old") },
        FixedClock.Default.UtcDateTime.AddDays(-1), SystemUser.Name, FixedClock.Default.UtcDateTime.AddDays(-1), SystemUser.Name);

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
        Assert.Equal((_clock.Now.UtcDateTime, SystemUser.Name), (item.CreatedAtUtc, item.CreatedBy));
        Assert.Equal((_clock.Now.UtcDateTime, SystemUser.Name), (item.UpdatedAtUtc, item.UpdatedBy));
        Assert.NotEqual(Guid.Empty, item.Id);
        await _items.Received(1).AddAsync(item, Arg.Any<CancellationToken>());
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
    public async Task Update_overwrites_fields_once_and_keeps_path_version_status_and_creation()
    {
        _items.GetAsync(TestProject.Key, ItemId, Arg.Any<CancellationToken>()).Returns(Existing());

        var result = await CreateService().UpdateAsync(TestProject.Key, ItemId, new UpdateItem(null, RequirementFields()));

        var item = result.Value!;
        Assert.Equal(("/requirements", 1, "draft"), (item.Path.Value, item.Version, item.Status));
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

        var result = await CreateService().UpdateAsync(TestProject.Key, ItemId, new UpdateItem("~/moved", RequirementFields()));

        Assert.Equal("/moved", result.Value!.Path.Value);
    }

    [Fact]
    public async Task Update_of_missing_item_is_not_found_and_writes_nothing()
    {
        var result = await CreateService().UpdateAsync(TestProject.Key, ItemId, new UpdateItem(null, RequirementFields()));

        Assert.Equal(ErrorKind.NotFound, result.Error!.Kind);
        await _items.DidNotReceive().UpdateAsync(Arg.Any<StoredItem>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Update_with_invalid_fields_writes_nothing()
    {
        _items.GetAsync(TestProject.Key, ItemId, Arg.Any<CancellationToken>()).Returns(Existing());

        var result = await CreateService().UpdateAsync(TestProject.Key, ItemId, new UpdateItem(null, new Dictionary<string, object?>()));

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
                q.Types.SequenceEqual(new[] { "requirement", "acceptanceCriterion", "testPlan" }) &&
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
}
