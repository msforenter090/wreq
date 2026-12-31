namespace Wreq.Integration.Tests.Items;

/// <summary>Searches that change nothing, so that all of them can use the same items.</summary>
public sealed class ItemSearchConditionTests(ItemSearchConditionTests.Data data) : IClassFixture<ItemSearchConditionTests.Data>
{
    // AC-27
    [Theory]
    [InlineData("~/req", "below,here")]
    [InlineData("~/req/", "below,here")]
    [InlineData("~/req/functional", "below")]
    [InlineData("~/REQ", "case")]
    [InlineData("~/re_", "")]
    [InlineData("~", "below,beside,case,dash,here,root")]
    public async Task A_path_finds_everything_below_it(string path, string expected) =>
        Assert.Equal(expected, await data.FindAsync("PATHS", $"path={path}"));

    // AC-28, AC-29, AC-66
    [Theory]
    [InlineData("REQ:field.kind=functional", "r1,r2")]
    [InlineData("*:field.kind=functional", "a1,r1,r2")]
    [InlineData("*:field.kind=other", "a2")]
    [InlineData("REQ:field.estimate=3", "r1")]
    [InlineData("*:field.estimate=3", "a1,r1")]
    [InlineData("REQ:field.kind=functional&REQ:field.estimate=3", "r1")]
    [InlineData("REQ:field.kind=constraint&REQ:field.estimate=3", "")]
    [InlineData("REQ:field.title=r1", "r1")]
    [InlineData("REQ:field.title=R1", "")]
    [InlineData("REQ:field.title=r", "")]
    [InlineData("type=AC&*:field.kind=functional", "a1")]
    [InlineData("type=AC&REQ:field.kind=functional", "")]
    [InlineData("kind=document", "p1")]
    [InlineData("kind=item&q=1", "a1,r1")]
    public async Task All_conditions_have_to_hold(string conditions, string expected) =>
        Assert.Equal(expected, await data.FindAsync("FIELDS", conditions));

    // AC-89
    [Theory]
    [InlineData("übersicht DELETE", "Delete a project")]
    [InlineData("ÜBERSICHT", "Delete a project,Übersicht")]
    [InlineData("ject lete", "Delete a project")]
    [InlineData("delete nothing", "")]
    [InlineData("100%", "100% sure")]
    [InlineData("_", "")]
    [InlineData("'", "It's here")]
    [InlineData("functional", "")]
    public async Task Words_are_found_in_the_title_and_the_texts(string words, string expected) =>
        Assert.Equal(expected, await data.FindAsync("WORDS", $"q={Uri.EscapeDataString(words)}"));

    public sealed class Data : IAsyncLifetime
    {
        private readonly Database _database = new();
        private readonly WreqServer _server;
        private ApiUser _ana = null!;

        public Data() => _server = new WreqServer(_database);

        public async ValueTask InitializeAsync()
        {
            _ana = await ApiUser.SignInAsync(_server, _database, "Ana");
            await _ana.UploadWorkflowAsync(ItemTests.Workflow);
            foreach (var key in new[] { "PATHS", "FIELDS", "WORDS" })
            {
                await _ana.PostAsync("/v1/projects", new { key, name = key, workflow = new { name = "test" } });
            }

            await AddAsync("PATHS", "REQ", new { title = "here" }, "~/req");
            await AddAsync("PATHS", "REQ", new { title = "below" }, "~/req/functional");
            await AddAsync("PATHS", "REQ", new { title = "beside" }, "~/requirements");
            await AddAsync("PATHS", "REQ", new { title = "dash" }, "~/req-1/functional");
            await AddAsync("PATHS", "REQ", new { title = "case" }, "~/REQ/functional");
            await AddAsync("PATHS", "REQ", new { title = "root" }, "~");

            await AddAsync("FIELDS", "REQ", new { title = "r1", kind = "functional", estimate = 3 });
            await AddAsync("FIELDS", "REQ", new { title = "r2", kind = "functional", estimate = 30 });
            await AddAsync("FIELDS", "REQ", new { title = "r3", kind = "constraint", estimate = 5 });
            await AddAsync("FIELDS", "AC", new { title = "a1", kind = "functional", estimate = "3" });
            await AddAsync("FIELDS", "AC", new { title = "a2", kind = "other" });
            await AddAsync("FIELDS", "TP", new { title = "p1", text = "functional" });

            await AddAsync("WORDS", "REQ", new { title = "Delete a project", text = "Von der **Übersicht** aus.", kind = "functional" });
            await AddAsync("WORDS", "REQ", new { title = "Übersicht" });
            await AddAsync("WORDS", "REQ", new { title = "100% sure" });
            await AddAsync("WORDS", "REQ", new { title = "1000 things" });
            await AddAsync("WORDS", "REQ", new { title = "It's here" });
        }

        /// <returns>The titles, in the order of the alphabet.</returns>
        public async Task<string> FindAsync(string project, string conditions) =>
            string.Join(',', (await _ana.GetAsync($"/v1/projects/{project}/items?{conditions}"))
                .GetProperty("items")
                .EnumerateArray()
                .Select(item => item.GetProperty("fields").GetProperty("title").GetString())
                .Order(StringComparer.Ordinal));

        public async ValueTask DisposeAsync()
        {
            await _server.DisposeAsync();
            _database.Dispose();
        }

        private Task AddAsync(string project, string type, object fields, string path = "~") =>
            _ana.PostAsync($"/v1/projects/{project}/items", new { type, path, fields });
    }
}
