using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Plannr.Api.Accounts;

public static class UserClaims
{
    /// <summary>The logged-in user's id, from the access token's "sub" claim.</summary>
    public static string GetUserId(this ClaimsPrincipal user) =>
        user.FindFirstValue(JwtRegisteredClaimNames.Sub)
        ?? throw new InvalidOperationException("No user id: this endpoint must require a login.");
}
