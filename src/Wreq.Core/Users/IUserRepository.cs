namespace Wreq.Core.Users;

public interface IUserRepository
{
    Task<User?> FindByEmailAsync(string emailKey, CancellationToken ct);

    /// <returns>False when another user has the email address.</returns>
    Task<bool> AddAsync(User user, CancellationToken ct);

    /// <summary>Stores a new password and ends the sign-ins of the user, both or neither.</summary>
    /// <param name="replacedHash">When given, nothing is stored if the user has another password by now.</param>
    /// <param name="keptTokenId">A sign-in that goes on.</param>
    /// <returns>False when nothing was stored.</returns>
    Task<bool> SetPasswordAsync(int userId, string newHash, string? replacedHash, int? keptTokenId, CancellationToken ct);

    /// <summary>Makes a user active or inactive. Making them inactive ends their sign-ins.</summary>
    Task SetActiveAsync(int userId, bool isActive, CancellationToken ct);
}
