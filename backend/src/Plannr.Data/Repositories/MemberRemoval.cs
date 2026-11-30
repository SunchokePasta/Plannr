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
