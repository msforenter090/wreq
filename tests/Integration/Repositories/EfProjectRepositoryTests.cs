using Wreq.Core.Projects;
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

    [Fact]
    public async Task Pinning_a_missing_workflow_version_is_a_bug_and_throws()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Repository().TryAddAsync(new StoredProject("WREQ", "wreq", "default", 9, Now)));
    }
}
