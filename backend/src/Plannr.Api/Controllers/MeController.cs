using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Plannr.Api.Accounts;
using Plannr.Api.Contracts;
using Plannr.Api.Models;
using Plannr.Data.Entities;

namespace Plannr.Api.Controllers;

/// <summary>The logged-in user (S4.3). PUT /me/push-token joins in M7.</summary>
[ApiController]
[Route("api/v1/me")]
public sealed class MeController(UserManager<PlannrUser> users) : ControllerBase
{
    private readonly UserManager<PlannrUser> _users = users;

    // TODO(R6.1): PUT /api/v1/me/push-token, and removing it on logout (docs/guides/rest-of-server.md).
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
