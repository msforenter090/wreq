using Microsoft.Data.Sqlite;
using Wreq.Core.Common;
using Wreq.Core.Items;
using Wreq.Core.Links;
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
        Guid.NewGuid(), project, type, ItemPath.Parse(path).Value!, 1, 1, "draft",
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

        await Repository().AddAsync(item, []);

        AssertSame(item, await Repository().GetAsync("WREQ", item.Id));
    }

    [Fact]
    public async Task Each_field_value_is_stored_in_the_column_for_its_type()
    {
        await Repository().AddAsync(Item(), []);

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
        await Repository().AddAsync(Item(), []);

        var ex = Assert.Throws<SqliteException>(() =>
            _database.Execute("INSERT INTO ItemFieldValues (ItemId, Version, Field, TextValue, IntegerValue) VALUES (1, 1, 'x', 'a', 1)"));
        Assert.Contains("CK_ItemFieldValues_OneValue", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Item_is_only_found_in_its_own_project()
    {
        var item = Item();
        await Repository().AddAsync(item, []);

        Assert.Null(await Repository().GetAsync("OTHER", item.Id));
        Assert.Null(await Repository().GetAsync("WREQ", Guid.NewGuid()));
    }

    [Fact]
    public async Task Update_overwrites_fields_and_path_without_a_new_version()
    {
        var item = Item();
        await Repository().AddAsync(item, []);
        var updated = item with
        {
            Revision = 2,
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
        await Repository().AddAsync(second, []);
        await Repository().AddAsync(first, []);
        await Repository().AddAsync(Item(project: "OTHER"), []);
        await Repository().AddAsync(Item(type: "testPlan"), []);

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
            await Repository().AddAsync(item, []);
        }

        var found = await Repository().ListAsync(Query(under: "~/req"));
        var underscore = await Repository().ListAsync(Query(under: "~/re_"));
        var root = await Repository().ListAsync(Query(under: "~"));

        Assert.Equal(new[] { exact.Id, below.Id }.Order(), found.Select(i => i.Id).Order());
        Assert.Empty(underscore);
        Assert.Equal(4, root.Count);
    }

    // AC-66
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
        await Repository().AddAsync(functional, []);
        await Repository().AddAsync(constraint, []);

        var byKind = await Repository().ListAsync(Query(null, null, new FieldCondition("kind", "functional", null)));
        var byEstimate = await Repository().ListAsync(Query(null, null, new FieldCondition("estimate", "5", 5)));
        var both = await Repository().ListAsync(Query(null, null,
            new FieldCondition("kind", "constraint", null), new FieldCondition("estimate", "3", 3)));

        Assert.Equal([functional.Id], byKind.Select(i => i.Id));
        Assert.Equal([constraint.Id], byEstimate.Select(i => i.Id));
        Assert.Empty(both);
    }

    private static StoredItem Next(StoredItem item) => item with
    {
        Version = item.Version + 1,
        Revision = item.Revision + 1,
        Status = "draft",
        Fields = new Dictionary<string, FieldValue> { ["title"] = FieldValue.Text("Changed") },
        UpdatedAtUtc = item.UpdatedAtUtc.AddHours(1),
    };

    [Fact]
    public async Task Added_version_becomes_current_and_the_old_one_reads_back_unchanged()
    {
        var item = Item() with { Status = "approved" };
        await Repository().AddAsync(item, []);
        var next = Next(item);

        Assert.True(await Repository().AddVersionAsync(next));

        AssertSame(next, await Repository().GetAsync("WREQ", item.Id));
        var old = await Repository().GetVersionAsync("WREQ", item.Id, 1);
        Assert.Equal((1, "approved", item.CreatedAtUtc), (old!.Version, old.Status, old.CreatedAtUtc));
        Assert.Equal(item.Fields.OrderBy(f => f.Key), old.Fields.OrderBy(f => f.Key));
        Assert.Equal(
            [new ItemVersionSummary(1, "approved", item.CreatedAtUtc, SystemUser.Name), new ItemVersionSummary(2, "draft", next.UpdatedAtUtc, SystemUser.Name)],
            await Repository().ListVersionsAsync("WREQ", item.Id));
    }

    // AC-67
    [Fact]
    public async Task Search_sees_only_the_current_version()
    {
        var item = Item() with { Status = "approved" };
        await Repository().AddAsync(item, []);
        await Repository().AddVersionAsync(Next(item));

        Assert.Empty(await Repository().ListAsync(Query(null, null, new FieldCondition("title", "Pin a project", null))));
        Assert.Single(await Repository().ListAsync(Query(null, null, new FieldCondition("title", "Changed", null))));
    }

    [Fact]
    public async Task Second_change_based_on_the_same_revision_writes_nothing()
    {
        var item = Item() with { Status = "approved" };
        await Repository().AddAsync(item, []);
        var first = Next(item);
        await Repository().AddVersionAsync(first);

        Assert.False(await Repository().AddVersionAsync(Next(item) with { Path = ItemPath.Root }));
        Assert.False(await Repository().UpdateAsync(item with { Revision = 2, Path = ItemPath.Root }));
        Assert.False(await Repository().SetStatusAsync(item with { Revision = 2, Status = "obsolete" }));

        AssertSame(first, await Repository().GetAsync("WREQ", item.Id));
    }

    [Fact]
    public async Task Overwriting_a_draft_that_was_approved_meanwhile_writes_nothing()
    {
        var draft = Item();
        await Repository().AddAsync(draft, []);
        var approved = draft with { Revision = 2, Status = "approved", UpdatedAtUtc = Now.AddHours(1) };
        Assert.True(await Repository().SetStatusAsync(approved));

        Assert.False(await Repository().UpdateAsync(draft with { Revision = 2, Fields = Next(draft).Fields }));

        AssertSame(approved, await Repository().GetAsync("WREQ", draft.Id));
        Assert.Equal(1L, _database.Scalar("SELECT COUNT(*) FROM ItemVersions"));
    }

    // AC-77
    [Fact]
    public async Task Having_left_the_initial_status_is_stored_per_version()
    {
        var draft = Item();
        await Repository().AddAsync(draft, []);
        AssertSame(draft, await Repository().GetAsync("WREQ", draft.Id));

        var reopened = draft with { Revision = 2, LeftInitialStatus = true };
        Assert.True(await Repository().SetStatusAsync(reopened));
        AssertSame(reopened, await Repository().GetAsync("WREQ", draft.Id));
        AssertSame(reopened, Assert.Single(await Repository().ListAsync(Query())));

        var next = Next(reopened) with { LeftInitialStatus = false };
        Assert.True(await Repository().AddVersionAsync(next));
        AssertSame(next, await Repository().GetAsync("WREQ", draft.Id));
        Assert.Equal(1L, _database.Scalar("SELECT LeftInitialStatus FROM ItemVersions WHERE Version = 1"));
    }

    [Fact]
    public async Task Versions_are_only_found_in_the_items_own_project()
    {
        var item = Item();
        await Repository().AddAsync(item, []);

        Assert.Empty(await Repository().ListVersionsAsync("OTHER", item.Id));
        Assert.Null(await Repository().GetVersionAsync("OTHER", item.Id, 1));
        Assert.Null(await Repository().GetVersionAsync("WREQ", item.Id, 2));
    }

    // AC-50
    [Fact]
    public async Task Second_edit_of_the_same_draft_writes_nothing()
    {
        var draft = Item();
        await Repository().AddAsync(draft, []);
        var first = draft with { Revision = 2, Fields = Next(draft).Fields };
        Assert.True(await Repository().UpdateAsync(first));

        Assert.False(await Repository().UpdateAsync(draft with { Revision = 2, Path = ItemPath.Root }));

        AssertSame(first, await Repository().GetAsync("WREQ", draft.Id));
    }

    // AC-74
    [Fact]
    public async Task Migration_starts_existing_items_at_revision_1()
    {
        using var database = new TestDatabase("20261227184821_AddItemsAndLinks");
        var id = Guid.NewGuid();
        database.Execute($"""
            INSERT INTO "Workflows" ("Name", "Version", "Yaml", "Hash", "CreatedAtUtc") VALUES ('default', 1, 'y', 'h', 0);
            INSERT INTO "Projects" ("Key", "Name", "WorkflowId", "CreatedAtUtc") VALUES ('WREQ', 'wreq', 1, 0);
            INSERT INTO "Items" ("PublicId", "ProjectId", "Type", "Path", "CurrentVersion", "CreatedAtUtc", "CreatedBy", "UpdatedAtUtc", "UpdatedBy")
                VALUES ('{id.ToString().ToUpperInvariant()}', 1, 'requirement', '/', 1, 0, 'a', 0, 'a');
            INSERT INTO "ItemVersions" ("ItemId", "Version", "Status", "CreatedAtUtc", "CreatedBy") VALUES (1, 1, 'draft', 0, 'a');
            """);

        database.MigrateTo(null);

        var item = await new EfItemRepository(database.CreateContext()).GetAsync("WREQ", id);
        Assert.Equal((1, 1), (item!.Version, item.Revision));
    }

    // AC-74: a version that was replaced, or that a link was reviewed against, had left its initial status.
    [Fact]
    public void Migration_marks_the_versions_known_to_have_left_their_initial_status()
    {
        using var database = new TestDatabase("20261229150559_AddLinkReviews");
        database.Execute("""
            INSERT INTO "Workflows" ("Name", "Version", "Yaml", "Hash", "CreatedAtUtc") VALUES ('default', 1, 'y', 'h', 0);
            INSERT INTO "Projects" ("Key", "Name", "WorkflowId", "CreatedAtUtc") VALUES ('WREQ', 'wreq', 1, 0);
            INSERT INTO "Items" ("PublicId", "ProjectId", "Type", "Path", "CurrentVersion", "Revision", "CreatedAtUtc", "CreatedBy", "UpdatedAtUtc", "UpdatedBy") VALUES
                ('A', 1, 'requirement', '/', 2, 4, 0, 'a', 0, 'a'),
                ('B', 1, 'requirement', '/', 1, 3, 0, 'a', 0, 'a'),
                ('C', 1, 'requirement', '/', 1, 1, 0, 'a', 0, 'a');
            INSERT INTO "ItemVersions" ("ItemId", "Version", "Status", "CreatedAtUtc", "CreatedBy") VALUES
                (1, 1, 'draft', 0, 'a'), (1, 2, 'draft', 0, 'a'), (2, 1, 'draft', 0, 'a'), (3, 1, 'draft', 0, 'a');
            INSERT INTO "Links" ("PublicId", "ProjectId", "Type", "FromItemId", "ToItemId", "ReviewedToVersion", "ReviewedAtUtc", "ReviewedBy", "CreatedAtUtc", "CreatedBy") VALUES
                ('L', 1, 'verifies', 3, 2, 1, 5, 'a', 0, 'a'),
                ('M', 1, 'verifies', 2, 3, 1, NULL, NULL, 0, 'a');
            """);

        database.MigrateTo(null);

        Assert.Equal("1.1=1 1.2=0 2.1=1 3.1=0", database.Scalar(
            """SELECT group_concat("ItemId" || '.' || "Version" || '=' || "LeftInitialStatus", ' ') FROM (SELECT * FROM "ItemVersions" ORDER BY "ItemId", "Version")"""));
    }

    private static NewLink LinkTo(StoredItem from, Guid to, string type = "verifies") =>
        new(Guid.NewGuid(), "WREQ", type, from.Id, to, 1, Now, SystemUser.Name);

    [Fact]
    public async Task Item_is_stored_with_its_links()
    {
        var target = Item();
        await Repository().AddAsync(target, []);
        var item = Item(type: "acceptanceCriterion");
        var link = LinkTo(item, target.Id);

        await Repository().AddAsync(item, [link]);

        Assert.Equal(
            new StoredLink(link.Id, "WREQ", "verifies", new LinkEnd(item.Id, "acceptanceCriterion", 1), new LinkEnd(target.Id, "requirement", 1), 1, Now, SystemUser.Name),
            await new EfLinkRepository(_database.CreateContext()).GetAsync("WREQ", link.Id));
    }

    [Fact]
    public async Task Item_is_not_stored_when_one_of_its_links_fails()
    {
        var target = Item();
        await Repository().AddAsync(target, []);
        var item = Item(type: "acceptanceCriterion");

        // The same link twice breaks the unique index.
        await Assert.ThrowsAsync<Microsoft.EntityFrameworkCore.DbUpdateException>(() =>
            Repository().AddAsync(item, [LinkTo(item, target.Id), LinkTo(item, target.Id)]));

        Assert.Null(await Repository().GetAsync("WREQ", item.Id));
        Assert.Equal(0L, _database.Scalar("SELECT COUNT(*) FROM Links"));
    }

    [Fact]
    public async Task Link_ends_are_those_that_exist_in_the_project()
    {
        var item = Item();
        var other = Item(project: "OTHER");
        await Repository().AddAsync(item, []);
        await Repository().AddAsync(other, []);

        var ends = await Repository().GetLinkEndsAsync("WREQ", [item.Id, other.Id, Guid.NewGuid()]);

        Assert.Equal([new LinkEnd(item.Id, "requirement", 1)], ends);
    }
}
