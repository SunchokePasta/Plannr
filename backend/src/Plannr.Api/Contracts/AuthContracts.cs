using System.ComponentModel.DataAnnotations;
using Plannr.Data.Entities;

namespace Plannr.Api.Contracts;

// The shapes /api/v1/auth and /api/v1/me read and write: what the OpenAPI
// document and the app's generated client are made from (S6).

public sealed record RegisterRequest(
    [Required(ErrorMessage = "Enter your email address.")]
    [EmailAddress(ErrorMessage = "That doesn't look like an email address.")]
    [StringLength(256, ErrorMessage = "That email address is too long.")]
    string Email,
    [Required(ErrorMessage = "Choose a password.")]
    string Password,
    [Required(ErrorMessage = "Choose a display name.")]
    [StringLength(PlannrUser.DisplayNameMaxLength, ErrorMessage = "Display names are 50 characters at most.")]
    string DisplayName);

public sealed record LoginRequest(
    [Required(ErrorMessage = "Enter your email address.")] string Email,
    [Required(ErrorMessage = "Enter your password.")] string Password);

/// <summary>For refreshing: swaps a refresh token for a new pair.</summary>
public sealed record RefreshRequest(
    [Required(ErrorMessage = "Please log in again.")] string RefreshToken);

/// <summary>
/// Logging out on this phone: its refresh token stops working, and its push
/// address (if the app registered one) is removed, so it gets no more pushes (R6.1).
/// </summary>
public sealed record LogoutRequest(
    [Required(ErrorMessage = "Please log in again.")] string RefreshToken,
    [StringLength(DeviceToken.TokenMaxLength)] string? PushToken = null);

/// <summary>
/// The phone's Expo push address, registered after login (R6.1). Expo's docs
/// show it as ExponentPushToken[...]; Expo's own server library also accepts
/// ExpoPushToken[...] (from memory), so both are taken.
/// </summary>
public sealed record PushTokenRequest(
    [Required(ErrorMessage = "That isn't a push address.")]
    [StringLength(DeviceToken.TokenMaxLength, ErrorMessage = "That isn't a push address.")]
    [RegularExpression(@"^Expo(nent)?PushToken\[[^\[\]\s]+\]$", ErrorMessage = "That isn't a push address.")]
    string Token);

/// <summary>
/// What signing up, logging in and refreshing return. The app keeps both
/// tokens in the phone's secure storage and sends the access token with every
/// request; when it runs out, it refreshes (never two refreshes at once: the
/// refresh token works once).
/// </summary>
public sealed record TokenResponse(string AccessToken, DateTimeOffset AccessTokenExpiresAt, string RefreshToken);

public sealed record MeResponse(string Id, string Email, string DisplayName);
