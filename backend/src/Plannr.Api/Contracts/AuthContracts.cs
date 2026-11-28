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

/// <summary>For refreshing, and for logging out (which deletes that device's refresh token).</summary>
public sealed record RefreshRequest(
    [Required(ErrorMessage = "Please log in again.")] string RefreshToken);

/// <summary>
/// What signing up, logging in and refreshing return. The app keeps both
/// tokens in the phone's secure storage and sends the access token with every
/// request; when it runs out, it refreshes (never two refreshes at once: the
/// refresh token works once).
/// </summary>
public sealed record TokenResponse(string AccessToken, DateTimeOffset AccessTokenExpiresAt, string RefreshToken);

public sealed record MeResponse(string Id, string Email, string DisplayName);
