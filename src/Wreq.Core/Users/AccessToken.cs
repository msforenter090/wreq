using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace Wreq.Core.Users;

public enum TokenKind
{
    /// <summary>Made by signing in. It can do everything, and ends when it is not used for some time.</summary>
    SignIn = 1,

    /// <summary>Made by a user for an AI agent. It can only read, and ends on a fixed day.</summary>
    Agent = 2,
}

/// <summary>Proves who sends a request. Only the hash of the secret is known here, never the secret itself.</summary>
public sealed class AccessToken
{
    public const int MaxNameLength = 100;

    /// <summary>The key in the database. It never leaves the server.</summary>
    public int Id { get; init; }

    public required Guid PublicId { get; init; }

    public required int UserId { get; init; }

    public required TokenKind Kind { get; init; }

    /// <summary>What the token of an agent is for. A sign-in has no name.</summary>
    public required string? Name { get; init; }

    public required string SecretHash { get; init; }

    public required DateTime CreatedAtUtc { get; init; }

    public required DateTime? LastUsedAtUtc { get; init; }

    public required DateTime ExpiresAtUtc { get; init; }

    /// <summary>A new secret. The beginning is always the same, so that programs that look for leaked secrets can find it.</summary>
    public static string CreateSecret() => "wreq_" + Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    /// <summary>A fast hash is enough here: unlike a password, the secret is too random to be guessed.</summary>
    public static string HashSecret(string secret) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
}

/// <summary>Who sends a request, and with which token.</summary>
public sealed record Caller(User User, AccessToken Token)
{
    public bool IsAgent => Token.Kind == TokenKind.Agent;
}
