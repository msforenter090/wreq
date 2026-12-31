namespace Wreq.Core.Users;

public interface IAccessTokenRepository
{
    /// <summary>Finds a token that has not ended, of a user who is active.</summary>
    Task<Caller?> FindValidAsync(string secretHash, DateTime nowUtc, CancellationToken ct);

    Task RecordUseAsync(int tokenId, DateTime lastUsedAtUtc, DateTime expiresAtUtc, CancellationToken ct);

    /// <summary>Stores a new sign-in, unless the user was made inactive or got another password in the meantime.</summary>
    /// <returns>False when nothing was stored.</returns>
    Task<bool> AddSignInAsync(AccessToken token, string checkedPasswordHash, CancellationToken ct);

    Task AddForAgentAsync(AccessToken token, CancellationToken ct);

    /// <summary>The tokens a user has made for agents, also those that have ended, oldest first.</summary>
    Task<IReadOnlyList<AccessToken>> ListForAgentsAsync(int userId, CancellationToken ct);

    Task EndSignInAsync(int tokenId, CancellationToken ct);

    /// <returns>False when the user has no such token for an agent.</returns>
    Task<bool> WithdrawForAgentAsync(int userId, Guid publicId, CancellationToken ct);
}
