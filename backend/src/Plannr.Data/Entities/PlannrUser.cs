using Microsoft.AspNetCore.Identity;

namespace Plannr.Data.Entities;

/// <summary>
/// A Plannr account: Identity's user (email, password hash, lockout and so
/// on) plus the name friends see. Identity's ids are strings, which is why
/// <see cref="Capture.UserId"/> is one.
/// </summary>
public sealed class PlannrUser : IdentityUser
{
    public string DisplayName { get; set; } = string.Empty;
}
