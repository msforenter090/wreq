using Wreq.Core.Users;

namespace Wreq.Infrastructure.Persistence;

/// <summary>A user. Never deleted: items, versions and links refer to who made them.</summary>
public sealed class UserRecord
{
    /// <summary>The id of <see cref="SeedUser"/>, which is part of the model, so every database has it.</summary>
    public const int SeedId = 1;

    public int Id { get; set; }

    public Guid PublicId { get; set; }

    public required string Name { get; set; }

    /// <summary>In lower case. Null only for <see cref="SeedUser"/>, which cannot sign in.</summary>
    public string? Email { get; set; }

    /// <summary>Null only for <see cref="SeedUser"/>.</summary>
    public string? PasswordHash { get; set; }

    public bool IsActive { get; set; }

    public DateTime CreatedAtUtc { get; set; }
}

/// <summary>A sign-in, or a token a user made for an AI agent. Deleted when it is no longer wanted.</summary>
public sealed class AccessTokenRecord
{
    public int Id { get; set; }

    public Guid PublicId { get; set; }

    public int UserId { get; set; }

    public UserRecord User { get; set; } = null!;

    public TokenKind Kind { get; set; }

    /// <summary>What the user calls it; null for a sign-in.</summary>
    public string? Name { get; set; }

    /// <summary>SHA-256 of the secret, in hexadecimal. The secret itself is not stored.</summary>
    public required string Hash { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public DateTime? LastUsedAtUtc { get; set; }

    public DateTime ExpiresAtUtc { get; set; }
}
