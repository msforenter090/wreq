namespace Wreq.Core.Users;

/// <summary>A user as everyone who is signed in may see them. The email address is not part of it.</summary>
public sealed record UserReference(Guid Id, string Name);

/// <summary>The built-in user that made what comes from the seed files. It has no password, so nobody can sign in with it.</summary>
public static class SeedUser
{
    public static readonly UserReference Reference = new(Guid.Parse("00000000-0000-4000-8000-000000000001"), "Seed files");
}

/// <summary>A user who can sign in.</summary>
/// <param name="Email">In lower case, see <see cref="UserRules.Normalize"/>. No two users have the same one.</param>
/// <param name="IsActive">Only an active user can sign in. Users are never deleted, because old versions still name them.</param>
public sealed record StoredUser(Guid Id, string Name, string Email, string PasswordHash, bool IsActive, DateTime CreatedAtUtc)
{
    public UserReference Reference => new(Id, Name);
}

public sealed record NewUser(string Email, string Name, string Password);

public enum TokenKind
{
    /// <summary>Made by signing in. Can do everything the user can, and lasts longer each time it is used.</summary>
    SignIn,

    /// <summary>Made by a user for an AI agent. Can only read, and ends on a fixed day.</summary>
    Agent,
}

/// <summary>A token as it is stored: with the hash of its secret, never the secret itself.</summary>
/// <param name="Name">What the user calls it; null for a sign-in.</param>
/// <param name="LastUsedAtUtc">Not exact: written at most once every <see cref="AccountService.UseIsRecordedEvery"/>.</param>
public sealed record StoredToken(
    Guid Id,
    Guid UserId,
    TokenKind Kind,
    string? Name,
    string Hash,
    DateTime CreatedAtUtc,
    DateTime? LastUsedAtUtc,
    DateTime ExpiresAtUtc);

/// <summary>Who a request comes from, and with which token.</summary>
public sealed record SignedInUser(UserReference User, Guid TokenId, TokenKind Kind);

/// <param name="Token">The secret to send with every request. It cannot be read again later.</param>
public sealed record SignIn(string Token, DateTime ExpiresAtUtc, UserReference User);

/// <summary>A user as they see themselves.</summary>
public sealed record Account(Guid Id, string Name, string Email);

public sealed record AgentToken(Guid Id, string Name, DateTime CreatedAtUtc, DateTime? LastUsedAtUtc, DateTime ExpiresAtUtc);

/// <param name="Secret">Shown once: it cannot be read again later.</param>
public sealed record NewAgentToken(AgentToken Token, string Secret);
