using System.Globalization;
using Plannr.Api.Contracts;
using Plannr.Data.Entities;
using Plannr.Services.Extraction;

namespace Plannr.Api.Notifications;

/// <summary>
/// What each pushed message says (R6.3), and what the app gets when it's
/// tapped ("type" and the id to open, A10). Dates are in UK time. Only
/// messages about you, or that you need to act on, are pushed: "going"
/// changes and joins or leaves are live only (D68).
/// </summary>
public static class PushWording
{
    private static readonly CultureInfo British = CultureInfo.GetCultureInfo("en-GB");

    public static PushRequest CardFinished(Capture capture) => capture.Status == CaptureStatus.Done
        ? new([capture.UserId], "Your card is ready", capture.Card?.Title ?? "Open Plannr to see it.",
            Data("card", ("cardId", capture.Card?.Id)))
        : new([capture.UserId], "We couldn't make a card", capture.FailureMessage ?? "Try sharing it again.",
            Data("capture", ("captureId", capture.Id)));

    public static PushRequest PlanCreated(IReadOnlyList<string> userIds, PlanCreatedMessage message) =>
        new(userIds, message.GroupName,
            $"{message.OrganiserName} suggested {message.CardTitle ?? "a plan"}, {When(message.StartsAt, message.StartTimeKnown)}",
            Data("plan", ("planId", message.PlanId)));

    public static PushRequest PlanAnswered(string organiserId, PlanAnsweredMessage message) =>
        new([organiserId], message.CardTitle ?? "Your plan",
            message.Answer == PlanAnswer.Yes ? $"{message.DisplayName} is going" : $"{message.DisplayName} can't make it",
            Data("plan", ("planId", message.PlanId)));

    public static PushRequest PlanStatusChanged(IReadOnlyList<string> userIds, PlanStatusChangedMessage message) =>
        new(userIds, message.CardTitle ?? "A plan",
            message.Status == PlanStatus.Confirmed ? $"Confirmed for {When(message.StartsAt, message.StartTimeKnown)}" : "Cancelled",
            Data("plan", ("planId", message.PlanId)));

    /// <summary>Pushed only to the person it's about, and only when they were removed or became the owner.</summary>
    public static PushRequest? GroupMembersChanged(IReadOnlyList<string> userIds, GroupMembersChangedMessage message)
    {
        var body = message.Change switch
        {
            GroupMemberChange.Removed => "You were removed from the group",
            GroupMemberChange.OwnerChanged => "You now run this group",
            _ => null,
        };
        return body is null || !userIds.Contains(message.UserId)
            ? null
            : new([message.UserId], message.GroupName, body, Data("group", ("groupId", message.GroupId)));
    }

    /// <summary>"Sat 20 Jul, 7pm" (or "7:30pm"), or "Sat 20 Jul" when only the day is known, in UK time.</summary>
    public static string When(DateTimeOffset startsAt, bool startTimeKnown)
    {
        var uk = TimeZoneInfo.ConvertTime(startsAt, UkTime.Zone);
        var day = uk.ToString("ddd d MMM", British);
        if (!startTimeKnown)
        {
            return day;
        }

        var hour = uk.Hour % 12 == 0 ? 12 : uk.Hour % 12;
        var minutes = uk.Minute == 0 ? string.Empty : $":{uk.Minute:00}";
        return $"{day}, {hour}{minutes}{(uk.Hour < 12 ? "am" : "pm")}";
    }

    private static Dictionary<string, string> Data(string type, (string Name, long? Id) target)
    {
        var data = new Dictionary<string, string> { ["type"] = type };
        if (target.Id is { } id)
        {
            data[target.Name] = id.ToString(CultureInfo.InvariantCulture);
        }

        return data;
    }
}
