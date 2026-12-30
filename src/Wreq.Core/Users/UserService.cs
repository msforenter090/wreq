using Wreq.Core.Common;

namespace Wreq.Core.Users;

public sealed class UserService(IUserRepository users, IPasswordHasher passwords, TimeProvider clock) : IUserService
{
    public async Task<Result<UserReference>> AddAsync(NewUser user, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(user);

        var (email, name) = (UserRules.Normalize(user.Email), (user.Name ?? "").Trim());
        var errors = new List<ValidationError>();
        UserRules.CheckEmail(email, "email", errors);
        UserRules.CheckName(name, "name", UserRules.MaxNameLength, errors);
        UserRules.CheckNewPassword(user.Password, "password", errors);
        if (errors.Count > 0)
        {
            return Error.Validation("user.invalid", "The user is not valid.", errors);
        }

        var stored = new StoredUser(Guid.NewGuid(), name, email, passwords.Hash(user.Password), true, clock.UtcNowMilliseconds());
        return await users.TryAddAsync(stored, ct)
            ? stored.Reference
            : Error.Conflict("user.emailTaken", $"There is already a user with the email address {email}.");
    }

    public async Task<Result<UserReference>> SetPasswordAsync(string email, string password, CancellationToken ct = default)
    {
        var errors = new List<ValidationError>();
        UserRules.CheckNewPassword(password, "password", errors);
        if (errors.Count > 0)
        {
            return Error.Validation("user.invalid", "The password is not valid.", errors);
        }

        var user = await users.FindByEmailAsync(UserRules.Normalize(email), ct);
        if (user is null)
        {
            return UserNotFound(email);
        }

        await users.SetPasswordAsync(user.Id, passwords.Hash(password), ct);
        return user.Reference;
    }

    public async Task<Result<UserReference>> SetActiveAsync(string email, bool active, CancellationToken ct = default)
    {
        var user = await users.FindByEmailAsync(UserRules.Normalize(email), ct);
        if (user is null)
        {
            return UserNotFound(email);
        }

        await users.SetActiveAsync(user.Id, active, ct);
        return user.Reference;
    }

    public Task<bool> AnyAsync(CancellationToken ct = default) => users.AnyAsync(ct);

    private static Error UserNotFound(string email) => Error.NotFound("user.notFound", $"There is no user with the email address {email}.");
}
