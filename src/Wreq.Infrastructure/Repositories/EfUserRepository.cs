using Microsoft.EntityFrameworkCore;
using Wreq.Core.Users;
using Wreq.Infrastructure.Persistence;

namespace Wreq.Infrastructure.Repositories;

internal sealed class EfUserRepository(WreqDbContext db) : IUserRepository
{
    // The built-in user has neither an email address nor a password.
    private IQueryable<UserRecord> Users => db.Users.AsNoTracking().Where(u => u.Email != null);

    public async Task<bool> TryAddAsync(StoredUser user, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        // SQLite takes the write lock when the transaction starts, so nobody can take the address between the check and the write.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (await db.Users.AnyAsync(u => u.Email == user.Email, ct))
        {
            return false;
        }

        db.Users.Add(new UserRecord
        {
            PublicId = user.Id,
            Name = user.Name,
            Email = user.Email,
            PasswordHash = user.PasswordHash,
            IsActive = user.IsActive,
            CreatedAtUtc = user.CreatedAtUtc,
        });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    public async Task<StoredUser?> FindAsync(Guid id, CancellationToken ct = default) =>
        await Users.Where(u => u.PublicId == id).SingleOrDefaultAsync(ct) is { } user ? ToModel(user) : null;

    public async Task<StoredUser?> FindByEmailAsync(string email, CancellationToken ct = default) =>
        await Users.Where(u => u.Email == email).SingleOrDefaultAsync(ct) is { } user ? ToModel(user) : null;

    public Task<bool> AnyAsync(CancellationToken ct = default) => Users.AnyAsync(ct);

    public async Task SetPasswordAsync(Guid id, string passwordHash, CancellationToken ct = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Users.Where(u => u.PublicId == id).ExecuteUpdateAsync(s => s.SetProperty(u => u.PasswordHash, passwordHash), ct);
        await db.AccessTokens.Where(t => t.User.PublicId == id && t.Kind == TokenKind.SignIn).ExecuteDeleteAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task SetActiveAsync(Guid id, bool active, CancellationToken ct = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Users.Where(u => u.PublicId == id).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, active), ct);
        if (!active)
        {
            await db.AccessTokens.Where(t => t.User.PublicId == id).ExecuteDeleteAsync(ct);
        }

        await transaction.CommitAsync(ct);
    }

    internal static StoredUser ToModel(UserRecord u) => new(u.PublicId, u.Name, u.Email!, u.PasswordHash!, u.IsActive, u.CreatedAtUtc);
}
