using Microsoft.EntityFrameworkCore;
using MySqlConnector;
using Plannr.Data.Entities;
using Plannr.Data.Options;

namespace Plannr.Data.Repositories;

internal sealed class DeviceTokenRepository(PlannrDbContext db, TimeProvider time, PushOptions options) : IDeviceTokenRepository
{
    private readonly PlannrDbContext _db = db;
    private readonly TimeProvider _time = time;
    private readonly PushOptions _options = options;

    public async Task SaveDeviceTokenAsync(string userId, string token, CancellationToken cancellationToken = default)
    {
        var now = _time.GetUtcNow();

        // Most registrations are the same phone again, or the phone changing hands: one update covers both.
        var updated = await _db.DeviceTokens.Where(t => t.Token == token)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.UserId, userId).SetProperty(t => t.UpdatedAt, now), cancellationToken);
        if (updated == 0)
        {
            _db.DeviceTokens.Add(new DeviceToken { UserId = userId, Token = token, UpdatedAt = now });
            try
            {
                await _db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException exception) when (exception.InnerException is MySqlException { ErrorCode: MySqlErrorCode.DuplicateKeyEntry })
            {
                // The same token registered twice at once: the other request added it, so this one updates it.
                _db.ChangeTracker.Clear();
                await _db.DeviceTokens.Where(t => t.Token == token)
                    .ExecuteUpdateAsync(s => s.SetProperty(t => t.UserId, userId).SetProperty(t => t.UpdatedAt, now), cancellationToken);
            }
        }

        // Over the limit? The phones registered longest ago go.
        var extra = await _db.DeviceTokens.Where(t => t.UserId == userId)
            .OrderByDescending(t => t.UpdatedAt).ThenByDescending(t => t.Id)
            .Skip(_options.MaxDevicesPerUser)
            .Select(t => t.Id)
            .ToListAsync(cancellationToken);
        if (extra.Count > 0)
        {
            await _db.DeviceTokens.Where(t => extra.Contains(t.Id)).ExecuteDeleteAsync(cancellationToken);
        }
    }

    public Task DeleteUserDeviceTokenAsync(string userId, string token, CancellationToken cancellationToken = default) =>
        _db.DeviceTokens.Where(t => t.UserId == userId && t.Token == token).ExecuteDeleteAsync(cancellationToken);

    public async Task<IReadOnlyList<(string UserId, string Token)>> GetUsersDeviceTokensAsync(IReadOnlyCollection<string> userIds, CancellationToken cancellationToken = default)
    {
        if (userIds.Count == 0)
        {
            return [];
        }

        var rows = await _db.DeviceTokens.AsNoTracking()
            .Where(t => userIds.Contains(t.UserId))
            .Select(t => new { t.UserId, t.Token })
            .ToListAsync(cancellationToken);
        return rows.Select(r => (r.UserId, r.Token)).ToList();
    }

    public async Task DeleteDeviceTokensAsync(IReadOnlyCollection<string> tokens, CancellationToken cancellationToken = default)
    {
        if (tokens.Count > 0)
        {
            await _db.DeviceTokens.Where(t => tokens.Contains(t.Token)).ExecuteDeleteAsync(cancellationToken);
        }
    }
}
