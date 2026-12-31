using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Wreq.Core.Users;

namespace Wreq.Infrastructure.Users;

public sealed class UserRepository(WreqDbContext db) : IUserRepository
{
    private const int UniqueConstraint = 2067; // SQLITE_CONSTRAINT_UNIQUE

    public Task<User?> FindByEmailAsync(string emailKey, CancellationToken ct) =>
        db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.EmailKey == emailKey, ct);

    public async Task<bool> AddAsync(User user, CancellationToken ct)
    {
        db.Users.Add(user);
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException e) when (
            e.InnerException is SqliteException { SqliteExtendedErrorCode: UniqueConstraint } inner
            && inner.Message.Contains($"{nameof(db.Users)}.{nameof(User.EmailKey)}"))
        {
            return false;
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    public async Task<bool> SetPasswordAsync(
        int userId, string newHash, string? replacedHash, int? keptTokenId, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var changed = await db.Users
            .Where(u => u.Id == userId && (replacedHash == null || u.PasswordHash == replacedHash))
            .ExecuteUpdateAsync(user => user.SetProperty(u => u.PasswordHash, newHash), ct);
        if (changed == 0)
        {
            return false;
        }

        await SignInsOf(userId).Where(t => keptTokenId == null || t.Id != keptTokenId).ExecuteDeleteAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    public async Task SetActiveAsync(int userId, bool isActive, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Users
            .Where(u => u.Id == userId)
            .ExecuteUpdateAsync(user => user.SetProperty(u => u.IsActive, isActive), ct);
        if (!isActive)
        {
            // The tokens for agents stay, but do nothing while the user is inactive.
            await SignInsOf(userId).ExecuteDeleteAsync(ct);
        }

        await transaction.CommitAsync(ct);
    }

    private IQueryable<AccessToken> SignInsOf(int userId) =>
        db.AccessTokens.Where(t => t.UserId == userId && t.Kind == TokenKind.SignIn);
}
