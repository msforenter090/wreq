using Microsoft.EntityFrameworkCore;
using Wreq.Core.Users;
using Wreq.Infrastructure.Persistence;

namespace Wreq.Infrastructure.Repositories;

internal sealed class EfTokenRepository(WreqDbContext db) : ITokenRepository
{
    public async Task<bool> TryAddSignInAsync(StoredToken token, string passwordHash, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(token);

        // SQLite takes the write lock when the transaction starts. A password that is changed while someone signs in with
        // the old one is therefore either seen here, or its change deletes this sign-in.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var userId = await db.Users.Where(u => u.PublicId == token.UserId && u.PasswordHash == passwordHash && u.IsActive)
            .Select(u => (int?)u.Id).SingleOrDefaultAsync(ct);
        if (userId is null)
        {
            return false;
        }

        await db.AccessTokens
            .Where(t => t.UserId == userId && t.Kind == TokenKind.SignIn && t.ExpiresAtUtc <= token.CreatedAtUtc)
            .ExecuteDeleteAsync(ct);
        await AddAsync(token, userId.Value, ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    public async Task AddAgentTokenAsync(StoredToken token, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(token);
        await AddAsync(token, await db.Users.Where(u => u.PublicId == token.UserId).Select(u => u.Id).SingleAsync(ct), ct);
    }

    public async Task<(StoredToken Token, StoredUser User)?> FindAsync(string hash, CancellationToken ct = default)
    {
        var record = await db.AccessTokens.AsNoTracking().Include(t => t.User).SingleOrDefaultAsync(t => t.Hash == hash, ct);
        return record is null ? null : (ToModel(record, record.User.PublicId), EfUserRepository.ToModel(record.User));
    }

    public Task SetUsedAsync(Guid id, DateTime usedAtUtc, DateTime expiresAtUtc, CancellationToken ct = default) =>
        db.AccessTokens.Where(t => t.PublicId == id)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.LastUsedAtUtc, usedAtUtc).SetProperty(t => t.ExpiresAtUtc, expiresAtUtc), ct);

    public async Task<IReadOnlyList<StoredToken>> ListAsync(Guid userId, TokenKind kind, CancellationToken ct = default) =>
        [.. (await db.AccessTokens.AsNoTracking()
            .Where(t => t.User.PublicId == userId && t.Kind == kind)
            .OrderBy(t => t.CreatedAtUtc).ThenBy(t => t.Id)
            .ToListAsync(ct)).Select(t => ToModel(t, userId))];

    public async Task<bool> RemoveAsync(Guid userId, TokenKind kind, Guid id, CancellationToken ct = default) =>
        await db.AccessTokens.Where(t => t.PublicId == id && t.User.PublicId == userId && t.Kind == kind).ExecuteDeleteAsync(ct) > 0;

    private async Task AddAsync(StoredToken token, int userId, CancellationToken ct)
    {
        db.AccessTokens.Add(new AccessTokenRecord
        {
            PublicId = token.Id,
            UserId = userId,
            Kind = token.Kind,
            Name = token.Name,
            Hash = token.Hash,
            CreatedAtUtc = token.CreatedAtUtc,
            LastUsedAtUtc = token.LastUsedAtUtc,
            ExpiresAtUtc = token.ExpiresAtUtc,
        });
        await db.SaveChangesAsync(ct);
    }

    private static StoredToken ToModel(AccessTokenRecord t, Guid userId) =>
        new(t.PublicId, userId, t.Kind, t.Name, t.Hash, t.CreatedAtUtc, t.LastUsedAtUtc, t.ExpiresAtUtc);
}
