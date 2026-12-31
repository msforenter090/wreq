using Microsoft.EntityFrameworkCore;
using Wreq.Core.Users;
using Wreq.Infrastructure;
using Wreq.Infrastructure.Users;

namespace Wreq.Integration.Tests.Users;

/// <summary>
/// What happens when something changes between a check of a service and the write. The services cannot see it, so the repositories
/// have to look again.
/// </summary>
public sealed class UserRepositoryTests : IAsyncLifetime
{
    private static readonly DateTime _now = new(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly Database _database = new();
    private WreqDbContext _db = null!;
    private UserRepository _users = null!;
    private AccessTokenRepository _tokens = null!;
    private User _ana = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _database.AddUserAsync("ana@example.org", "Ana");
        _db = new WreqDbContext(new DbContextOptionsBuilder<WreqDbContext>().UseSqlite(_database.ConnectionString).Options);
        _users = new UserRepository(_db);
        _tokens = new AccessTokenRepository(_db);
        _ana = (await _users.FindByEmailAsync("ana@example.org", Ct))!;
    }

    [Fact]
    public async Task A_sign_in_with_a_password_that_was_replaced_meanwhile_is_not_stored()
    {
        await _users.SetPasswordAsync(_ana.Id, "new hash", null, null, Ct);

        Assert.False(await _tokens.AddSignInAsync(SignIn("a"), _ana.PasswordHash, Ct));

        Assert.Equal(0, await _db.AccessTokens.CountAsync(Ct));
        Assert.True(await _tokens.AddSignInAsync(SignIn("a"), "new hash", Ct));
    }

    [Fact]
    public async Task A_sign_in_of_a_user_who_was_made_inactive_meanwhile_is_not_stored()
    {
        await _users.SetActiveAsync(_ana.Id, false, Ct);

        Assert.False(await _tokens.AddSignInAsync(SignIn("a"), _ana.PasswordHash, Ct));

        Assert.Equal(0, await _db.AccessTokens.CountAsync(Ct));
    }

    [Fact]
    public async Task A_password_that_was_replaced_meanwhile_is_not_replaced_again()
    {
        await _tokens.AddSignInAsync(SignIn("a"), _ana.PasswordHash, Ct);

        Assert.False(await _users.SetPasswordAsync(_ana.Id, "mine", "an older hash", null, Ct));

        Assert.Equal(_ana.PasswordHash, (await _users.FindByEmailAsync("ana@example.org", Ct))!.PasswordHash);
        Assert.Equal(1, await _db.AccessTokens.CountAsync(Ct));
    }

    [Fact]
    public async Task Making_a_user_inactive_removes_the_sign_ins_and_keeps_the_tokens_of_agents()
    {
        await _tokens.AddSignInAsync(SignIn("a"), _ana.PasswordHash, Ct);
        await _tokens.AddForAgentAsync(Token("b", TokenKind.Agent, _now.AddDays(90)), Ct);

        await _users.SetActiveAsync(_ana.Id, false, Ct);

        Assert.Equal(TokenKind.Agent, (await _db.AccessTokens.AsNoTracking().SingleAsync(Ct)).Kind);
    }

    [Fact]
    public async Task Signing_in_removes_the_sign_ins_that_have_ended()
    {
        await _tokens.AddSignInAsync(Token("old", TokenKind.SignIn, _now), _ana.PasswordHash, Ct);
        await _tokens.AddForAgentAsync(Token("agent", TokenKind.Agent, _now), Ct);

        await _tokens.AddSignInAsync(SignIn("new"), _ana.PasswordHash, Ct);

        var left = await _db.AccessTokens.Select(t => t.SecretHash).ToListAsync(Ct);
        Assert.Equal(["agent", "new"], left.Order());
    }

    public async ValueTask DisposeAsync()
    {
        await _db.DisposeAsync();
        _database.Dispose();
    }

    private AccessToken SignIn(string hash) => Token(hash, TokenKind.SignIn, _now.AddDays(14));

    private AccessToken Token(string hash, TokenKind kind, DateTime expires) => new()
    {
        PublicId = Guid.NewGuid(),
        UserId = _ana.Id,
        Kind = kind,
        Name = kind == TokenKind.Agent ? "Claude Code" : null,
        SecretHash = hash,
        CreatedAtUtc = _now,
        LastUsedAtUtc = null,
        ExpiresAtUtc = expires,
    };
}
