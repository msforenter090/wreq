using Wreq.Core.Projects;
using Wreq.Core.Workflows;
using Wreq.Infrastructure.Repositories;

namespace Wreq.IntegrationTests.Repositories;

/// <summary>Timestamps are stored as INTEGER Unix milliseconds.</summary>
public sealed class TimestampStorageTests
{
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
}
