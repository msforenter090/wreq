using Microsoft.EntityFrameworkCore;
using Wreq.Core.Users;

namespace Wreq.Infrastructure.Users;

public sealed class AccessTokenRepository(WreqDbContext db) : IAccessTokenRepository
{
    public async Task<Caller?> FindValidAsync(string secretHash, DateTime nowUtc, CancellationToken ct)
    {
        var found = await (
            from token in db.AccessTokens.AsNoTracking()
            join user in db.Users.AsNoTracking() on token.UserId equals user.Id
            where token.SecretHash == secretHash && token.ExpiresAtUtc > nowUtc && user.IsActive
            select new { token, user }).SingleOrDefaultAsync(ct);
        return found is null ? null : new Caller(found.user, found.token);
    }

    public Task RecordUseAsync(int tokenId, DateTime lastUsedAtUtc, DateTime expiresAtUtc, CancellationToken ct) =>
        db.AccessTokens
            .Where(t => t.Id == tokenId)
            .ExecuteUpdateAsync(
                token => token
                    .SetProperty(t => t.LastUsedAtUtc, lastUsedAtUtc)
                    .SetProperty(t => t.ExpiresAtUtc, expiresAtUtc),
                ct);

    public async Task<bool> AddSignInAsync(AccessToken token, string checkedPasswordHash, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var stillFits = await db.Users.AnyAsync(
            u => u.Id == token.UserId && u.IsActive && u.PasswordHash == checkedPasswordHash, ct);
        if (!stillFits)
        {
            return false;
        }

        await db.AccessTokens
            .Where(t => t.UserId == token.UserId && t.Kind == TokenKind.SignIn && t.ExpiresAtUtc <= token.CreatedAtUtc)
            .ExecuteDeleteAsync(ct);
        await AddAsync(token, ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    public Task AddForAgentAsync(AccessToken token, CancellationToken ct) => AddAsync(token, ct);

    public async Task<IReadOnlyList<AccessToken>> ListForAgentsAsync(int userId, CancellationToken ct) =>
        await db.AccessTokens.AsNoTracking()
            .Where(t => t.UserId == userId && t.Kind == TokenKind.Agent)
            .OrderBy(t => t.Id)
            .ToListAsync(ct);

    public Task EndSignInAsync(int tokenId, CancellationToken ct) =>
        db.AccessTokens.Where(t => t.Id == tokenId && t.Kind == TokenKind.SignIn).ExecuteDeleteAsync(ct);

    public async Task<bool> WithdrawForAgentAsync(int userId, Guid publicId, CancellationToken ct) =>
        await db.AccessTokens
            .Where(t => t.UserId == userId && t.PublicId == publicId && t.Kind == TokenKind.Agent)
            .ExecuteDeleteAsync(ct) > 0;

    private async Task AddAsync(AccessToken token, CancellationToken ct)
    {
        db.AccessTokens.Add(token);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
    }
}
