namespace Plannr.Data.Entities;

/// <summary>
/// Where a plan stands (§13). Open until the organiser confirms or cancels it;
/// members answer only while it's open. A confirmed plan can still be
/// cancelled (the outing is called off); a cancelled one stays cancelled.
/// Stored as text.
/// </summary>
public enum PlanStatus
{
    Open,
    Confirmed,
    Cancelled,
}
