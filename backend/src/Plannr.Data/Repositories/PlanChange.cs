namespace Plannr.Data.Repositories;

/// <summary>What happened to an answer or a change of status (R4.2).</summary>
public enum PlanChange
{
    /// <summary>Saved (or already so: confirming a confirmed plan, cancelling a cancelled one).</summary>
    Done,

    /// <summary>No such plan, or the user isn't in its group: a 404.</summary>
    NotFound,

    /// <summary>Someone other than the organiser tried to confirm or cancel: a 403.</summary>
    NotOrganiser,

    /// <summary>The organiser tried to answer their own plan; they count as going.</summary>
    IsOrganiser,

    /// <summary>Answers are closed: the plan is confirmed.</summary>
    AlreadyConfirmed,

    /// <summary>Answers and confirming are closed: the plan is cancelled.</summary>
    AlreadyCancelled,
}
