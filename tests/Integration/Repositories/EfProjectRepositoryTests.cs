using Wreq.Core.Common;
using Wreq.Core.Items;
using Wreq.Core.Links;
using Wreq.Core.Projects;
using Wreq.Core.Users;
using Wreq.Core.Workflows;
using Wreq.Infrastructure.Repositories;

namespace Wreq.IntegrationTests.Repositories;

public sealed class EfProjectRepositoryTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 27, 10, 0, 0, DateTimeKind.Utc);
    private readonly TestDatabase _database = new();

    public EfProjectRepositoryTests()
    {
        var workflows = new EfWorkflowRepository(_database.CreateContext());
        workflows.TryAddAsync(new StoredWorkflow("default", 1, "v1", "h1", Now)).GetAwaiter().GetResult();
        workflows.TryAddAsync(new StoredWorkflow("default", 2, "v2", "h2", Now)).GetAwaiter().GetResult();
    }

    public void Dispose() => _database.Dispose();

    private EfProjectRepository Repository() => new(_database.CreateContext());

    [Fact]
    public async Task Added_project_keeps_its_pinned_workflow_version()
    {
        var project = new StoredProject("WREQ", "wreq", "default", 1, Now);

        Assert.True(await Repository().TryAddAsync(project));

        Assert.Equal(project, await Repository().GetAsync("WREQ"));
        Assert.True(await Repository().ExistsAsync("WREQ"));
        Assert.False(await Repository().ExistsAsync("OTHER"));
    }

    [Fact]
    public async Task Same_key_cannot_be_added_twice()
    {
        await Repository().TryAddAsync(new StoredProject("WREQ", "wreq", "default", 1, Now));

        Assert.False(await Repository().TryAddAsync(new StoredProject("WREQ", "again", "default", 2, Now)));
        Assert.Equal("wreq", (await Repository().GetAsync("WREQ"))!.Name);
    }

    [Fact]
    public async Task List_is_ordered_by_key()
    {
        await Repository().TryAddAsync(new StoredProject("BBB", "b", "default", 2, Now));
        await Repository().TryAddAsync(new StoredProject("AAA", "a", "default", 1, Now));

        Assert.Equal(["AAA", "BBB"], (await Repository().ListAsync()).Select(p => p.Key));
    }

    // AC-78, AC-79
    [Fact]
    public async Task Deleted_project_leaves_no_row_behind_and_other_projects_untouched()
    {
        await AddProjectWithItemsAsync("GONE");
        await AddProjectWithItemsAsync("KEPT");
        long[] both = [2, 4, 6, 6, 4, 2];
        Assert.Equal(both, RowCounts());

        Assert.True(await Repository().DeleteAsync("GONE"));

        Assert.Equal([1, 2, 3, 3, 2, 2], RowCounts()); // the two workflow versions stay
        Assert.Equal(["KEPT"], (await Repository().ListAsync()).Select(p => p.Key));
        Assert.Equal(2, (await new EfItemRepository(_database.CreateContext()).ListAsync(new ItemQuery("KEPT", ["requirement"], null, []))).Count);
        Assert.False(await Repository().DeleteAsync("GONE"));
        Assert.True(await Repository().TryAddAsync(new StoredProject("GONE", "again", "default", 2, Now))); // the key is free again
    }

    // Two items, one of them with two versions, and two links between them, of which one is removed.
    private async Task AddProjectWithItemsAsync(string key)
    {
        await Repository().TryAddAsync(new StoredProject(key, key, "default", 1, Now));
        var items = new EfItemRepository(_database.CreateContext());
        var (from, to) = (Item(key), Item(key));
        await items.AddAsync(from, []);
        await items.AddAsync(to, []);
        Assert.True(await items.AddVersionAsync(to with { Version = 2, Revision = 2 }));
        var links = new EfLinkRepository(_database.CreateContext());
        foreach (var type in new[] { "verifies", "tests" })
        {
            await links.TryAddAsync(new NewLink(Guid.NewGuid(), key, type, from.Id, to.Id, 1, Now, SeedUser.Reference));
        }

        var removed = (await links.ListAsync(key, null, "tests")).Single();
        Assert.Equal(LinkRemoval.Removed, await links.RemoveAsync(key, removed.Id, false, Now, SeedUser.Reference));
    }

    private static StoredItem Item(string project) => new(
        Guid.NewGuid(), project, "requirement", ItemPath.Root, 1, 1, "draft", new Dictionary<string, FieldValue> { ["title"] = FieldValue.Text("t") },
        Now, SeedUser.Reference, Now, SeedUser.Reference);

    private IEnumerable<long> RowCounts() =>
        new[] { "Projects", "Items", "ItemVersions", "ItemFieldValues", "Links", "Workflows" }.Select(t => (long)_database.Scalar($"SELECT COUNT(*) FROM {t}")!);

    [Fact]
    public async Task Pinning_a_missing_workflow_version_is_a_bug_and_throws()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Repository().TryAddAsync(new StoredProject("WREQ", "wreq", "default", 9, Now)));
    }
}
