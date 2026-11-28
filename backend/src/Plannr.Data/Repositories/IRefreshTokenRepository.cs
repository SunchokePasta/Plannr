using Plannr.Data.Entities;

namespace Plannr.Data.Repositories;

/// <summary>
/// The RefreshTokens table. It only ever sees hashes; making tokens and
/// deciding what's expired is the token service's job, so the times come in
/// from it.
/// </summary>
public interface IRefreshTokenRepository
{
    Task AddRefreshTokenAsync(string userId, string tokenHash, DateTimeOffset createdAt, DateTimeOffset expiresAt, CancellationToken cancellationToken = default);

    /// <summary>The token with this hash, expired or not, or null.</summary>
    Task<RefreshToken?> GetRefreshTokenAsync(string tokenHash, CancellationToken cancellationToken = default);

    /// <summary>Deletes it. Of two requests deleting the same token, only one gets true: that's what makes a token single-use.</summary>
    Task<bool> DeleteRefreshTokenAsync(long refreshTokenId, CancellationToken cancellationToken = default);

    /// <summary>Tidies away a user's tokens that expired before <paramref name="now"/>.</summary>
    Task DeleteUserExpiredRefreshTokensAsync(string userId, DateTimeOffset now, CancellationToken cancellationToken = default);
}
