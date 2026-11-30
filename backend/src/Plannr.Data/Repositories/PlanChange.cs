using Plannr.Data.Entities;

namespace Plannr.Data.Repositories;

/// <summary>What happened to an answer or a change of status (R4.2).</summary>
public enum PlanChange
{
    /// <summary>Saved.</summary>
    Done,

    /// <summary>Already so (the same answer again, confirming a confirmed plan, cancelling a cancelled one): nothing saved, nobody to tell.</summary>
    NoChange,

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

/// <summary>An answer's outcome, with the answer it replaced (null if it's the first), so R5 can tell whether "going" changed.</summary>
public sealed record PlanAnswerResult(PlanChange Change, PlanAnswer? PreviousAnswer);
