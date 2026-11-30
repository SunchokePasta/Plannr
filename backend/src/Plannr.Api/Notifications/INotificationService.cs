using Plannr.Api.Contracts;
using Plannr.Data.Entities;

namespace Plannr.Api.Notifications;

/// <summary>
/// Tells users something happened: a live message to their open apps (C1,
/// R5), and from R6 a push as well. It only delivers: whoever calls it
/// decides who should hear (PlanService, GroupService).
/// </summary>
public interface INotificationService
{
    /// <summary>The capture finished, as a card (Done) or not (Failed).</summary>
    Task CaptureFinishedAsync(Capture capture, CancellationToken cancellationToken = default);

    Task PlanCreatedAsync(IReadOnlyList<string> userIds, PlanCreatedMessage message, CancellationToken cancellationToken = default);

    Task PlanAnsweredAsync(string organiserId, PlanAnsweredMessage message, CancellationToken cancellationToken = default);

    Task PlanGoingChangedAsync(IReadOnlyList<string> userIds, PlanGoingChangedMessage message, CancellationToken cancellationToken = default);

    Task PlanStatusChangedAsync(IReadOnlyList<string> userIds, PlanStatusChangedMessage message, CancellationToken cancellationToken = default);

    Task GroupMembersChangedAsync(IReadOnlyList<string> userIds, GroupMembersChangedMessage message, CancellationToken cancellationToken = default);
}
