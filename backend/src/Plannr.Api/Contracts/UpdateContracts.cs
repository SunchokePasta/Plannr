using Plannr.Data.Entities;

namespace Plannr.Api.Contracts;

// What the live connection sends (C1, R5). Every message is in the API
// description, so the app's types for them are generated like every other.
// Each carries enough to show a line of text without another request (R6's
// push uses the same text); for more, the app fetches with the GETs it has.

/// <summary>
/// Sent over the live connection when one of your captures finishes (C1): a
/// card was made (fetch it with GET /api/v1/cards/{cardId}), or it couldn't be,
/// with a message to show and its error reference.
/// </summary>
public sealed record CaptureFinishedMessage(
    long CaptureId,
    CaptureStatus Status,
    long? CardId,
    string? FailureMessage,
    string? FailureReference);

/// <summary>A plan was sent to one of your groups (to everyone in it but the organiser).</summary>
public sealed record PlanCreatedMessage(
    long PlanId,
    long GroupId,
    string GroupName,
    string? CardTitle,
    string OrganiserName,
    DateTimeOffset StartsAt,
    bool StartTimeKnown);

/// <summary>Someone answered your plan, or changed their answer (to the organiser only: it may be a no).</summary>
public sealed record PlanAnsweredMessage(
    long PlanId,
    string? CardTitle,
    string UserId,
    string DisplayName,
    PlanAnswer Answer);

/// <summary>
/// Someone is now going, or no longer going, to a plan in your group (to the
/// other members). Sent only when the "going" list changes, so it never
/// shows more than that list does: a first "no" sends nothing.
/// </summary>
public sealed record PlanGoingChangedMessage(
    long PlanId,
    string? CardTitle,
    string UserId,
    string DisplayName,
    bool Going);

/// <summary>A plan in your group was confirmed or cancelled (to everyone in it but the organiser).</summary>
public sealed record PlanStatusChangedMessage(
    long PlanId,
    long GroupId,
    string? CardTitle,
    PlanStatus Status,
    DateTimeOffset StartsAt,
    bool StartTimeKnown);

/// <summary>What changed in a group's members.</summary>
public enum GroupMemberChange
{
    Joined,
    Left,
    Removed,
    OwnerChanged,
}

/// <summary>
/// Someone joined, left or was removed, or the group has a new owner (to
/// everyone in the group afterwards, and to the person removed, so their app
/// can drop the group). <see cref="UserId"/> is the person it's about: for
/// OwnerChanged, the new owner.
/// </summary>
public sealed record GroupMembersChangedMessage(
    long GroupId,
    string GroupName,
    GroupMemberChange Change,
    string UserId,
    string DisplayName);
