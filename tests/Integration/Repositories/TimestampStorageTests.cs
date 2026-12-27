using Wreq.Core.Projects;
using Wreq.Core.Workflows;
using Wreq.Infrastructure.Repositories;

namespace Wreq.IntegrationTests.Repositories;

/// <summary>Timestamps are stored as INTEGER Unix milliseconds, and existing text dates are converted by the migration.</summary>
public sealed class TimestampStorageTests
{
    private const string InitialMigration = "20261227124039_InitialWorkflowsAndProjects";
    private static readonly DateTime Now = new(2026, 12, 27, 14, 7, 19, 662, DateTimeKind.Utc);
    private static readonly long NowUnixMilliseconds = new DateTimeOffset(Now).ToUnixTimeMilliseconds();

    [Fact]
    public async Task Created_at_is_stored_as_integer_unix_milliseconds()
    {
        using var database = new TestDatabase();
        await new EfWorkflowRepository(database.CreateContext()).TryAddAsync(new StoredWorkflow("default", 1, "y", "h", Now));
        await new EfProjectRepository(database.CreateContext()).TryAddAsync(new StoredProject("WREQ", "wreq", "default", 1, Now));

        foreach (var table in new[] { "Workflows", "Projects" })
        {
            Assert.Equal("integer", database.Scalar($"""SELECT typeof("CreatedAtUtc") FROM "{table}" """));
            Assert.Equal(NowUnixMilliseconds, database.Scalar($"""SELECT "CreatedAtUtc" FROM "{table}" """));
        }
    }

    [Fact]
    public async Task Migration_converts_existing_text_dates_to_unix_milliseconds()
    {
        using var database = new TestDatabase(InitialMigration);
        database.Execute("""
            INSERT INTO "Workflows" ("Name", "Version", "Yaml", "Hash", "CreatedAtUtc") VALUES ('default', 1, 'y', 'h', '2026-12-27 14:07:19.6623807');
            INSERT INTO "Projects" ("Key", "Name", "WorkflowId", "CreatedAtUtc") VALUES ('WREQ', 'wreq', 1, '2026-12-27 14:07:19.662');
            """);

        database.MigrateTo(null);

        Assert.Equal("integer", database.Scalar("""SELECT typeof("CreatedAtUtc") FROM "Workflows" """));
        Assert.Equal(NowUnixMilliseconds, database.Scalar("""SELECT "CreatedAtUtc" FROM "Workflows" """));
        var project = await new EfProjectRepository(database.CreateContext()).GetAsync("WREQ");
        Assert.Equal(Now, project!.CreatedAtUtc);
        Assert.Equal(DateTimeKind.Utc, project.CreatedAtUtc.Kind);
    }

    [Fact]
    public void Migrating_down_restores_text_dates()
    {
        using var database = new TestDatabase();
        database.Execute($"""
            INSERT INTO "Workflows" ("Name", "Version", "Yaml", "Hash", "CreatedAtUtc") VALUES ('default', 1, 'y', 'h', {NowUnixMilliseconds});
            """);

        database.MigrateTo(InitialMigration);

        Assert.Equal("2026-12-27 14:07:19.662", database.Scalar("""SELECT "CreatedAtUtc" FROM "Workflows" """));
    }
}
