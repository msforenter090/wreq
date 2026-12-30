using Wreq.Core.Common;

namespace Wreq.Core.Users;

public sealed class AccountService(
    IUserRepository users,
    ITokenRepository tokens,
    IPasswordHasher passwords,
    SignInAttempts attempts,
    TimeProvider clock) : IAccountService
{
    public const int DefaultAgentTokenDays = 90;

    public const int MaxAgentTokenDays = 365;

    private const int MaxTokenNameLength = 100;

    /// <summary>How long a sign-in lasts after its last use.</summary>
    public static readonly TimeSpan SignInLasts = TimeSpan.FromDays(14);

    /// <summary>A token's last use is written at most this often, so that reading does not write to the database every time.</summary>
    public static readonly TimeSpan UseIsRecordedEvery = TimeSpan.FromMinutes(5);

    public async Task<Result<SignIn>> SignInAsync(string? email, string? password, CancellationToken ct = default)
    {
        var address = UserRules.Normalize(email);
        var errors = new List<ValidationError>();
        UserRules.CheckName(address, "email", UserRules.MaxEmailLength, errors);
        UserRules.CheckGivenPassword(password, "password", errors);
        if (errors.Count > 0)
        {
            return Error.Validation("signIn.invalid", "Give an email address and a password.", errors);
        }

        if (!attempts.TryStart(address))
        {
            return TooManyAttempts;
        }

        var user = await users.FindByEmailAsync(address, ct);
        if (user is null)
        {
            // Takes as long as checking a password, so the time of the answer does not tell that there is no such user.
            passwords.Hash(password!);
            return WrongEmailOrPassword;
        }

        if (!passwords.Verify(user.PasswordHash, password!) || !user.IsActive)
        {
            return WrongEmailOrPassword;
        }

        attempts.Succeeded(address);
        var secret = TokenSecret.New();
        var now = clock.UtcNowMilliseconds();
        var token = new StoredToken(Guid.NewGuid(), user.Id, TokenKind.SignIn, null, TokenSecret.Hash(secret), now, now, now + SignInLasts);
        return await tokens.TryAddSignInAsync(token, user.PasswordHash, ct)
            ? new SignIn(secret, token.ExpiresAtUtc, user.Reference)
            : WrongEmailOrPassword;
    }

    public Task SignOutAsync(SignedInUser user, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        return tokens.RemoveAsync(user.User.Id, user.Kind, user.TokenId, ct);
    }

    public async Task<SignedInUser?> AuthenticateAsync(string token, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(token);

        var now = clock.UtcNowMilliseconds();
        if (await tokens.FindAsync(TokenSecret.Hash(token), ct) is not var (stored, user) || !user.IsActive || stored.ExpiresAtUtc <= now)
        {
            return null;
        }

        if (stored.LastUsedAtUtc is not { } last || now - last >= UseIsRecordedEvery)
        {
            await tokens.SetUsedAsync(stored.Id, now, stored.Kind == TokenKind.SignIn ? now + SignInLasts : stored.ExpiresAtUtc, ct);
        }

        return new SignedInUser(user.Reference, stored.Id, stored.Kind);
    }

    public async Task<Account> GetAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await FindAsync(userId, ct);
        return new Account(user.Id, user.Name, user.Email);
    }

    public async Task<Result<bool>> ChangePasswordAsync(
        Guid userId, string? currentPassword, string? newPassword, CancellationToken ct = default)
    {
        var errors = new List<ValidationError>();
        UserRules.CheckGivenPassword(currentPassword, "currentPassword", errors);
        UserRules.CheckNewPassword(newPassword, "newPassword", errors);
        if (errors.Count > 0)
        {
            return InvalidPassword(errors);
        }

        // Counted like signing in: otherwise someone at an open browser could guess the password here.
        var user = await FindAsync(userId, ct);
        if (!attempts.TryStart(user.Email))
        {
            return TooManyAttempts;
        }

        if (!passwords.Verify(user.PasswordHash, currentPassword!))
        {
            return InvalidPassword([new("currentPassword", "This is not your current password.")]);
        }

        attempts.Succeeded(user.Email);
        await users.SetPasswordAsync(userId, passwords.Hash(newPassword!), ct);
        return true;
    }

    public async Task<IReadOnlyList<AgentToken>> ListAgentTokensAsync(Guid userId, CancellationToken ct = default) =>
        [.. (await tokens.ListAsync(userId, TokenKind.Agent, ct)).Select(ToAgentToken)];

    public async Task<Result<NewAgentToken>> CreateAgentTokenAsync(Guid userId, string? name, int? days, CancellationToken ct = default)
    {
        var trimmed = (name ?? "").Trim();
        var errors = new List<ValidationError>();
        UserRules.CheckName(trimmed, "name", MaxTokenNameLength, errors);
        var lasts = days ?? DefaultAgentTokenDays;
        if (lasts is < 1 or > MaxAgentTokenDays)
        {
            errors.Add(new("days", $"Must be 1 to {MaxAgentTokenDays}."));
        }

        if (errors.Count > 0)
        {
            return Error.Validation("token.invalid", "The token is not valid.", errors);
        }

        var secret = TokenSecret.New();
        var now = clock.UtcNowMilliseconds();
        var token = new StoredToken(Guid.NewGuid(), userId, TokenKind.Agent, trimmed, TokenSecret.Hash(secret), now, null, now.AddDays(lasts));
        await tokens.AddAgentTokenAsync(token, ct);
        return new NewAgentToken(ToAgentToken(token), secret);
    }

    public async Task<Result<bool>> WithdrawAgentTokenAsync(Guid userId, Guid id, CancellationToken ct = default) =>
        await tokens.RemoveAsync(userId, TokenKind.Agent, id, ct)
            ? true
            : Error.NotFound("token.notFound", $"You have no token {id}.");

    private static Error WrongEmailOrPassword => Error.Unauthorized("signIn.failed", "The email address or the password is not right.");

    private static Error TooManyAttempts => Error.TooManyRequests(
        "signIn.tooManyAttempts", "There were too many wrong passwords. Wait a minute, then try again.");

    private static Error InvalidPassword(List<ValidationError> errors) =>
        Error.Validation("password.invalid", "The password was not changed.", errors);

    private static AgentToken ToAgentToken(StoredToken t) => new(t.Id, t.Name!, t.CreatedAtUtc, t.LastUsedAtUtc, t.ExpiresAtUtc);

    // Only called for the user of a valid token, and users are never deleted.
    private async Task<StoredUser> FindAsync(Guid id, CancellationToken ct) =>
        await users.FindAsync(id, ct) ?? throw new InvalidOperationException($"User {id} does not exist.");
}
