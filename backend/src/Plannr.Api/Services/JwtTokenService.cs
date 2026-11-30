using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Plannr.Api.Contracts;
using Plannr.Api.Options;
using Plannr.Data.Entities;
using Plannr.Data.Repositories;

namespace Plannr.Api.Services;

/// <summary>
/// Issues the two tokens (S4.2): a short-lived signed access token (a JWT
/// saying "this is user X until 12:15"), and a single-use refresh token, of
/// which only the hash is stored (D48).
/// </summary>
public sealed class JwtTokenService(JwtOptions options, IRefreshTokenRepository refreshTokens, UserManager<PlannrUser> users, TimeProvider time)
{
    private readonly JwtOptions _options = options;
    private readonly IRefreshTokenRepository _refreshTokens = refreshTokens;
    private readonly UserManager<PlannrUser> _users = users;
    private readonly TimeProvider _time = time;

    public async Task<TokenResponse> IssueTokensAsync(PlannrUser user, CancellationToken cancellationToken = default)
    {
        var now = _time.GetUtcNow();
        var (accessToken, accessTokenExpiresAt) = CreateAccessToken(_options, user.Id, now);
        var refreshToken = CreateRefreshToken();

        await _refreshTokens.DeleteUserExpiredRefreshTokensAsync(user.Id, now, cancellationToken);
        await _refreshTokens.AddRefreshTokenAsync(user.Id, HashRefreshToken(refreshToken), now, now.AddDays(_options.RefreshTokenDays), cancellationToken);
        return new TokenResponse(accessToken, accessTokenExpiresAt, refreshToken);
    }

    /// <returns>A new pair, or null when the token is unknown, expired or already used: the app logs in again.</returns>
    public async Task<TokenResponse?> RefreshTokensAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        var stored = await _refreshTokens.GetRefreshTokenAsync(HashRefreshToken(refreshToken), cancellationToken);
        if (stored is null || stored.ExpiresAt <= _time.GetUtcNow())
        {
            return null;
        }

        // Single use: of two requests with the same token, only the one that deletes it goes on.
        if (!await _refreshTokens.DeleteRefreshTokenAsync(stored.Id, cancellationToken))
        {
            return null;
        }

        var user = await _users.FindByIdAsync(stored.UserId);
        return user is null ? null : await IssueTokensAsync(user, cancellationToken);
    }

    /// <summary>Logging out on one device: its refresh token stops working.</summary>
    /// <returns>Whose token it was, or null if it was unknown (already logged out, or made up).</returns>
    public async Task<string?> RevokeRefreshTokenAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        var stored = await _refreshTokens.GetRefreshTokenAsync(HashRefreshToken(refreshToken), cancellationToken);
        if (stored is null)
        {
            return null;
        }

        await _refreshTokens.DeleteRefreshTokenAsync(stored.Id, cancellationToken);
        return stored.UserId;
    }

    internal static (string Token, DateTimeOffset ExpiresAt) CreateAccessToken(JwtOptions options, string userId, DateTimeOffset now)
    {
        var expiresAt = now.AddMinutes(options.AccessTokenMinutes);
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = options.Issuer,
            Audience = options.Audience,
            Claims = new Dictionary<string, object> { [JwtRegisteredClaimNames.Sub] = userId },
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(options.SigningKeyBytes), SecurityAlgorithms.HmacSha256),
        });
        return (token, expiresAt);
    }

    /// <summary>32 secure random bytes, as URL-safe text.</summary>
    internal static string CreateRefreshToken() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    /// <summary>
    /// SHA-256, not a slow password hash: the row is found by its hash, so it
    /// must come out the same every time, and 32 random bytes can't be guessed.
    /// </summary>
    internal static string HashRefreshToken(string refreshToken) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(refreshToken)));
}
