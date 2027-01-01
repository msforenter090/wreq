using System.Net;

namespace Wreq.Integration.Tests.Items;

public sealed class ItemSearchTests : IAsyncLifetime
{
    private const string Items = "/v1/projects/SHOP/items";

    private readonly Database _database = new();
    private readonly WreqServer _server;
    private ApiUser _ana = null!;

    public ItemSearchTests() => _server = new WreqServer(_database);

    public async ValueTask InitializeAsync()
    {
        _ana = await ApiUser.SignInAsync(_server, _database, "Ana");
        await _ana.UploadWorkflowAsync(ItemTests.Workflow);
        await _ana.PostAsync("/v1/projects", new { key = "SHOP", name = "Web shop", workflow = new { name = "test" } });
    }

    // AC-108
    [Fact]
    public async Task An_item_is_found_by_its_number()
    {
        for (var i = 1; i <= 11; i++)
        {
            await AddAsync($"Item {i:00}");
        }

        await _ana.PostAsync(Items, new { type = "AC", fields = new { title = "Criterion" } });
        await AddAsync("Mentions REQ-3");

        Assert.Equal("Item 01", await FindAsync("q=req-1"));
        Assert.Equal("Item 11", await FindAsync("q=REQ-11"));
        Assert.Equal("Item 03,Mentions REQ-3", await FindAsync("q=REQ-3"));
        Assert.Equal("Criterion", await FindAsync("q=AC-1"));
        Assert.Equal("", await FindAsync("q=AC-1%20Item"));
    }

    // AC-67, AC-90
    [Fact]
    public async Task Only_the_current_version_is_searched()
    {
        var id = (await _ana.PostAsync(Items, new { type = "REQ", fields = new { title = "Old", kind = "functional" } })).GetProperty("id");
        await AddAsync("Draft");
        await _ana.PutAsync($"{Items}/{id}/status", new { revision = 1, status = "approved" });
        Assert.Equal("Old", await FindAsync("status=approved"));

        await _ana.PutAsync($"{Items}/{id}/status", new { revision = 2, status = "draft" });
        await _ana.PutAsync($"{Items}/{id}", new { revision = 3, fields = new { title = "New", kind = "constraint" } });

        Assert.Equal("", await FindAsync("status=approved"));
        Assert.Equal("", await FindAsync("q=old"));
        Assert.Equal("", await FindAsync("*:field.kind=functional"));
        Assert.Equal("New", await FindAsync("*:field.kind=constraint"));
        Assert.Equal("Draft,New", await FindAsync("status=draft"));
    }

    // AC-30
    [Fact]
    public async Task A_search_that_is_not_valid_says_why()
    {
        var problem = await _ana.GetAsync($"{Items}?REQ:field.text=login&size=5", HttpStatusCode.BadRequest);

        Assert.Equal("items.invalidQuery", problem.GetProperty("code").GetString());
        Assert.Equal(["REQ:field.text", "size"], problem.GetProperty("errors").EnumerateObject().Select(e => e.Name).Order());
    }

    [Fact]
    public async Task Items_are_ordered_by_type_and_number()
    {
        await AddAsync("b");
        await _ana.PostAsync(Items, new { type = "AC", fields = new { title = "c" } });
        await AddAsync("a");

        var items = (await _ana.GetAsync(Items)).GetProperty("items").EnumerateArray();

        Assert.Equal(["AC-1", "REQ-1", "REQ-2"], items.Select(item => item.GetProperty("number").GetString()));
    }

    public async ValueTask DisposeAsync()
    {
        await _server.DisposeAsync();
        _database.Dispose();
    }

    private Task AddAsync(string title, string path = "~", string? text = null) =>
        _ana.PostAsync(Items, new { type = "REQ", path, fields = new { title, text } });

    /// <returns>The titles, in the order of the alphabet.</returns>
    private async Task<string> FindAsync(string conditions) => string.Join(',', (await _ana.GetAsync($"{Items}?{conditions}"))
        .GetProperty("items")
        .EnumerateArray()
        .Select(item => item.GetProperty("fields").GetProperty("title").GetString())
        .Order(StringComparer.Ordinal));
}
