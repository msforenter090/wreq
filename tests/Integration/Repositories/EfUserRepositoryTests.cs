using Microsoft.EntityFrameworkCore;
using Wreq.Core.Users;
using Wreq.Infrastructure.Repositories;

namespace Wreq.IntegrationTests.Repositories;

/// <summary>Users and tokens together, because changing a user ends sign-ins.</summary>
public sealed class EfUserRepositoryTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 27, 10, 0, 0, DateTimeKind.Utc);
    private static readonly StoredUser Ana = new(Guid.NewGuid(), "Ana", "ana@example.com", "hash", true, Now);
    private static readonly StoredUser Ben = new(Guid.NewGuid(), "Ben", "ben@example.com", "hash", true, Now);
    private readonly TestDatabase _database = new();

    public EfUserRepositoryTests()
    {
        Assert.True(Users().TryAddAsync(Ana).GetAwaiter().GetResult());
        Assert.True(Users().TryAddAsync(Ben).GetAwaiter().GetResult());
    }

    public void Dispose() => _database.Dispose();

    private EfUserRepository Users() => new(_database.CreateContext());

    private EfTokenRepository Tokens() => new(_database.CreateContext());

    private async Task<StoredToken> AddTokenAsync(StoredUser user, TokenKind kind, int createdDaysAgo = 0, int lastsDays = 14)
    {
        var created = Now.AddDays(-createdDaysAgo);
        var token = new StoredToken(
            Guid.NewGuid(), user.Id, kind, kind == TokenKind.Agent ? "Claude Code" : null, TokenSecret.Hash(TokenSecret.New()), created, null, created.AddDays(lastsDays));
        if (kind == TokenKind.Agent)
        {
            await Tokens().AddAgentTokenAsync(token);
        }
        else
        {
            Assert.True(await Tokens().TryAddSignInAsync(token, "hash"));
        }

        return token;
    }

    private async Task<bool> ExistsAsync(StoredToken token) => await Tokens().FindAsync(token.Hash) is not null;

    [Fact]
    public async Task Added_user_is_found_by_id_and_address()
    {
        Assert.Equal(Ana, await Users().FindAsync(Ana.Id));
        Assert.Equal(Ana, await Users().FindByEmailAsync("ana@example.com"));
        Assert.Null(await Users().FindByEmailAsync("nobody@example.com"));
    }

    [Fact]
    public async Task Address_can_be_used_only_once()
    {
        Assert.False(await Users().TryAddAsync(Ana with { Id = Guid.NewGuid(), Name = "Another" }));

        Assert.Equal(3L, _database.Scalar("SELECT COUNT(*) FROM Users")); // with the built-in one
    }

    [Fact]
    public async Task Built_in_user_of_the_seed_files_is_in_every_database_but_cannot_be_found_to_sign_in()
    {
        using var database = new TestDatabase();
        var users = new EfUserRepository(database.CreateContext());

        Assert.Equal(SeedUser.Reference.Name, database.Scalar("SELECT Name FROM Users"));
        Assert.Null(await users.FindAsync(SeedUser.Reference.Id));
        Assert.False(await users.AnyAsync());
        Assert.True(await Users().AnyAsync());
    }

    [Fact]
    public async Task Token_is_found_by_its_hash_with_its_user()
    {
        var token = await AddTokenAsync(Ana, TokenKind.Agent);

        Assert.Equal((token, Ana), await Tokens().FindAsync(token.Hash));
        Assert.Null(await Tokens().FindAsync(TokenSecret.Hash("unknown")));
    }

    [Fact]
    public async Task Use_of_a_token_is_stored()
    {
        var token = await AddTokenAsync(Ana, TokenKind.SignIn);
        var other = await AddTokenAsync(Ana, TokenKind.SignIn);

        await Tokens().SetUsedAsync(token.Id, Now.AddDays(1), Now.AddDays(15));

        Assert.Equal(token with { LastUsedAtUtc = Now.AddDays(1), ExpiresAtUtc = Now.AddDays(15) }, (await Tokens().FindAsync(token.Hash))!.Value.Token);
        Assert.Equal(other, (await Tokens().FindAsync(other.Hash))!.Value.Token);
    }

    // AC-94
    [Fact]
    public async Task New_password_ends_the_sign_ins_of_this_user_and_keeps_the_tokens_of_agents()
    {
        var (signIn, agent, bens) = (await AddTokenAsync(Ana, TokenKind.SignIn), await AddTokenAsync(Ana, TokenKind.Agent), await AddTokenAsync(Ben, TokenKind.SignIn));

        await Users().SetPasswordAsync(Ana.Id, "another hash");

        Assert.Equal("another hash", (await Users().FindAsync(Ana.Id))!.PasswordHash);
        Assert.Equal("hash", (await Users().FindAsync(Ben.Id))!.PasswordHash);
        Assert.Equal((false, true, true), (await ExistsAsync(signIn), await ExistsAsync(agent), await ExistsAsync(bens)));
    }

    // AC-93
    [Fact]
    public async Task Inactive_user_loses_all_tokens_also_when_active_again()
    {
        var (signIn, agent, bens) = (await AddTokenAsync(Ana, TokenKind.SignIn), await AddTokenAsync(Ana, TokenKind.Agent), await AddTokenAsync(Ben, TokenKind.Agent));

        await Users().SetActiveAsync(Ana.Id, false);
        Assert.False((await Users().FindAsync(Ana.Id))!.IsActive);
        await Users().SetActiveAsync(Ana.Id, true);

        Assert.Equal(Ana, await Users().FindAsync(Ana.Id));
        Assert.Equal((false, false, true), (await ExistsAsync(signIn), await ExistsAsync(agent), await ExistsAsync(bens)));
    }

    [Fact]
    public async Task Sign_in_is_not_stored_when_the_password_or_the_user_changed_in_the_meantime()
    {
        var token = new StoredToken(Guid.NewGuid(), Ana.Id, TokenKind.SignIn, null, "h", Now, null, Now.AddDays(14));

        Assert.False(await Tokens().TryAddSignInAsync(token, "the hash before"));
        await Users().SetActiveAsync(Ana.Id, false);
        Assert.False(await Tokens().TryAddSignInAsync(token, "hash"));

        Assert.Equal(0L, _database.Scalar("SELECT COUNT(*) FROM AccessTokens"));
    }

    [Fact]
    public async Task Signing_in_cleans_up_the_ended_sign_ins_of_this_user_only()
    {
        var ended = await AddTokenAsync(Ana, TokenKind.SignIn, createdDaysAgo: 20);
        var bens = await AddTokenAsync(Ben, TokenKind.SignIn, createdDaysAgo: 20);
        var agent = await AddTokenAsync(Ana, TokenKind.Agent, createdDaysAgo: 20); // stays, so that its user sees that it ended
        var current = await AddTokenAsync(Ana, TokenKind.SignIn, createdDaysAgo: 5);

        await AddTokenAsync(Ana, TokenKind.SignIn);

        Assert.Equal((false, true, true, true), (await ExistsAsync(ended), await ExistsAsync(bens), await ExistsAsync(agent), await ExistsAsync(current)));
    }

    [Fact]
    public async Task List_and_remove_see_only_tokens_of_the_user_and_the_kind()
    {
        var second = await AddTokenAsync(Ana, TokenKind.Agent, createdDaysAgo: 1);
        var first = await AddTokenAsync(Ana, TokenKind.Agent, createdDaysAgo: 2);
        var bens = await AddTokenAsync(Ben, TokenKind.Agent);
        var signIn = await AddTokenAsync(Ana, TokenKind.SignIn);

        Assert.Equal([first, second], await Tokens().ListAsync(Ana.Id, TokenKind.Agent));
        Assert.False(await Tokens().RemoveAsync(Ana.Id, TokenKind.Agent, bens.Id));
        Assert.False(await Tokens().RemoveAsync(Ana.Id, TokenKind.Agent, signIn.Id));
        Assert.True(await Tokens().RemoveAsync(Ana.Id, TokenKind.Agent, first.Id));

        Assert.Equal([second], await Tokens().ListAsync(Ana.Id, TokenKind.Agent));
        Assert.True(await ExistsAsync(bens));
    }

    [Fact]
    public async Task User_who_made_something_cannot_be_deleted()
    {
        await AddTokenAsync(Ana, TokenKind.Agent);
        using var db = _database.CreateContext();

        await Assert.ThrowsAsync<Microsoft.Data.Sqlite.SqliteException>(() => db.Users.Where(u => u.PublicId == Ana.Id).ExecuteDeleteAsync());
    }
}
