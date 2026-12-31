using Wreq.Core.Users;

namespace Wreq.Core.Seeding;

/// <summary>The user that everything from a file is recorded under. It is made when it is needed for the first time.</summary>
public sealed class SeedAuthor(IUserRepository users, TimeProvider time)
{
    public const string Name = "Seed files";

    /// <summary>
    /// In upper case, and so different from every key that <see cref="User.ToEmailKey"/> gives. Nobody can sign in with it, and no
    /// command finds it.
    /// </summary>
    public const string Key = "SEED FILES";

    public async Task<User> GetAsync(CancellationToken ct)
    {
        if (await users.FindByEmailAsync(Key, ct) is { } known)
        {
            return known;
        }

        var added = new User
        {
            PublicId = Guid.NewGuid(),
            Name = Name,
            Email = "",
            EmailKey = Key,
            PasswordHash = "",
            IsActive = false,
            CreatedAtUtc = time.UtcNow(),
        };

        // When another command has made it at the same moment, that one counts.
        return await users.AddAsync(added, ct) ? added : (await users.FindByEmailAsync(Key, ct))!;
    }
}
