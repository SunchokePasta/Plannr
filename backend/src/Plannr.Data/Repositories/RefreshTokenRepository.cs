using Microsoft.EntityFrameworkCore;
using Plannr.Data.Entities;

namespace Plannr.Data.Repositories;

internal sealed class RefreshTokenRepository(PlannrDbContext db) : IRefreshTokenRepository
{
    private readonly PlannrDbContext _db = db;

    public async Task AddRefreshTokenAsync(string userId, string tokenHash, DateTimeOffset createdAt, DateTimeOffset expiresAt, CancellationToken cancellationToken = default)
    {
        _db.Set<RefreshToken>().Add(new RefreshToken { UserId = userId, TokenHash = tokenHash, CreatedAt = createdAt, ExpiresAt = expiresAt });
        await _db.SaveChangesAsync(cancellationToken);
    }

    public Task<RefreshToken?> GetRefreshTokenAsync(string tokenHash, CancellationToken cancellationToken = default) =>
        _db.Set<RefreshToken>().AsNoTracking().SingleOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);

    public async Task<bool> DeleteRefreshTokenAsync(long refreshTokenId, CancellationToken cancellationToken = default) =>
        await _db.Set<RefreshToken>().Where(t => t.Id == refreshTokenId).ExecuteDeleteAsync(cancellationToken) == 1;

    public Task DeleteUserExpiredRefreshTokensAsync(string userId, DateTimeOffset now, CancellationToken cancellationToken = default) =>
        _db.Set<RefreshToken>().Where(t => t.UserId == userId && t.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken);
}
