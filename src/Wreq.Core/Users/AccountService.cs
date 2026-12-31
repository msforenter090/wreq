namespace Wreq.Core.Users;

/// <param name="Secret">The token itself. This is the only moment at which it is known.</param>
public sealed record NewAgentToken(string Secret, AccessToken Token);

/// <summary>What users do with their own account.</summary>
public interface IAccountService
{
    Task<Result> ChangePasswordAsync(Caller caller, string? currentPassword, string? newPassword, CancellationToken ct);

    Task<IReadOnlyList<AccessToken>> ListTokensAsync(Caller caller, CancellationToken ct);

    Task<Result<NewAgentToken>> CreateTokenAsync(Caller caller, string? name, int? days, CancellationToken ct);

    Task<Result> WithdrawTokenAsync(Caller caller, string id, CancellationToken ct);
}

public sealed class AccountService(
    IUserRepository users,
    IAccessTokenRepository tokens,
    IPasswordHasher hasher,
    SignInThrottle throttle,
    TimeProvider time) : IAccountService
{
    public const int DefaultTokenDays = 90;
    public const int MaxTokenDays = 365;

    public async Task<Result> ChangePasswordAsync(
        Caller caller, string? currentPassword, string? newPassword, CancellationToken ct)
    {
        var problems = new Problems();
        if (string.IsNullOrEmpty(currentPassword))
        {
            problems.Add("currentPassword", "Required.");
        }

        problems.CheckNew("newPassword", newPassword);
        if (problems.Any)
        {
            return Invalid(problems);
        }

        // Without a limit here, a computer that was left open could be used to try out passwords.
        if (!throttle.TryBegin(caller.User.EmailKey))
        {
            return SignInService.TooManyAttempts;
        }

        if (currentPassword!.Length > PasswordRules.MaxLength || !hasher.Verify(caller.User.PasswordHash, currentPassword))
        {
            return WrongPassword();
        }

        throttle.Succeeded(caller.User.EmailKey);
        var stored = await users.SetPasswordAsync(
            caller.User.Id, hasher.Hash(newPassword!), caller.User.PasswordHash, caller.Token.Id, ct);

        // When nothing was stored, the password was changed at the same moment, so the one that was typed is no longer right.
        return stored ? Result.Success : WrongPassword();

        static Error WrongPassword()
        {
            var problems = new Problems();
            problems.Add("currentPassword", "This is not the current password.");
            return Invalid(problems);
        }

        static Error Invalid(Problems problems) => problems.ToError("password.invalid", "The password was not changed.");
    }

    public Task<IReadOnlyList<AccessToken>> ListTokensAsync(Caller caller, CancellationToken ct) =>
        tokens.ListForAgentsAsync(caller.User.Id, ct);

    public async Task<Result<NewAgentToken>> CreateTokenAsync(Caller caller, string? name, int? days, CancellationToken ct)
    {
        var problems = new Problems();
        problems.CheckLine("name", name, AccessToken.MaxNameLength);
        if (days is < 1 or > MaxTokenDays)
        {
            problems.Add("days", $"From 1 to {MaxTokenDays}.");
        }

        if (problems.Any)
        {
            return problems.ToError("token.invalid", "The token was not created.");
        }

        var now = time.UtcNow();
        var secret = AccessToken.CreateSecret();
        var token = new AccessToken
        {
            PublicId = Guid.NewGuid(),
            UserId = caller.User.Id,
            Kind = TokenKind.Agent,
            Name = name!.Trim(),
            SecretHash = AccessToken.HashSecret(secret),
            CreatedAtUtc = now,
            LastUsedAtUtc = null,
            ExpiresAtUtc = now.AddDays(days ?? DefaultTokenDays),
        };
        await tokens.AddForAgentAsync(token, ct);
        return new NewAgentToken(secret, token);
    }

    public async Task<Result> WithdrawTokenAsync(Caller caller, string id, CancellationToken ct) =>
        Guid.TryParse(id, out var publicId) && await tokens.WithdrawForAgentAsync(caller.User.Id, publicId, ct)
            ? Result.Success
            : new Error(ErrorKind.NotFound, "token.notFound", $"You have no token with the id '{id}'.");
}
