using Microsoft.Data.Sqlite;
using Wreq.Core.Common;
using Wreq.Core.Items;
using Wreq.Core.Projects;
using Wreq.Core.Workflows;
using Wreq.Infrastructure.Repositories;

namespace Wreq.IntegrationTests.Repositories;

public sealed class EfItemRepositoryTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 27, 10, 0, 0, DateTimeKind.Utc);
    private readonly TestDatabase _database = new();

    public EfItemRepositoryTests()
    {
        new EfWorkflowRepository(_database.CreateContext()).TryAddAsync(new StoredWorkflow("default", 1, "v1", "h1", Now)).GetAwaiter().GetResult();
        var projects = new EfProjectRepository(_database.CreateContext());
        projects.TryAddAsync(new StoredProject("WREQ", "wreq", "default", 1, Now)).GetAwaiter().GetResult();
        projects.TryAddAsync(new StoredProject("OTHER", "other", "default", 1, Now)).GetAwaiter().GetResult();
    }

    public void Dispose() => _database.Dispose();

    private EfItemRepository Repository() => new(_database.CreateContext());

    private static StoredItem Item(
        string type = "requirement",
        string path = "~/requirements",
        Dictionary<string, FieldValue>? fields = null,
        string project = "WREQ",
        int minute = 0) => new(
        Guid.NewGuid(), project, type, ItemPath.Parse(path).Value!, 1, "draft",
        fields ?? new Dictionary<string, FieldValue>
        {
            ["title"] = FieldValue.Text("Pin a project"),
            ["kind"] = FieldValue.Text("functional"),
            ["estimate"] = FieldValue.Integer(3),
            ["text"] = FieldValue.Markdown("A project is pinned."),
        },
        Now.AddMinutes(minute), SystemUser.Name, Now.AddMinutes(minute), SystemUser.Name);

    private static ItemQuery Query(string[]? types = null, string? under = null, params FieldCondition[] conditions) =>
        new("WREQ", types ?? ["requirement", "acceptanceCriterion"], under is null ? null : ItemPath.Parse(under).Value!, conditions);

    private static void AssertSame(StoredItem expected, StoredItem? actual)
    {
        Assert.NotNull(actual);
        Assert.Equal(expected with { Fields = actual.Fields }, actual);
        Assert.Equal(expected.Fields.OrderBy(f => f.Key), actual.Fields.OrderBy(f => f.Key));
    }

    [Fact]
    public async Task Added_item_reads_back_the_same()
    {
        var item = Item();

        await Repository().AddAsync(item);

        AssertSame(item, await Repository().GetAsync("WREQ", item.Id));
    }

    [Fact]
    public async Task Each_field_value_is_stored_in_the_column_for_its_type()
    {
        await Repository().AddAsync(Item());

        Assert.Equal("functional", _database.Scalar("SELECT TextValue FROM ItemFieldValues WHERE Field = 'kind'"));
        Assert.Equal(3L, _database.Scalar("SELECT IntegerValue FROM ItemFieldValues WHERE Field = 'estimate'"));
        Assert.Equal("A project is pinned.", _database.Scalar("SELECT MarkdownValue FROM ItemFieldValues WHERE Field = 'text'"));
        Assert.Equal(1L, _database.Scalar("SELECT COUNT(*) FROM ItemFieldValues WHERE Field = 'text' AND TextValue IS NULL AND IntegerValue IS NULL"));
        Assert.Equal("/requirements", _database.Scalar("SELECT Path FROM Items"));
        Assert.Equal(1L, _database.Scalar("SELECT COUNT(*) FROM ItemVersions WHERE Version = 1 AND Status = 'draft'"));
    }

    [Fact]
    public async Task Check_constraint_rejects_a_value_in_two_columns()
    {
        await Repository().AddAsync(Item());

        var ex = Assert.Throws<SqliteException>(() =>
            _database.Execute("INSERT INTO ItemFieldValues (ItemId, Version, Field, TextValue, IntegerValue) VALUES (1, 1, 'x', 'a', 1)"));
        Assert.Contains("CK_ItemFieldValues_OneValue", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Item_is_only_found_in_its_own_project()
    {
        var item = Item();
        await Repository().AddAsync(item);

        Assert.Null(await Repository().GetAsync("OTHER", item.Id));
        Assert.Null(await Repository().GetAsync("WREQ", Guid.NewGuid()));
    }

    [Fact]
    public async Task Update_overwrites_fields_and_path_without_a_new_version()
    {
        var item = Item();
        await Repository().AddAsync(item);
        var updated = item with
        {
            Path = ItemPath.Parse("~/moved").Value!,
            Fields = new Dictionary<string, FieldValue> { ["title"] = FieldValue.Text("New title") },
            UpdatedAtUtc = Now.AddHours(1),
        };

        Assert.True(await Repository().UpdateAsync(updated));

        AssertSame(updated, await Repository().GetAsync("WREQ", item.Id));
        Assert.Equal(1L, _database.Scalar("SELECT COUNT(*) FROM ItemVersions"));
        Assert.Equal(1L, _database.Scalar("SELECT COUNT(*) FROM ItemFieldValues"));
    }

    [Fact]
    public async Task Update_of_missing_item_returns_false()
    {
        Assert.False(await Repository().UpdateAsync(Item()));
    }

    [Fact]
    public async Task List_filters_by_project_and_type_oldest_first()
    {
        var first = Item(minute: 0);
        var second = Item(type: "acceptanceCriterion", minute: 1);
        await Repository().AddAsync(second);
        await Repository().AddAsync(first);
        await Repository().AddAsync(Item(project: "OTHER"));
        await Repository().AddAsync(Item(type: "testPlan"));

        var all = await Repository().ListAsync(Query());
        var requirements = await Repository().ListAsync(Query(["requirement"]));

        Assert.Equal([first.Id, second.Id], all.Select(i => i.Id));
        Assert.Equal([first.Id], requirements.Select(i => i.Id));
    }

    [Fact]
    public async Task Path_filter_matches_whole_segments_and_includes_sub_paths()
    {
        var exact = Item(path: "~/req");
        var below = Item(path: "~/req/functional");
        var other = Item(path: "~/requirements");
        var wildcard = Item(path: "~/rex/a"); // matches ~/re_ only if '_' were used as a LIKE wildcard
        foreach (var item in new[] { exact, below, other, wildcard })
        {
            await Repository().AddAsync(item);
        }

        var found = await Repository().ListAsync(Query(under: "~/req"));
        var underscore = await Repository().ListAsync(Query(under: "~/re_"));
        var root = await Repository().ListAsync(Query(under: "~"));

        Assert.Equal(new[] { exact.Id, below.Id }.Order(), found.Select(i => i.Id).Order());
        Assert.Empty(underscore);
        Assert.Equal(4, root.Count);
    }

    [Fact]
    public async Task Field_conditions_match_text_and_integer_values_and_combine_with_and()
    {
        var functional = Item();
        var constraint = Item(fields: new Dictionary<string, FieldValue>
        {
            ["title"] = FieldValue.Text("Constraint"),
            ["kind"] = FieldValue.Text("constraint"),
            ["estimate"] = FieldValue.Integer(5),
        });
        await Repository().AddAsync(functional);
        await Repository().AddAsync(constraint);

        var byKind = await Repository().ListAsync(Query(null, null, new FieldCondition("kind", "functional", null)));
        var byEstimate = await Repository().ListAsync(Query(null, null, new FieldCondition("estimate", "5", 5)));
        var both = await Repository().ListAsync(Query(null, null,
            new FieldCondition("kind", "constraint", null), new FieldCondition("estimate", "3", 3)));

        Assert.Equal([functional.Id], byKind.Select(i => i.Id));
        Assert.Equal([constraint.Id], byEstimate.Select(i => i.Id));
        Assert.Empty(both);
    }
}
