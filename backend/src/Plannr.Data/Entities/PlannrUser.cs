using Microsoft.AspNetCore.Identity;

namespace Plannr.Data.Entities;

/// <summary>
/// A Plannr account: Identity's user (email, password hash, lockout and so
/// on) plus the name friends see. Identity's ids are strings, which is why
/// <see cref="Capture.UserId"/> is one.
/// </summary>
public sealed class PlannrUser : IdentityUser
{
    /// <summary>The longest display name: the column's limit, and sign-up's check.</summary>
    public const int DisplayNameMaxLength = 50;

    public string DisplayName { get; set; } = string.Empty;
}
