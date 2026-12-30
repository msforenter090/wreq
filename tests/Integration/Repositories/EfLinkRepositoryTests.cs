using Wreq.Core.Common;
using Wreq.Core.Items;
using Wreq.Core.Links;
using Wreq.Core.Projects;
using Wreq.Core.Users;
using Wreq.Core.Workflows;
using Wreq.Infrastructure.Repositories;

namespace Wreq.IntegrationTests.Repositories;

public sealed class EfLinkRepositoryTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 27, 10, 0, 0, DateTimeKind.Utc);
    private readonly TestDatabase _database = new();
    private readonly Guid _requirement = Guid.NewGuid();
    private readonly Guid _criterion = Guid.NewGuid();
    private readonly Guid _other = Guid.NewGuid();

    public EfLinkRepositoryTests()
    {
        new EfWorkflowRepository(_database.CreateContext()).TryAddAsync(new StoredWorkflow("default", 1, "v1", "h1", Now)).GetAwaiter().GetResult();
        new EfProjectRepository(_database.CreateContext()).TryAddAsync(new StoredProject("WREQ", "wreq", "default", 1, Now)).GetAwaiter().GetResult();
        var items = new EfItemRepository(_database.CreateContext());
        foreach (var (id, type) in new[] { (_requirement, "requirement"), (_criterion, "acceptanceCriterion"), (_other, "acceptanceCriterion") })
        {
            items.AddAsync(new StoredItem(
                id, "WREQ", type, ItemPath.Root, 1, 1, "draft", new Dictionary<string, FieldValue> { ["title"] = FieldValue.Text("t") },
                Now, SeedUser.Reference, Now, SeedUser.Reference), []).GetAwaiter().GetResult();
        }
    }

    public void Dispose() => _database.Dispose();

    private EfLinkRepository Repository() => new(_database.CreateContext());

    private NewLink Link(Guid? from = null, string type = "verifies", int minute = 0) =>
        new(Guid.NewGuid(), "WREQ", type, from ?? _criterion, _requirement, 1, Now.AddMinutes(minute), SeedUser.Reference);

    [Fact]
    public async Task Added_link_reads_back_with_both_ends()
    {
        var link = Link();

        Assert.True(await Repository().TryAddAsync(link));

        var stored = await Repository().GetAsync("WREQ", link.Id);
        Assert.Equal(
            new StoredLink(link.Id, "WREQ", "verifies", new LinkEnd(_criterion, "acceptanceCriterion", 1),
                new LinkEnd(_requirement, "requirement", 1), 1, link.CreatedAtUtc, SeedUser.Reference),
            stored);
        Assert.Null(await Repository().GetAsync("OTHER", link.Id));
    }

    [Fact]
    public async Task Same_active_link_cannot_be_added_twice_but_can_after_removal()
    {
        await Repository().TryAddAsync(Link());

        Assert.False(await Repository().TryAddAsync(Link()));
        Assert.True(await Repository().TryAddAsync(Link(type: "tests")));

        var first = (await Repository().ListAsync("WREQ", null, "verifies")).Single();
        Assert.Equal(LinkRemoval.Removed, await Repository().RemoveAsync("WREQ", first.Id, false, Now.AddHours(1), SeedUser.Reference));
        Assert.True(await Repository().TryAddAsync(Link()));
    }

    [Fact]
    public async Task Removed_link_is_kept_but_no_longer_returned()
    {
        var link = Link();
        await Repository().TryAddAsync(link);

        Assert.Equal(LinkRemoval.Removed, await Repository().RemoveAsync("WREQ", link.Id, false, Now.AddHours(1), SeedUser.Reference));

        Assert.Null(await Repository().GetAsync("WREQ", link.Id));
        Assert.Empty(await Repository().ListAsync("WREQ", null, null));
        Assert.Equal(LinkRemoval.NotFound, await Repository().RemoveAsync("WREQ", link.Id, false, Now.AddHours(2), SeedUser.Reference));
        Assert.Equal(1L, _database.Scalar("SELECT COUNT(*) FROM Links WHERE RemovedAtUtc IS NOT NULL AND RemovedById IS NOT NULL"));
    }

    // AC-69
    [Fact]
    public async Task List_filters_by_either_end_and_by_type_oldest_first()
    {
        var first = Link(minute: 0);
        var second = Link(from: _other, minute: 1);
        await Repository().TryAddAsync(second);
        await Repository().TryAddAsync(first);

        Assert.Equal([first.Id, second.Id], (await Repository().ListAsync("WREQ", _requirement, null)).Select(l => l.Id));
        Assert.Equal([second.Id], (await Repository().ListAsync("WREQ", _other, null)).Select(l => l.Id));
        Assert.Equal([first.Id, second.Id], (await Repository().ListAsync("WREQ", null, "verifies")).Select(l => l.Id));
        Assert.Empty(await Repository().ListAsync("WREQ", null, "tests"));
    }

    [Fact]
    public async Task Last_link_of_its_type_from_an_item_is_kept_when_asked()
    {
        var link = Link();
        var otherType = Link(type: "tests");
        var otherItem = Link(from: _other);
        foreach (var l in new[] { link, otherType, otherItem })
        {
            await Repository().TryAddAsync(l);
        }

        Assert.Equal(LinkRemoval.LastOne, await Repository().RemoveAsync("WREQ", link.Id, true, Now, SeedUser.Reference));

        Assert.NotNull(await Repository().GetAsync("WREQ", link.Id));
    }

    private void Target(int version, string status) => _database.Execute($"""
        INSERT OR REPLACE INTO ItemVersions (ItemId, Version, Status, LeftInitialStatus, CreatedAtUtc, CreatedById) VALUES (1, {version}, '{status}', 1, 0, 1);
        UPDATE Items SET CurrentVersion = {version} WHERE Id = 1;
        """);

    [Fact]
    public async Task Review_is_stored_and_reads_back_with_the_link()
    {
        var link = Link();
        await Repository().TryAddAsync(link);
        Target(2, "approved");
        Assert.Null((await Repository().GetAsync("WREQ", link.Id))!.ReviewedAtUtc);

        Assert.True(await Repository().SetReviewedAsync("WREQ", link.Id, 2, "draft", Now.AddHours(1), SeedUser.Reference));

        var stored = await Repository().GetAsync("WREQ", link.Id);
        Assert.Equal((2, Now.AddHours(1), SeedUser.Reference), (stored!.ReviewedToVersion, stored.ReviewedAtUtc!.Value, stored.ReviewedBy));
    }

    [Theory]
    [InlineData(3, "approved", false)] // the target got a newer version
    [InlineData(2, "draft", false)] // the target went back to its initial status
    [InlineData(2, "approved", true)] // the link was removed
    public async Task Review_writes_nothing_when_the_target_or_link_changed_meanwhile(int version, string status, bool removed)
    {
        var link = Link();
        await Repository().TryAddAsync(link);
        Target(version, status);
        if (removed)
        {
            await Repository().RemoveAsync("WREQ", link.Id, false, Now, SeedUser.Reference);
        }

        Assert.False(await Repository().SetReviewedAsync("WREQ", link.Id, 2, "draft", Now, SeedUser.Reference));

        Assert.Equal(1L, _database.Scalar("SELECT COUNT(*) FROM Links WHERE ReviewedToVersion = 1 AND ReviewedAtUtc IS NULL"));
    }
}
