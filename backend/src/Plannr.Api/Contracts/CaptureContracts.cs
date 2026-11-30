using System.ComponentModel.DataAnnotations;
using Plannr.Data.Entities;
using Plannr.Services.DTOs;

namespace Plannr.Api.Contracts;

// The shapes /api/v1/captures reads and writes (C3.1).

/// <summary>
/// What the phone's share sheet handed the app, as it is: often a sentence
/// with the link inside it ("Check out this video! https://vm.tiktok.com/...").
/// The server finds the first link in it.
/// </summary>
public sealed record ShareRequest(
    [Required(ErrorMessage = "Nothing was shared.")]
    [StringLength(4000, ErrorMessage = "That's too much text to share.")]
    string SharedText);

/// <summary>
/// One shared link or screenshot on its way to becoming a card: the wishlist's placeholder
/// while it's waiting or processing, and its "couldn't read this" when failed.
/// </summary>
public sealed record CaptureResponse(
    long Id,
    CaptureStatus Status,
    CaptureKind Kind,
    Uri? SourceUrl,
    DateTimeOffset CreatedAt,
    long? CardId,
    string? FailureMessage,
    string? FailureReference)
{
    public static CaptureResponse From(Capture capture) => new(
        capture.Id, capture.Status, capture.Kind, capture.SourceUrl, capture.CreatedAt,
        capture.Card?.Id, capture.FailureMessage, capture.FailureReference);
}
