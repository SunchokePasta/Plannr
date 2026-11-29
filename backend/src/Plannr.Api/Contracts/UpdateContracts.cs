using Plannr.Data.Entities;

namespace Plannr.Api.Contracts;

/// <summary>
/// Sent over the live connection when one of your captures finishes (C1): a
/// card was made (fetch it with GET /api/v1/cards/{cardId}), or it couldn't be,
/// with a message to show and its error reference. It's in the API
/// description, so the app's type for it is generated like every other.
/// </summary>
public sealed record CaptureFinishedMessage(
    long CaptureId,
    CaptureStatus Status,
    long? CardId,
    string? FailureMessage,
    string? FailureReference);
