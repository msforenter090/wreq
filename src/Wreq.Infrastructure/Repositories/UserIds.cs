using Microsoft.EntityFrameworkCore;
using Wreq.Core.Users;
using Wreq.Infrastructure.Persistence;

namespace Wreq.Infrastructure.Repositories;

/// <summary>From the public ids of users, the only ones Core knows, to the ids that rows refer to.</summary>
internal static class UserIds
{
    public static async Task<int> UserIdAsync(this WreqDbContext db, UserReference user, CancellationToken ct) =>
        await db.Users.Where(u => u.PublicId == user.Id).Select(u => (int?)u.Id).SingleOrDefaultAsync(ct)
            ?? throw new InvalidOperationException($"User {user.Id} does not exist.");

    public static async Task<Dictionary<Guid, int>> UserIdsAsync(this WreqDbContext db, IEnumerable<UserReference> users, CancellationToken ct)
    {
        var wanted = users.Select(u => u.Id).Distinct().ToList();
        var ids = await db.Users.Where(u => wanted.Contains(u.PublicId)).ToDictionaryAsync(u => u.PublicId, u => u.Id, ct);
        return ids.Count == wanted.Count
            ? ids
            : throw new InvalidOperationException($"User {wanted.First(w => !ids.ContainsKey(w))} does not exist.");
    }
}
