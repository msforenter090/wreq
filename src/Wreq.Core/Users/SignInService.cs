namespace Wreq.Core.Users;

/// <param name="Secret">The token itself. This is the only moment at which it is known.</param>
public sealed record NewSignIn(string Secret, DateTime ExpiresAtUtc, User User);

public interface ISignInService
{
    Task<Result<NewSignIn>> SignInAsync(string? email, string? password, CancellationToken ct);

    Task SignOutAsync(Caller caller, CancellationToken ct);

    /// <summary>Finds out who sends a request with this token. Null when the token is not, or no longer, valid.</summary>
    Task<Caller?> AuthenticateAsync(string secret, CancellationToken ct);
}

public sealed class SignInService(
    IUserRepository users,
    IAccessTokenRepository tokens,
    IPasswordHasher hasher,
    SignInThrottle throttle,
    TimeProvider time) : ISignInService
{
    /// <summary>A sign-in ends when it was not used for this long.</summary>
    public static readonly TimeSpan SignInLifetime = TimeSpan.FromDays(14);

    /// <summary>A use is only written down when the last one is this long ago, so that not every read writes to the database.</summary>
    public static readonly TimeSpan UsePrecision = TimeSpan.FromMinutes(1);

    public static readonly Error TooManyAttempts = new(
        ErrorKind.TooManyAttempts,
        "signIn.tooManyAttempts",
        "Too many wrong passwords. Wait a minute, then try again.");

    // One answer for a wrong password, an unknown address and an inactive user, so that nobody can find out who has a user.
    private static readonly Error _failed = new(
        ErrorKind.NotSignedIn,
        "signIn.failed",
        "The email address or the password is not right.");

    public async Task<Result<NewSignIn>> SignInAsync(string? email, string? password, CancellationToken ct)
    {
        var problems = new Problems();
        problems.CheckLine("email", email, User.MaxEmailLength);
        if (string.IsNullOrEmpty(password))
        {
            problems.Add("password", "Required.");
        }
        else if (password.Length > PasswordRules.MaxLength)
        {
            problems.Add("password", $"At most {PasswordRules.MaxLength} characters.");
        }

        if (problems.Any)
        {
            return problems.ToError("signIn.invalid", "The sign-in is not complete.");
        }

        var emailKey = User.ToEmailKey(email!);
        if (!throttle.TryBegin(emailKey))
        {
            return TooManyAttempts;
        }

        var user = await users.FindByEmailAsync(emailKey, ct);
        if (!hasher.Verify(user?.PasswordHash, password!) || user is not { IsActive: true })
        {
            return _failed;
        }

        var now = time.UtcNow();
        var secret = AccessToken.CreateSecret();
        var token = new AccessToken
        {
            PublicId = Guid.NewGuid(),
            UserId = user.Id,
            Kind = TokenKind.SignIn,
            Name = null,
            SecretHash = AccessToken.HashSecret(secret),
            CreatedAtUtc = now,
            LastUsedAtUtc = now,
            ExpiresAtUtc = now + SignInLifetime,
        };
        if (!await tokens.AddSignInAsync(token, user.PasswordHash, ct))
        {
            return _failed;
        }

        throttle.Succeeded(emailKey);
        return new NewSignIn(secret, token.ExpiresAtUtc, user);
    }

    public Task SignOutAsync(Caller caller, CancellationToken ct) => tokens.EndSignInAsync(caller.Token.Id, ct);

    public async Task<Caller?> AuthenticateAsync(string secret, CancellationToken ct)
    {
        var now = time.UtcNow();
        var caller = await tokens.FindValidAsync(AccessToken.HashSecret(secret), now, ct);
        if (caller is null)
        {
            return null;
        }

        if (caller.Token.LastUsedAtUtc is not { } lastUsed || now - lastUsed >= UsePrecision)
        {
            // Using a sign-in makes it last longer. The token of an agent ends on its day, however much it is used.
            var expires = caller.IsAgent ? caller.Token.ExpiresAtUtc : now + SignInLifetime;
            await tokens.RecordUseAsync(caller.Token.Id, now, expires, ct);
        }

        return caller;
    }
}
