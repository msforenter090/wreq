using Wreq.Core.Common;

namespace Wreq.Core.Users;

/// <summary>Looks after the users. Only the commands use it for now: there are no roles yet that say who may.</summary>
public interface IUserService
{
    Task<Result<UserReference>> AddAsync(NewUser user, CancellationToken ct = default);

    /// <summary>Gives the user a new password, for example a forgotten one, and ends all their sign-ins.</summary>
    Task<Result<UserReference>> SetPasswordAsync(string email, string password, CancellationToken ct = default);

    /// <summary>An inactive user cannot sign in. Their sign-ins and the tokens of their agents are gone, also when they are active again.</summary>
    Task<Result<UserReference>> SetActiveAsync(string email, bool active, CancellationToken ct = default);

    /// <summary>Whether there is anyone who can sign in.</summary>
    Task<bool> AnyAsync(CancellationToken ct = default);
}
