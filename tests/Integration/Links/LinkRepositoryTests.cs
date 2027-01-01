using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Wreq.Core.Items;
using Wreq.Core.Links;
using Wreq.Core.Projects;
using Wreq.Core.Workflows;
using Wreq.Infrastructure;
using Wreq.Infrastructure.Items;
using Wreq.Infrastructure.Links;
using Wreq.Infrastructure.Projects;
using Wreq.Infrastructure.Users;
using Wreq.Infrastructure.Workflows;

namespace Wreq.Integration.Tests.Links;

/// <summary>What happens when something changes between the check of the service and the write.</summary>
public sealed class LinkRepositoryTests : IAsyncLifetime
{
    private static readonly DateTime _now = new(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Dictionary<string, FieldValue> _fields = new() { ["title"] = new TextValue("One") };

    private readonly Database _database = new();
    private WreqDbContext _db = null!;
    private LinkRepository _links = null!;
    private ItemRepository _items = null!;
    private int _userId;
    private int _projectId;
    private int _from;
    private int _to;
    private NewLink _link = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _database.AddUserAsync("ana@example.org", "Ana");
        _db = new WreqDbContext((DbContextOptions<WreqDbContext>)new DbContextOptionsBuilder<WreqDbContext>()
            .UseWreqDatabase(_database.ConnectionString).Options);
        _items = new ItemRepository(_db);
        _links = new LinkRepository(_db);
        _userId = (await new UserRepository(_db).FindByEmailAsync("ana@example.org", Ct))!.Id;
        var workflow = await new WorkflowRepository(_db).AddAsync(new NewWorkflow("test", 1, "", _now, _userId), Ct);
        _projectId = (await new ProjectRepository(_db).AddAsync(new NewProject("SHOP", "Web shop", workflow!.Value, _now, _userId), Ct))!.Value;
        _from = await ItemAsync();
        _to = await ItemAsync();
        _link = new NewLink(Guid.NewGuid(), "derivesFrom", _from, _to, 1, _now, _userId);
    }

    [Fact]
    public async Task A_review_that_overlooks_a_change_of_the_target_is_not_stored()
    {
        var id = (await _links.AddAsync(_link, Ct)).Id!.Value;
        Assert.True(await _items.ChangeStatusAsync(new(_to, 1, 1, "draft", "approved", _now, _userId), Ct));

        Assert.False(await _links.ReviewAsync(new(id, _to, 1, 1, _now, _userId), Ct));
        Assert.Null((await _links.FindAsync(_projectId, _link.PublicId, Ct))!.ReviewedAtUtc);

        Assert.True(await _links.ReviewAsync(new(id, _to, 2, 1, _now, _userId), Ct));
        Assert.Equal(_now, (await _links.FindAsync(_projectId, _link.PublicId, Ct))!.ReviewedAtUtc);
    }

    // AC-36
    [Fact]
    public async Task A_link_that_was_removed_meanwhile_stays_as_it_was()
    {
        var id = (await _links.AddAsync(_link, Ct)).Id!.Value;
        Assert.Equal(LinkRemoval.Removed, await _links.RemoveAsync(new(id, IsRequired: false, _now, _userId), Ct));

        Assert.Equal(LinkRemoval.NotFound, await _links.RemoveAsync(new(id, IsRequired: false, _now.AddDays(1), _userId), Ct));
        Assert.False(await _links.ReviewAsync(new(id, _to, 1, 1, _now, _userId), Ct));

        var stored = await _db.Links.AsNoTracking().SingleAsync(Ct);
        Assert.Equal((_now, (DateTime?)null), (stored.RemovedAtUtc, stored.ReviewedAtUtc));
    }

    // AC-54: a link of another type or of another item does not replace the last one
    [Fact]
    public async Task Only_a_link_of_the_same_type_and_item_replaces_a_required_one()
    {
        var id = (await _links.AddAsync(_link, Ct)).Id!.Value;
        await _links.AddAsync(_link with { PublicId = Guid.NewGuid(), Type = "mentions" }, Ct);
        await _links.AddAsync(_link with { PublicId = Guid.NewGuid(), FromItemId = _to, ToItemId = _from }, Ct);
        var other = (await _links.AddAsync(_link with { PublicId = Guid.NewGuid(), ToItemId = await ItemAsync() }, Ct)).Id!.Value;
        await _links.RemoveAsync(new(other, IsRequired: true, _now, _userId), Ct);

        Assert.Equal(LinkRemoval.IsLastRequired, await _links.RemoveAsync(new(id, IsRequired: true, _now, _userId), Ct));
        Assert.NotNull(await _links.FindAsync(_projectId, _link.PublicId, Ct));
    }

    // AC-54
    [Fact]
    public async Task Removing_waits_for_another_removal_before_it_looks_for_the_last_link()
    {
        var first = (await _links.AddAsync(_link, Ct)).Id!.Value;
        var second = (await _links.AddAsync(_link with { PublicId = Guid.NewGuid(), ToItemId = await ItemAsync() }, Ct)).Id!.Value;
        await using var connection = new SqliteConnection(_database.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var transaction = connection.BeginTransaction();
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"UPDATE Links SET RemovedAtUtc = 1, RemovedById = {_userId} WHERE Id = {first}";
        Assert.Equal(1, await command.ExecuteNonQueryAsync(Ct));

        var removal = Task.Run(() => _links.RemoveAsync(new(second, IsRequired: true, _now, _userId), Ct), Ct);
        await Task.Delay(300, Ct);
        Assert.False(removal.IsCompleted);
        await transaction.CommitAsync(Ct);

        Assert.Equal(LinkRemoval.IsLastRequired, await removal);
    }

    // AC-125
    [Fact]
    public async Task A_link_to_an_item_that_was_removed_meanwhile_is_not_stored()
    {
        Assert.True((await _items.RemoveAsync(new(_to, 1, [], _now, _userId), Ct)).IsRemoved);

        Assert.Equal(new LinkAddition(null, Exists: false), await _links.AddAsync(_link, Ct));
        Assert.Empty(await _links.FindEndsAsync(_projectId, [(await _db.Items.SingleAsync(i => i.Id == _to, Ct)).PublicId], Ct));
    }

    [Fact]
    public async Task A_link_between_items_that_were_deleted_meanwhile_is_not_stored()
    {
        await new ProjectRepository(_db).DeleteAsync("SHOP", Ct);

        Assert.Equal(new LinkAddition(null, Exists: false), await _links.AddAsync(_link, Ct));
    }

    public async ValueTask DisposeAsync()
    {
        await _db.DisposeAsync();
        _database.Dispose();
    }

    private async Task<int> ItemAsync() => (await _items.AddAsync(
        new NewItem(_projectId, Guid.NewGuid(), "requirement", "~", "draft", _fields, [], _now, _userId), Ct))!.Id;
}
