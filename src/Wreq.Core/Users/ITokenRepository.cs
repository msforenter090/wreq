namespace Wreq.Core.Users;

/// <summary>Data provider for the tokens users sign in with and give to AI agents.</summary>
public interface ITokenRepository
{
    /// <summary>Stores a sign-in, and deletes those of the same user that have ended.</summary>
    /// <param name="passwordHash">The hash the password was checked against.</param>
    /// <returns>False, with nothing stored, when the user has another password by now or is no longer active.</returns>
    Task<bool> TryAddSignInAsync(StoredToken token, string passwordHash, CancellationToken ct = default);

    Task AddAgentTokenAsync(StoredToken token, CancellationToken ct = default);

    /// <summary>The token with this hash and its user, also when it has ended or the user is not active.</summary>
    Task<(StoredToken Token, StoredUser User)?> FindAsync(string hash, CancellationToken ct = default);

    Task SetUsedAsync(Guid id, DateTime usedAtUtc, DateTime expiresAtUtc, CancellationToken ct = default);

    /// <summary>The tokens of the user, oldest first.</summary>
    Task<IReadOnlyList<StoredToken>> ListAsync(Guid userId, TokenKind kind, CancellationToken ct = default);

    /// <returns>False when the user has no such token.</returns>
    Task<bool> RemoveAsync(Guid userId, TokenKind kind, Guid id, CancellationToken ct = default);
}
