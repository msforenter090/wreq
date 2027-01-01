using Microsoft.EntityFrameworkCore;
using Wreq.Core.Items;
using Wreq.Core.Links;
using Wreq.Core.Projects;
using Wreq.Core.Workflows;
using Wreq.Infrastructure;
using Wreq.Infrastructure.Items;
using Wreq.Infrastructure.Projects;
using Wreq.Infrastructure.Users;
using Wreq.Infrastructure.Workflows;

namespace Wreq.Integration.Tests.Items;

/// <summary>What happens when something changes between the check of the service and the write.</summary>
public sealed class ItemRepositoryTests : IAsyncLifetime
{
    private static readonly DateTime _now = new(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Dictionary<string, FieldValue> _fields = new() { ["title"] = new TextValue("One") };

    private readonly Database _database = new();
    private WreqDbContext _db = null!;
    private ItemRepository _items = null!;
    private int _userId;
    private int _projectId;
    private NewItem _item = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _database.AddUserAsync("ana@example.org", "Ana");
        _db = new WreqDbContext((DbContextOptions<WreqDbContext>)new DbContextOptionsBuilder<WreqDbContext>()
            .UseWreqDatabase(_database.ConnectionString).Options);
        _items = new ItemRepository(_db);
        _userId = (await new UserRepository(_db).FindByEmailAsync("ana@example.org", Ct))!.Id;
        var workflow = await new WorkflowRepository(_db).AddAsync(new NewWorkflow("test", 1, "", _now, _userId), Ct);
        _projectId = (await new ProjectRepository(_db).AddAsync(new NewProject("SHOP", "Web shop", workflow!.Value, _now, _userId), Ct))!.Value;
        _item = new NewItem(_projectId, Guid.NewGuid(), "requirement", "~", "draft", _fields, [], _now, _userId);
    }

    // AC-51
    [Fact]
    public async Task A_status_based_on_an_older_revision_is_not_stored()
    {
        var id = (await _items.AddAsync(_item, Ct))!.Id;
        Assert.True(await _items.UpdateAsync(new(id, 1, "~", 1, _fields, _now, _userId), Ct));

        Assert.False(await _items.ChangeStatusAsync(new(id, 1, 1, "draft", "approved", _now, _userId), Ct));

        var stored = (await _items.FindAsync(_projectId, _item.PublicId, Ct))!;
        Assert.Equal((2, "draft"), (stored.Revision, stored.Version.Status));
        Assert.Empty(await _items.ListStatusChangesAsync(id, Ct));
    }

    // AC-4
    [Fact]
    public async Task An_update_that_overlooks_an_approval_does_not_change_the_approved_text()
    {
        var id = (await _items.AddAsync(_item, Ct))!.Id;
        Assert.True(await _items.ChangeStatusAsync(new(id, 1, 1, "draft", "approved", _now, _userId), Ct));

        var overwrite = new Dictionary<string, FieldValue> { ["title"] = new TextValue("Overwritten") };
        Assert.False(await _items.UpdateAsync(new(id, 1, "~/new", 1, overwrite, _now, _userId), Ct));

        var stored = (await _items.FindAsync(_projectId, _item.PublicId, Ct))!;
        Assert.Equal((2, "~", new TextValue("One")), (stored.Revision, stored.Path, stored.Fields["title"]));
    }

    // AC-46
    [Fact]
    public async Task A_version_that_overlooks_a_change_is_not_started()
    {
        var id = (await _items.AddAsync(_item, Ct))!.Id;
        Assert.True(await _items.ChangeStatusAsync(new(id, 1, 1, "approved", "obsolete", _now, _userId), Ct));

        Assert.False(await _items.StartVersionAsync(new(id, 1, 2, _fields, _now, _userId), Ct));

        Assert.Single(await _items.ListVersionsAsync(id, Ct));
        Assert.Equal((2, 1), (await _items.FindAsync(_projectId, _item.PublicId, Ct))! is var item ? (item.Revision, item.Version.Version) : default);
    }

    [Fact]
    public async Task An_item_of_a_project_that_was_deleted_meanwhile_is_not_stored()
    {
        await new ProjectRepository(_db).DeleteAsync("SHOP", Ct);

        Assert.Null(await _items.AddAsync(_item, Ct));
    }

    // AC-123
    [Fact]
    public async Task A_removal_that_overlooks_a_change_is_not_stored()
    {
        var id = (await _items.AddAsync(_item, Ct))!.Id;
        Assert.True(await _items.ChangeStatusAsync(new(id, 1, 1, "in-review", "draft", _now, _userId), Ct));

        var removal = await _items.RemoveAsync(new(id, 1, [], _now, _userId), Ct);

        Assert.Equal((false, 0), (removal.IsRemoved, removal.NeededBy.Count));
        Assert.NotNull(await _items.FindAsync(_projectId, _item.PublicId, Ct));
    }

    // AC-118
    [Fact]
    public async Task An_item_that_was_removed_meanwhile_stays_as_it_was()
    {
        var id = (await _items.AddAsync(_item, Ct))!.Id;
        Assert.True((await _items.RemoveAsync(new(id, 1, [], _now, _userId), Ct)).IsRemoved);

        Assert.False(await _items.UpdateAsync(new(id, 1, "~/new", 1, _fields, _now, _userId), Ct));
        Assert.False(await _items.ChangeStatusAsync(new(id, 1, 1, "draft", "approved", _now, _userId), Ct));
        Assert.False(await _items.StartVersionAsync(new(id, 1, 2, _fields, _now, _userId), Ct));
        Assert.False((await _items.RemoveAsync(new(id, 1, [], _now.AddDays(1), _userId), Ct)).IsRemoved);

        var stored = await _db.Items.AsNoTracking().SingleAsync(Ct);
        Assert.Equal(("~", 1, _now), (stored.Path, stored.Revision, stored.RemovedAtUtc));
        Assert.Empty(await _items.ListAsync(_projectId, [id], Ct));
        Assert.Empty(await _items.CountByPathAsync(_projectId, Ct));
        Assert.Null(await _items.FindByNumberAsync(_projectId, new ItemNumber("requirement", 1), Ct));
    }

    // AC-125
    [Fact]
    public async Task A_new_item_that_links_to_one_removed_meanwhile_is_not_stored()
    {
        var gone = (await _items.AddAsync(_item, Ct))!.Id;
        var stays = (await _items.AddAsync(_item with { PublicId = Guid.NewGuid() }, Ct))!.Id;
        await _items.RemoveAsync(new(gone, 1, [], _now, _userId), Ct);
        NewItem LinkedTo(params int[] targets) => _item with
        {
            PublicId = Guid.NewGuid(),
            Links = [.. targets.Select(target => new NewItemLink(Guid.NewGuid(), $"to-{target}", target, 1))],
        };

        Assert.Null(await _items.AddAsync(LinkedTo(stays, gone), Ct));
        Assert.NotNull(await _items.AddAsync(LinkedTo(stays), Ct));
        Assert.Equal(1, await _db.Links.CountAsync(Ct));
    }

    public async ValueTask DisposeAsync()
    {
        await _db.DisposeAsync();
        _database.Dispose();
    }
}
