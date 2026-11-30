using Plannr.Data.Entities;

namespace Plannr.Data.Repositories;

/// <summary>What happened when someone was taken out of a group (R3.2).</summary>
public enum MemberRemoval
{
    /// <summary>The person asking isn't in the group, or it doesn't exist: a 404.</summary>
    NotInGroup,

    /// <summary>Someone other than the owner tried to remove another member: a 403.</summary>
    NotOwner,

    /// <summary>The person to remove wasn't in the group (already gone): nothing to do.</summary>
    AlreadyGone,

    /// <summary>The owner removed a member.</summary>
    Removed,

    /// <summary>A member left.</summary>
    Left,

    /// <summary>The owner left, and the member who joined earliest became the owner.</summary>
    LeftAndHandedOver,

    /// <summary>The last person left, so the group was deleted.</summary>
    LeftAndGroupDeleted,
}

/// <summary>Someone in a group, by id and the name others see.</summary>
public sealed record GroupPerson(string UserId, string DisplayName);

/// <summary>An open plan cancelled because its organiser left the group (R4), so its members can be told (R5).</summary>
public sealed record CancelledPlan(long PlanId, string? CardTitle, DateTimeOffset StartsAt, bool StartTimeKnown);

/// <summary>
/// A removal's outcome and, when someone did go, what the members should be
/// told (R5): the group's name, the name of the person who went, the new
/// owner if the owner left, everyone still in the group, and the plans cancelled.
/// </summary>
public sealed record MemberRemovalResult(
    MemberRemoval Outcome,
    string GroupName,
    string MemberName,
    GroupPerson? NewOwner,
    IReadOnlyList<string> RemainingMemberIds,
    IReadOnlyList<CancelledPlan> CancelledPlans)
{
    /// <summary>Refused or already gone: nobody to tell.</summary>
    public static MemberRemovalResult Nothing(MemberRemoval outcome) => new(outcome, string.Empty, string.Empty, null, [], []);
}

/// <summary>A join's outcome: the group, and whether the user is new to it (joining again changes nothing, so nobody is told).</summary>
public sealed record GroupJoin(Group Group, bool NewlyJoined);

