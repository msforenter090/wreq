using Microsoft.EntityFrameworkCore;
using Wreq.Core;
using Wreq.Infrastructure;

namespace Wreq.Integration.Tests;

public sealed class DatabaseSetupTests : IDisposable
{
    private readonly Database _database = new();

    // AC-41
    [Fact]
    public async Task The_tables_are_made_on_the_first_start()
    {
        Assert.False(File.Exists(_database.Path));

        Assert.True((await EnsureReadyAsync()).IsSuccess);

        Assert.Equal(0, await _database.ExecuteAsync("SELECT COUNT(*) FROM Users"));
        Assert.True((await EnsureReadyAsync()).IsSuccess);
    }

    [Fact]
    public async Task Two_programs_can_start_at_the_same_moment()
    {
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(EnsureReadyAsync)));

        Assert.All(results, result => Assert.True(result.IsSuccess, result.Error?.Message));
    }

    // AC-74
    [Theory]
    [InlineData("ALTER TABLE Users ADD COLUMN Nickname TEXT")]
    [InlineData("CREATE TABLE Other (Id INTEGER)")]
    [InlineData("DROP INDEX IX_Users_EmailKey")]
    public async Task A_database_of_another_data_model_is_refused_and_stays_as_it_is(string change)
    {
        await EnsureReadyAsync();
        await _database.ExecuteAsync(change);
        var before = await File.ReadAllBytesAsync(_database.Path, TestContext.Current.CancellationToken);

        var result = await EnsureReadyAsync();

        Assert.Equal("database.otherModel", result.Error?.Code);
        Assert.Contains("copy-users", result.Error!.Message);
        Assert.Equal(before, await File.ReadAllBytesAsync(_database.Path, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_file_that_is_no_database_is_refused_and_stays_as_it_is()
    {
        var text = string.Concat(Enumerable.Repeat("This is a letter to my aunt. ", 100));
        await File.WriteAllTextAsync(_database.Path, text, TestContext.Current.CancellationToken);

        var result = await EnsureReadyAsync();

        Assert.Equal("database.notUsable", result.Error?.Code);
        Assert.Equal(text, await File.ReadAllTextAsync(_database.Path, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void A_relative_name_starts_in_the_folder_of_the_program() => Assert.Equal(
        Path.Combine(Path.GetTempPath(), "wreq.db"),
        new DatabaseFile("Data Source=wreq.db", Path.GetTempPath()).Path);

    public void Dispose() => _database.Dispose();

    private async Task<Result> EnsureReadyAsync()
    {
        var file = new DatabaseFile(_database.ConnectionString, Path.GetTempPath());
        await using var db = new WreqDbContext(
            new DbContextOptionsBuilder<WreqDbContext>().UseSqlite(file.ConnectionString).Options);
        return await new DatabaseSetup(db, file).EnsureReadyAsync(TestContext.Current.CancellationToken);
    }
}
