using Wreq.Core.Workflows;
using Wreq.Infrastructure.Repositories;

namespace Wreq.IntegrationTests.Repositories;

/// <summary>The EF Core data provider against a real SQLite database with the tables of the model.</summary>
public sealed class EfWorkflowRepositoryTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 27, 10, 0, 0, DateTimeKind.Utc);
    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private EfWorkflowRepository Repository() => new(_database.CreateContext());

    private static StoredWorkflow Workflow(int version, string name = "default") => new(name, version, $"yaml v{version}", $"hash{version}", Now);

    [Fact]
    public async Task Added_versions_can_be_read_back()
    {
        Assert.True(await Repository().TryAddAsync(Workflow(1)));
        Assert.True(await Repository().TryAddAsync(Workflow(2)));

        Assert.Equal(Workflow(1), await Repository().GetAsync("default", 1));
        Assert.Equal(2, (await Repository().GetLatestAsync("default"))!.Version);
        Assert.Null(await Repository().GetLatestAsync("other"));
        Assert.Null(await Repository().GetAsync("default", 3));
    }

    [Fact]
    public async Task Same_name_and_version_cannot_be_added_twice()
    {
        await Repository().TryAddAsync(Workflow(1));

        Assert.False(await Repository().TryAddAsync(Workflow(1) with { Yaml = "different" }));
        Assert.Equal("yaml v1", (await Repository().GetAsync("default", 1))!.Yaml);
    }

    [Fact]
    public async Task List_is_ordered_by_name_then_version()
    {
        await Repository().TryAddAsync(Workflow(2));
        await Repository().TryAddAsync(Workflow(1, "alpha"));
        await Repository().TryAddAsync(Workflow(1));

        var list = await Repository().ListAsync();

        Assert.Equal(["alpha 1", "default 1", "default 2"], list.Select(w => $"{w.Name} {w.Version}"));
    }

    [Fact]
    public async Task Timestamps_come_back_as_utc()
    {
        await Repository().TryAddAsync(Workflow(1));

        var stored = await Repository().GetAsync("default", 1);

        Assert.Equal(DateTimeKind.Utc, stored!.CreatedAtUtc.Kind);
        Assert.Equal(Now, stored.CreatedAtUtc);
    }
}
