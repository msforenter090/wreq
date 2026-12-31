namespace Wreq.Core.Users;

public sealed class User
{
    public const int MaxNameLength = 200;
    public const int MaxEmailLength = 320;

    /// <summary>The key in the database. It never leaves the server.</summary>
    public int Id { get; init; }

    public required Guid PublicId { get; init; }

    public required string Name { get; init; }

    /// <summary>The address as it was entered. Only the user gets to see it.</summary>
    public required string Email { get; init; }

    /// <summary>The address in the form in which it is unique, see <see cref="ToEmailKey"/>.</summary>
    public required string EmailKey { get; init; }

    public required string PasswordHash { get; init; }

    public required bool IsActive { get; init; }

    public required DateTime CreatedAtUtc { get; init; }

    /// <summary>Upper and lower case make no difference in an email address.</summary>
    public static string ToEmailKey(string email) => email.Trim().ToLowerInvariant();
}
