namespace Wreq.Core.Users;

/// <summary>What whoever runs wreq does with the users, by commands.</summary>
public interface IUserService
{
    /// <summary>Checks everything about a new user but the password, so that nobody types one for nothing.</summary>
    Task<Result> CheckNewAsync(string? email, string? name, CancellationToken ct);

    Task<Result<User>> AddAsync(string? email, string? name, string? password, CancellationToken ct);

    Task<Result<User>> FindAsync(string? email, CancellationToken ct);

    Task<Result<User>> SetPasswordAsync(string? email, string? password, CancellationToken ct);

    Task<Result<User>> SetActiveAsync(string? email, bool isActive, CancellationToken ct);
}

public sealed class UserService(IUserRepository users, IPasswordHasher hasher, TimeProvider time) : IUserService
{
    public async Task<Result> CheckNewAsync(string? email, string? name, CancellationToken ct)
    {
        var problems = CheckEmailAndName(email, name);
        if (problems.Any)
        {
            return Invalid(problems);
        }

        return await users.FindByEmailAsync(User.ToEmailKey(email!), ct) is null ? Result.Success : EmailTaken(email!);
    }

    public async Task<Result<User>> AddAsync(string? email, string? name, string? password, CancellationToken ct)
    {
        var problems = CheckEmailAndName(email, name);
        problems.CheckNew("password", password);
        if (problems.Any)
        {
            return Invalid(problems);
        }

        var user = new User
        {
            PublicId = Guid.NewGuid(),
            Name = name!.Trim(),
            Email = email!.Trim(),
            EmailKey = User.ToEmailKey(email),
            PasswordHash = hasher.Hash(password!),
            IsActive = true,
            CreatedAtUtc = time.UtcNow(),
        };
        return await users.AddAsync(user, ct) ? user : EmailTaken(email);
    }

    public async Task<Result<User>> FindAsync(string? email, CancellationToken ct) =>
        await users.FindByEmailAsync(User.ToEmailKey(email ?? ""), ct) is { } user
            ? user
            : new Error(ErrorKind.NotFound, "user.notFound", $"There is no user with the email address '{email}'.");

    public async Task<Result<User>> SetPasswordAsync(string? email, string? password, CancellationToken ct)
    {
        var user = await FindAsync(email, ct);
        if (!user.IsSuccess)
        {
            return user;
        }

        var problems = new Problems();
        problems.CheckNew("password", password);
        if (problems.Any)
        {
            return Invalid(problems);
        }

        await users.SetPasswordAsync(user.Value.Id, hasher.Hash(password!), replacedHash: null, keptTokenId: null, ct);
        return user;
    }

    public async Task<Result<User>> SetActiveAsync(string? email, bool isActive, CancellationToken ct)
    {
        var user = await FindAsync(email, ct);
        if (user.IsSuccess)
        {
            await users.SetActiveAsync(user.Value.Id, isActive, ct);
        }

        return user;
    }

    private static Problems CheckEmailAndName(string? email, string? name)
    {
        var problems = new Problems();
        problems.CheckLine("email", email, User.MaxEmailLength);
        if (!string.IsNullOrWhiteSpace(email) && !LooksLikeEmail(email.Trim()))
        {
            problems.Add("email", "This is no email address.");
        }

        problems.CheckLine("name", name, User.MaxNameLength);
        return problems;
    }

    // Only catches slips, such as name and address in the wrong order. Whether an address exists cannot be seen from its text.
    private static bool LooksLikeEmail(string email) =>
        email.Split('@') is [{ Length: > 0 }, { Length: > 0 }] && !email.Any(char.IsWhiteSpace);

    private static Error Invalid(Problems problems) => problems.ToError("user.invalid", "The user is not valid.");

    private static Error EmailTaken(string email) =>
        new(ErrorKind.Conflict, "user.emailTaken", $"There is already a user with the email address '{email.Trim()}'.");
}
