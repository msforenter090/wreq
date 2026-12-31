using Wreq.Core.Users;

namespace Wreq.Core.Tests.Users;

internal static class TestUsers
{
    public static readonly DateTime Now = new(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    public static User User(bool isActive = true) => new()
    {
        Id = 7,
        PublicId = Guid.NewGuid(),
        Name = "Ana",
        Email = "Ana@example.org",
        EmailKey = "ana@example.org",
        PasswordHash = "hash",
        IsActive = isActive,
        CreatedAtUtc = Now,
    };

    public static Caller Caller(TokenKind kind = TokenKind.SignIn, DateTime? lastUsed = null, DateTime? expires = null) => new(
        User(),
        new AccessToken
        {
            Id = 3,
            PublicId = Guid.NewGuid(),
            UserId = 7,
            Kind = kind,
            Name = kind == TokenKind.Agent ? "Claude Code" : null,
            SecretHash = "secret",
            CreatedAtUtc = Now,
            LastUsedAtUtc = lastUsed,
            ExpiresAtUtc = expires ?? Now.AddDays(14),
        });
}
