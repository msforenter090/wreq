namespace Wreq.Core.Users;

/// <summary>Data provider for users who can sign in. It never returns <see cref="SeedUser"/>.</summary>
public interface IUserRepository
{
    /// <returns>False when another user has the email address.</returns>
    Task<bool> TryAddAsync(StoredUser user, CancellationToken ct = default);

    Task<StoredUser?> FindAsync(Guid id, CancellationToken ct = default);

    /// <param name="email">Normalised, see <see cref="UserRules.Normalize"/>.</param>
    Task<StoredUser?> FindByEmailAsync(string email, CancellationToken ct = default);

    Task<bool> AnyAsync(CancellationToken ct = default);

    /// <summary>Stores the hash of a new password and ends all sign-ins of the user, in one transaction.</summary>
    Task SetPasswordAsync(Guid id, string passwordHash, CancellationToken ct = default);

    /// <summary>Making a user inactive also deletes all their tokens, in one transaction.</summary>
    Task SetActiveAsync(Guid id, bool active, CancellationToken ct = default);
}
