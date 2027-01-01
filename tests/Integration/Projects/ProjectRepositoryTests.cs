using Microsoft.EntityFrameworkCore;
using Wreq.Core.Projects;
using Wreq.Core.Workflows;
using Wreq.Infrastructure;
using Wreq.Infrastructure.Projects;
using Wreq.Infrastructure.Users;
using Wreq.Infrastructure.Workflows;

namespace Wreq.Integration.Tests.Projects;

/// <summary>What happens when something changes between the check of the service and the write.</summary>
public sealed class ProjectRepositoryTests : IAsyncDisposable
{
    private readonly Database _database = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // AC-132
    [Fact]
    public async Task A_workflow_that_was_changed_meanwhile_is_not_changed_again()
    {
        await _database.AddUserAsync("ana@example.org", "Ana");
        await using var db = new WreqDbContext((DbContextOptions<WreqDbContext>)new DbContextOptionsBuilder<WreqDbContext>()
            .UseWreqDatabase(_database.ConnectionString).Options);
        var projects = new ProjectRepository(db);
        var now = new DateTime(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var userId = (await new UserRepository(db).FindByEmailAsync("ana@example.org", Ct))!.Id;
        var ids = new List<int>();
        for (var version = 1; version <= 3; version++)
        {
            ids.Add((await new WorkflowRepository(db).AddAsync(new NewWorkflow("test", version, "", now, userId), Ct))!.Value);
        }

        var shop = (await projects.AddAsync(new NewProject("SHOP", "Web shop", ids[0], now, userId), Ct))!.Value;
        await projects.AddAsync(new NewProject("OTHER", "Another", ids[0], now, userId), Ct);

        Assert.True(await projects.ChangeWorkflowAsync(shop, ids[0], ids[1], Ct));
        Assert.False(await projects.ChangeWorkflowAsync(shop, ids[0], ids[2], Ct));

        Assert.Equal(
            ["OTHER 1", "SHOP 2"], (await projects.ListAsync(Ct)).Select(project => $"{project.Key} {project.Workflow.Version}"));
    }

    public ValueTask DisposeAsync()
    {
        _database.Dispose();
        return ValueTask.CompletedTask;
    }
}
