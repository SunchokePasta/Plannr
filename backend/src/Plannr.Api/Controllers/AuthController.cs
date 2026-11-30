using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Plannr.Api.Contracts;
using Plannr.Api.Models;
using Plannr.Api.Services;
using Plannr.Data.Entities;
using Plannr.Data.Repositories;

namespace Plannr.Api.Controllers;

/// <summary>Sign-up, login, refresh and logout (§12). Open to anyone: it's how you get a login.</summary>
[ApiController]
[Route("api/v1/auth")]
[AllowAnonymous]
public sealed class AuthController(UserManager<PlannrUser> users, SignInManager<PlannrUser> signIn, JwtTokenService tokens, IDeviceTokenRepository deviceTokens) : ControllerBase
{
    private readonly UserManager<PlannrUser> _users = users;
    private readonly SignInManager<PlannrUser> _signIn = signIn;
    private readonly JwtTokenService _tokens = tokens;
    private readonly IDeviceTokenRepository _deviceTokens = deviceTokens;

    /// <summary>Makes the account and logs you straight in.</summary>
    [HttpPost("register")]
    [ProducesResponseType<TokenResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<TokenResponse>> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken)
    {
        var user = new PlannrUser { UserName = request.Email, Email = request.Email, DisplayName = request.DisplayName.Trim() };
        var created = await _users.CreateAsync(user, request.Password);
        if (!created.Succeeded)
        {
            return created.Errors.Any(e => e.Code is nameof(IdentityErrorDescriber.DuplicateEmail) or nameof(IdentityErrorDescriber.DuplicateUserName))
                ? ApiErrors.Result(StatusCodes.Status409Conflict, "That email already has an account. Log in instead.")
                : ApiErrors.Result(StatusCodes.Status400BadRequest, string.Join(" ", created.Errors.Select(e => e.Description)));
        }

        return await _tokens.IssueTokensAsync(user, cancellationToken);
    }

    [HttpPost("login")]
    [ProducesResponseType<TokenResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<TokenResponse>> LoginAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        // An unknown email and a wrong password get the same answer, so login can't tell anyone who has an account.
        var user = await _users.FindByEmailAsync(request.Email);
        if (user is null)
        {
            return WrongEmailOrPassword();
        }

        var result = await _signIn.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);
        if (result.IsLockedOut)
        {
            return ApiErrors.Result(StatusCodes.Status429TooManyRequests, "Too many wrong passwords. Try again in a few minutes.");
        }

        return result.Succeeded ? await _tokens.IssueTokensAsync(user, cancellationToken) : WrongEmailOrPassword();
    }

    /// <summary>Swaps a refresh token (used once) for a new pair.</summary>
    [HttpPost("refresh")]
    [ProducesResponseType<TokenResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<TokenResponse>> RefreshAsync(RefreshRequest request, CancellationToken cancellationToken) =>
        await _tokens.RefreshTokensAsync(request.RefreshToken, cancellationToken) is { } fresh
            ? fresh
            : ApiErrors.Result(StatusCodes.Status401Unauthorized, "Please log in again.");

    /// <summary>
    /// Logs this device out: its refresh token stops working, and its push
    /// address, if sent, is removed (R6.1). Works with an expired access token too.
    /// </summary>
    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> LogoutAsync(LogoutRequest request, CancellationToken cancellationToken)
    {
        // Whose phone it was comes from the refresh token, since the access token may have run out.
        var userId = await _tokens.RevokeRefreshTokenAsync(request.RefreshToken, cancellationToken);
        if (userId is not null && request.PushToken is { Length: > 0 } pushToken)
        {
            await _deviceTokens.DeleteUserDeviceTokenAsync(userId, pushToken, cancellationToken);
        }

        return NoContent();
    }

    private static ObjectResult WrongEmailOrPassword() =>
        ApiErrors.Result(StatusCodes.Status401Unauthorized, "Wrong email or password.");
}
