using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Plannr.Api.Accounts;
using Plannr.Api.Contracts;
using Plannr.Api.Models;
using Plannr.Data.Entities;
using Plannr.Data.Repositories;

namespace Plannr.Api.Controllers;

/// <summary>The logged-in user (S4.3), and their phone's push address (R6.1).</summary>
[ApiController]
[Route("api/v1/me")]
public sealed class MeController(UserManager<PlannrUser> users, IDeviceTokenRepository deviceTokens) : ControllerBase
{
    private readonly UserManager<PlannrUser> _users = users;
    private readonly IDeviceTokenRepository _deviceTokens = deviceTokens;

    /// <summary>
    /// Registers this phone's Expo push address, after login. Safe to repeat;
    /// a phone someone else used before moves to you. Logging out removes it.
    /// </summary>
    [HttpPut("push-token")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> RegisterPushTokenAsync(PushTokenRequest request, CancellationToken cancellationToken)
    {
        await _deviceTokens.SaveDeviceTokenAsync(User.GetUserId(), request.Token, cancellationToken);
        return NoContent();
    }

    [HttpGet]
    [ProducesResponseType<MeResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<MeResponse>> GetMeAsync()
    {
        // A valid token for an account that's since been deleted.
        var user = await _users.FindByIdAsync(User.GetUserId());
        return user is null
            ? ApiErrors.Result(StatusCodes.Status401Unauthorized, "Please log in again.")
            : new MeResponse(user.Id, user.Email!, user.DisplayName);
    }
}
