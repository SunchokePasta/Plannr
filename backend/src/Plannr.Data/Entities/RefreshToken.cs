namespace Plannr.Data.Entities;

/// <summary>
/// One device's refresh token (D48). Only its SHA-256 hash is stored, so the
/// table can't be used to log in as anyone. It's used once: refreshing deletes
/// it and issues a new one; logging out deletes it.
/// </summary>
public sealed class RefreshToken
{
    public long Id { get; set; }

    public string UserId { get; set; } = string.Empty;

    /// <summary>SHA-256 of the token, as 64 hex characters.</summary>
    public string TokenHash { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }
}
