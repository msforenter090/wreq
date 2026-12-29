using Wreq.Core.Workflows;
using Wreq.Infrastructure.Persistence;
using Wreq.Infrastructure.Repositories;

namespace Wreq.IntegrationTests;

public sealed class DatabaseSetupTests
{
    // AC-41
    [Fact]
    public async Task Database_made_from_this_model_is_used_as_it_is()
    {
        using var database = new TestDatabase(); // creates the tables
        await new EfWorkflowRepository(database.CreateContext()).TryAddAsync(new StoredWorkflow("default", 1, "y", "h", DateTime.UnixEpoch));

        Assert.True(DatabaseSetup.CreateOrCheck(database.CreateContext()));

        Assert.Equal(1L, database.Scalar("SELECT COUNT(*) FROM Workflows"));
    }

    // AC-74: 0 is what a database has that was made by something else, for example by the migrations wreq had before.
    [Theory]
    [InlineData(0)]
    [InlineData(12345)]
    public async Task Database_made_from_another_model_is_refused_and_not_changed(int model)
    {
        using var database = new TestDatabase();
        await new EfWorkflowRepository(database.CreateContext()).TryAddAsync(new StoredWorkflow("default", 1, "y", "h", DateTime.UnixEpoch));
        database.Execute($"PRAGMA user_version = {model}");

        Assert.False(DatabaseSetup.CreateOrCheck(database.CreateContext()));

        Assert.Equal((long)model, database.Scalar("PRAGMA user_version"));
        Assert.Equal(1L, database.Scalar("SELECT COUNT(*) FROM Workflows"));
    }
}
