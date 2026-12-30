using NSubstitute;
using Wreq.Core.Common;
using Wreq.Core.Items;
using Wreq.Core.Links;
using Wreq.Core.Projects;
using Wreq.Core.Tests.Items;
using Wreq.Core.Users;
using Wreq.Core.Workflows;

namespace Wreq.Core.Tests.Links;

/// <summary>LinkService with mocked data providers: what it asks them to do, and how often.</summary>
public class LinkServiceTests
{
    private static readonly Guid Requirement = Guid.Parse("00000000-0000-4000-8000-000000000001");
    private static readonly Guid Criterion = Guid.Parse("00000000-0000-4000-8000-000000000002");
    private static readonly Guid LinkId = Guid.Parse("00000000-0000-4000-8000-0000000000aa");
    private readonly ILinkRepository _links = Substitute.For<ILinkRepository>();
    private readonly IItemRepository _items = Substitute.For<IItemRepository>();
    private readonly IProjectRepository _projects = Substitute.For<IProjectRepository>();
    private readonly IWorkflowRepository _workflows = Substitute.For<IWorkflowRepository>();
    private readonly FixedClock _clock = new();

    public LinkServiceTests()
    {
        TestProject.Setup(_projects, _workflows);
        _items.GetAsync(TestProject.Key, Requirement, Arg.Any<CancellationToken>()).Returns(Item(Requirement, "requirement"));
        _items.GetAsync(TestProject.Key, Criterion, Arg.Any<CancellationToken>()).Returns(Item(Criterion, "acceptanceCriterion"));
        _links.TryAddAsync(Arg.Any<NewLink>(), Arg.Any<CancellationToken>()).Returns(true);
    }

    private LinkService CreateService() => new(_links, _items, _projects, _workflows, TestUser.Current, _clock);

    private static StoredItem Item(Guid id, string type) => new(
        id, TestProject.Key, type, ItemPath.Root, 1, 1, "draft", new Dictionary<string, FieldValue>(),
        FixedClock.Default.UtcDateTime, TestUser.Reference, FixedClock.Default.UtcDateTime, TestUser.Reference);

    private static StoredLink Stored(string type = "verifies", int targetVersion = 1, int reviewed = 1) => new(
        LinkId, TestProject.Key, type, new LinkEnd(Criterion, "acceptanceCriterion", 1), new LinkEnd(Requirement, "requirement", targetVersion),
        reviewed, FixedClock.Default.UtcDateTime, TestUser.Reference);

    [Fact]
    public async Task Create_looks_up_both_items_once_and_adds_the_link_once()
    {
        var result = await CreateService().CreateAsync(TestProject.Key, new CreateLink("verifies", Criterion, Requirement));

        var link = result.Value!;
        Assert.Equal(("verifies", Criterion, Requirement, false), (link.Type, link.From.Id, link.To.Id, link.Suspect));
        Assert.Equal(("acceptanceCriterion", "requirement"), (link.From.Type, link.To.Type));
        await _items.Received(1).GetAsync(TestProject.Key, Criterion, Arg.Any<CancellationToken>());
        await _items.Received(1).GetAsync(TestProject.Key, Requirement, Arg.Any<CancellationToken>());
        await _links.Received(1).TryAddAsync(
            new NewLink(link.Id, TestProject.Key, "verifies", Criterion, Requirement, 1, _clock.Now.UtcDateTime, TestUser.Reference),
            Arg.Any<CancellationToken>());
        Assert.Single(_links.ReceivedCalls());
    }

    [Fact]
    public async Task Existing_link_is_a_conflict()
    {
        _links.TryAddAsync(Arg.Any<NewLink>(), Arg.Any<CancellationToken>()).Returns(false);

        var result = await CreateService().CreateAsync(TestProject.Key, new CreateLink("verifies", Criterion, Requirement));

        Assert.Equal(ErrorKind.Conflict, result.Error!.Kind);
    }

    [Fact]
    public async Task Link_in_the_wrong_direction_is_rejected_at_both_ends_and_not_stored()
    {
        var result = await CreateService().CreateAsync(TestProject.Key, new CreateLink("verifies", Requirement, Criterion));

        Assert.Equal(["from", "to"], result.Error!.Details!.Select(e => e.Path));
        Assert.Empty(_links.ReceivedCalls());
    }

    [Fact]
    public async Task Unknown_link_type_missing_end_and_unknown_item_are_reported()
    {
        var result = await CreateService().CreateAsync(TestProject.Key, new CreateLink("relatesTo", null, Guid.NewGuid()));

        Assert.Equal(["type", "from", "to"], result.Error!.Details!.Select(e => e.Path));
        Assert.Empty(_links.ReceivedCalls());
    }

    // AC-68
    [Fact]
    public async Task Item_cannot_link_to_itself()
    {
        var result = await CreateService().CreateAsync(TestProject.Key, new CreateLink("verifies", Criterion, Criterion));

        Assert.Equal("to", Assert.Single(result.Error!.Details!).Path);
        Assert.Empty(_items.ReceivedCalls());
        Assert.Empty(_links.ReceivedCalls());
    }

    [Fact]
    public async Task Create_in_unknown_project_queries_nothing_else()
    {
        _projects.GetAsync("NOPE", Arg.Any<CancellationToken>()).Returns((StoredProject?)null);

        var result = await CreateService().CreateAsync("NOPE", new CreateLink("verifies", Criterion, Requirement));

        Assert.Equal(ErrorKind.NotFound, result.Error!.Kind);
        Assert.Empty(_workflows.ReceivedCalls());
        Assert.Empty(_items.ReceivedCalls());
        Assert.Empty(_links.ReceivedCalls());
    }

    [Fact]
    public async Task List_passes_the_filters_once()
    {
        _links.ListAsync(TestProject.Key, Requirement, "verifies", Arg.Any<CancellationToken>()).Returns([Stored()]);

        var result = await CreateService().ListAsync(TestProject.Key, Requirement, "verifies", null);

        Assert.Equal(LinkId, Assert.Single(result.Value!).Id);
        await _links.Received(1).ListAsync(TestProject.Key, Requirement, "verifies", Arg.Any<CancellationToken>());
        Assert.Single(_links.ReceivedCalls());
    }

    [Fact]
    public async Task List_with_unknown_link_type_does_not_query_links()
    {
        var result = await CreateService().ListAsync(TestProject.Key, null, "relatesTo", null);

        Assert.Equal("type", Assert.Single(result.Error!.Details!).Path);
        Assert.Empty(_links.ReceivedCalls());
    }

    [Theory]
    [InlineData("verifies", 2, 1, true)]
    [InlineData("verifies", 1, 1, false)]
    [InlineData("plannedIn", 2, 1, false)]
    public async Task Link_is_suspect_when_its_type_says_so_and_the_target_is_newer(string type, int targetVersion, int reviewed, bool suspect)
    {
        _links.GetAsync(TestProject.Key, LinkId, Arg.Any<CancellationToken>()).Returns(Stored(type, targetVersion, reviewed));

        var result = await CreateService().GetAsync(TestProject.Key, LinkId);

        Assert.Equal(suspect, result.Value!.Suspect);
    }

    [Fact]
    public async Task Get_missing_link_is_not_found()
    {
        var result = await CreateService().GetAsync(TestProject.Key, LinkId);

        Assert.Equal(ErrorKind.NotFound, result.Error!.Kind);
    }

    [Theory]
    [InlineData("verifies", false)]
    [InlineData("tests", true)]
    public async Task Remove_marks_the_link_removed_once_and_keeps_one_of_a_required_type(string type, bool keepOne)
    {
        _links.GetAsync(TestProject.Key, LinkId, Arg.Any<CancellationToken>()).Returns(Stored(type));
        Removal(LinkRemoval.Removed);

        var result = await CreateService().RemoveAsync(TestProject.Key, LinkId);

        Assert.True(result.IsSuccess);
        await _links.Received(1).RemoveAsync(
            TestProject.Key, LinkId, keepOne, _clock.Now.UtcDateTime, TestUser.Reference, Arg.Any<CancellationToken>());
        Assert.Equal(2, _links.ReceivedCalls().Count());
    }

    // AC-54
    [Fact]
    public async Task Removing_the_last_required_link_is_a_conflict()
    {
        _links.GetAsync(TestProject.Key, LinkId, Arg.Any<CancellationToken>()).Returns(Stored("tests"));
        Removal(LinkRemoval.LastOne);

        var result = await CreateService().RemoveAsync(TestProject.Key, LinkId);

        Assert.Equal((ErrorKind.Conflict, "link.required"), (result.Error!.Kind, result.Error.Code));
    }

    [Fact]
    public async Task Remove_missing_link_is_not_found_and_writes_nothing()
    {
        var result = await CreateService().RemoveAsync(TestProject.Key, LinkId);

        Assert.Equal(ErrorKind.NotFound, result.Error!.Kind);
        Assert.Single(_links.ReceivedCalls()); // only the read
    }

    [Fact]
    public async Task Link_removed_by_another_request_meanwhile_is_not_found()
    {
        _links.GetAsync(TestProject.Key, LinkId, Arg.Any<CancellationToken>()).Returns(Stored());
        Removal(LinkRemoval.NotFound);

        var result = await CreateService().RemoveAsync(TestProject.Key, LinkId);

        Assert.Equal(ErrorKind.NotFound, result.Error!.Kind);
    }

    private void Removal(LinkRemoval outcome) => _links.RemoveAsync(
        TestProject.Key, LinkId, Arg.Any<bool>(), Arg.Any<DateTime>(), Arg.Any<UserReference>(), Arg.Any<CancellationToken>()).Returns(outcome);

    // AC-58
    [Theory]
    [InlineData(null, 2)]
    [InlineData(true, 1)]
    [InlineData(false, 1)]
    public async Task List_can_return_only_suspect_or_only_other_links(bool? suspect, int count)
    {
        _links.ListAsync(TestProject.Key, null, null, Arg.Any<CancellationToken>()).Returns([Stored(targetVersion: 2), Stored(targetVersion: 1)]);

        var result = await CreateService().ListAsync(TestProject.Key, null, null, suspect);

        Assert.Equal(count, result.Value!.Count);
        Assert.All(result.Value, l => Assert.True(suspect is null || l.Suspect == suspect));
        Assert.Single(_links.ReceivedCalls());
    }

    private void Suspect(string targetStatus = "approved", int targetVersion = 2)
    {
        _links.GetAsync(TestProject.Key, LinkId, Arg.Any<CancellationToken>()).Returns(Stored(targetVersion: 2));
        _items.GetAsync(TestProject.Key, Requirement, Arg.Any<CancellationToken>())
            .Returns(Item(Requirement, "requirement") with { Version = targetVersion, Status = targetStatus });
        _links.SetReviewedAsync(
            TestProject.Key, LinkId, Arg.Any<int>(), Arg.Any<string>(), Arg.Any<DateTime>(), Arg.Any<UserReference>(), Arg.Any<CancellationToken>()).Returns(true);
    }

    // AC-3
    [Fact]
    public async Task Review_records_the_version_time_and_user_once_and_clears_suspect()
    {
        Suspect();

        var result = await CreateService().ReviewAsync(TestProject.Key, LinkId, 2);

        var link = result.Value!;
        Assert.Equal((false, 2, 2), (link.Suspect, link.ReviewedVersion, link.To.Version));
        Assert.Equal((_clock.Now.UtcDateTime, TestUser.Reference), (link.ReviewedAtUtc!.Value, link.ReviewedBy));
        await _links.Received(1).SetReviewedAsync(
            TestProject.Key, LinkId, 2, "draft", _clock.Now.UtcDateTime, TestUser.Reference, Arg.Any<CancellationToken>());
        Assert.Equal(2, _links.ReceivedCalls().Count());
        Assert.Single(_items.ReceivedCalls());
    }

    // AC-56, AC-57
    [Theory]
    [InlineData(1, "approved", "link.staleReview")]
    [InlineData(3, "approved", "link.staleReview")]
    [InlineData(2, "draft", "link.targetNotReady")]
    public async Task Review_of_another_version_or_of_a_draft_is_a_conflict_and_writes_nothing(int version, string status, string code)
    {
        Suspect(status);

        var result = await CreateService().ReviewAsync(TestProject.Key, LinkId, version);

        Assert.Equal((ErrorKind.Conflict, code), (result.Error!.Kind, result.Error.Code));
        Assert.Single(_links.ReceivedCalls()); // only the read
    }

    [Fact]
    public async Task Review_that_loses_a_race_is_a_conflict()
    {
        Suspect();
        _links.SetReviewedAsync(
            TestProject.Key, LinkId, 2, "draft", Arg.Any<DateTime>(), Arg.Any<UserReference>(), Arg.Any<CancellationToken>()).Returns(false);

        var result = await CreateService().ReviewAsync(TestProject.Key, LinkId, 2);

        Assert.Equal("link.concurrentUpdate", result.Error!.Code);
    }

    [Fact]
    public async Task Review_without_a_version_queries_nothing()
    {
        var result = await CreateService().ReviewAsync(TestProject.Key, LinkId, null);

        Assert.Equal([new ValidationError("version", "Required.")], result.Error!.Details!);
        Assert.Empty(_links.ReceivedCalls());
    }

    [Fact]
    public async Task Review_of_a_missing_link_is_not_found()
    {
        var result = await CreateService().ReviewAsync(TestProject.Key, LinkId, 2);

        Assert.Equal(ErrorKind.NotFound, result.Error!.Kind);
        Assert.Empty(_items.ReceivedCalls());
    }
}
