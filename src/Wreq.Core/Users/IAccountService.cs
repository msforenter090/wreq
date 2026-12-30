using Wreq.Core.Common;

namespace Wreq.Core.Users;

/// <summary>Signing in and out, and what users can do about their own account.</summary>
public interface IAccountService
{
    /// <summary>A wrong password, an unknown address and an inactive user all give the same error.</summary>
    Task<Result<SignIn>> SignInAsync(string? email, string? password, CancellationToken ct = default);

    Task SignOutAsync(SignedInUser user, CancellationToken ct = default);

    /// <summary>Finds out who a token belongs to. Using a sign-in makes it last longer.</summary>
    /// <returns>Null when the token is unknown or has ended, or its user is not active.</returns>
    Task<SignedInUser?> AuthenticateAsync(string token, CancellationToken ct = default);

    Task<Account> GetAsync(Guid userId, CancellationToken ct = default);

    /// <summary>Ends all sign-ins of the user, also the one this request came with. Tokens of agents stay.</summary>
    Task<Result<bool>> ChangePasswordAsync(Guid userId, string? currentPassword, string? newPassword, CancellationToken ct = default);

    /// <summary>The tokens the user made for AI agents, oldest first, also those that have ended.</summary>
    Task<IReadOnlyList<AgentToken>> ListAgentTokensAsync(Guid userId, CancellationToken ct = default);

    /// <param name="days">How long it can be used; leave out for <see cref="AccountService.DefaultAgentTokenDays"/>.</param>
    Task<Result<NewAgentToken>> CreateAgentTokenAsync(Guid userId, string? name, int? days, CancellationToken ct = default);

    Task<Result<bool>> WithdrawAgentTokenAsync(Guid userId, Guid id, CancellationToken ct = default);
}
