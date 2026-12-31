using Microsoft.EntityFrameworkCore;
using Wreq.Core.Items;
using Wreq.Core.Projects;
using Wreq.Core.Seeding;
using Wreq.Core.Workflows;
using Wreq.Infrastructure;
using Wreq.Infrastructure.Items;
using Wreq.Infrastructure.Projects;
using Wreq.Infrastructure.Seeding;
using Wreq.Infrastructure.Users;
using Wreq.Infrastructure.Workflows;

namespace Wreq.Integration.Tests.Seeding;

/// <summary>What happens when something changes between the check of the service and the write.</summary>
public sealed class SeedRepositoryTests : IAsyncLifetime
{
    private static readonly DateTime _now = new(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Dictionary<string, FieldValue> _fields = new() { ["title"] = new TextValue("One") };

    private readonly Database _database = new();
    private WreqDbContext _db = null!;
    private SeedRepository _seeds = null!;
    private ProjectRepository _projects = null!;
    private SeededProject _seed = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _database.AddUserAsync("ana@example.org", "Ana");
        _db = new WreqDbContext((DbContextOptions<WreqDbContext>)new DbContextOptionsBuilder<WreqDbContext>()
            .UseWreqDatabase(_database.ConnectionString).Options);
        _seeds = new SeedRepository(_db);
        _projects = new ProjectRepository(_db);
        var userId = (await new UserRepository(_db).FindByEmailAsync("ana@example.org", Ct))!.Id;
        var workflow = await new WorkflowRepository(_db).AddAsync(new NewWorkflow("test", 1, "", _now, userId), Ct);
        _seed = new SeededProject(
            new NewProject("SHOP", "Web shop", workflow!.Value, _now, userId),
            ExistingId: null,
            [Item(1), Item(2)],
            [new SeededLink(Guid.NewGuid(), "derivesFrom", 0, 1)]);
    }

    [Fact]
    public async Task A_project_that_was_created_meanwhile_is_left_alone()
    {
        await _projects.AddAsync(_seed.Project, Ct);

        Assert.False(await _seeds.AddAsync(_seed, Ct));
        Assert.Equal(0, await _db.Items.CountAsync(Ct));
    }

    [Fact]
    public async Task A_project_that_got_an_item_meanwhile_is_left_alone()
    {
        var id = (await _projects.AddAsync(_seed.Project, Ct))!.Value;
        await new ItemRepository(_db).AddAsync(
            new NewItem(id, Guid.NewGuid(), "requirement", "~", "draft", _fields, [], _now, _seed.Project.CreatedById), Ct);

        Assert.False(await _seeds.AddAsync(_seed with { ExistingId = id }, Ct));
        Assert.Equal(1, await _db.Items.CountAsync(Ct));
    }

    [Fact]
    public async Task A_project_that_was_deleted_meanwhile_is_not_made_again()
    {
        var id = (await _projects.AddAsync(_seed.Project, Ct))!.Value;
        await _projects.DeleteAsync("SHOP", Ct);

        Assert.False(await _seeds.AddAsync(_seed with { ExistingId = id }, Ct));
        Assert.Equal(0, await _db.Projects.CountAsync(Ct));
    }

    // AC-39: also when the mistake is found by the database, at the very end
    [Fact]
    public async Task When_something_fails_nothing_of_it_is_stored()
    {
        var twice = _seed with { Links = [.. _seed.Links, _seed.Links[0] with { PublicId = Guid.NewGuid() }] };

        await Assert.ThrowsAsync<DbUpdateException>(() => _seeds.AddAsync(twice, Ct));

        Assert.Equal((0, 0), (await _db.Projects.CountAsync(Ct), await _db.Items.CountAsync(Ct)));
        Assert.True(await _seeds.AddAsync(_seed, Ct));
        Assert.Equal((2, 1), (await _db.Items.CountAsync(Ct), await _db.Links.CountAsync(Ct)));
    }

    public async ValueTask DisposeAsync()
    {
        await _db.DisposeAsync();
        _database.Dispose();
    }

    private static SeededItem Item(int number) => new(Guid.NewGuid(), "requirement", number, "~", "draft", "draft", _fields);
}
