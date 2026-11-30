using Plannr.Api.Contracts;
using Plannr.Api.Notifications;
using Plannr.Data.Entities;

namespace Plannr.Tests.Api;

/// <summary>R6.3: what each pushed message says, and which aren't pushed (D68).</summary>
public sealed class PushWordingTests
{
    /// <summary>Saturday 20 July 2030, 7pm UK time (BST).</summary>
    private static readonly DateTimeOffset Saturday = new(2030, 7, 20, 19, 0, 0, TimeSpan.FromHours(1));

    [Theory]
    [InlineData(19, 0, true, "Sat 20 Jul, 7pm")]
    [InlineData(19, 30, true, "Sat 20 Jul, 7:30pm")]
    [InlineData(0, 0, true, "Sat 20 Jul, 12am")]
    [InlineData(12, 15, true, "Sat 20 Jul, 12:15pm")]
    [InlineData(0, 0, false, "Sat 20 Jul")]
    public void Dates_AreShortAndInUkTime(int hour, int minute, bool timeKnown, string expected) =>
        Assert.Equal(expected, PushWording.When(new DateTimeOffset(2030, 7, 20, hour, minute, 0, TimeSpan.FromHours(1)), timeKnown));

    [Fact]
    public void ATimeSentInUtc_IsShownInUkTime() =>
        Assert.Equal("Sat 20 Jul, 7pm", PushWording.When(Saturday.ToUniversalTime(), true));

    [Fact]
    public void ACardReady_GoesToItsOwner_AndOpensTheCard()
    {
        var push = PushWording.CardFinished(new Capture { Id = 3, UserId = "sam", Status = CaptureStatus.Done, Card = new ActivityCard { Id = 9, Title = "Thrift Market" } });

        Assert.Equal(["sam"], push.UserIds);
        Assert.Equal(("Your card is ready", "Thrift Market"), (push.Title, push.Body));
        Assert.Equal(new Dictionary<string, string> { ["type"] = "card", ["cardId"] = "9" }, push.Data);
    }

    [Fact]
    public void AFailedCard_SaysWhy()
    {
        var push = PushWording.CardFinished(new Capture { Id = 3, UserId = "sam", Status = CaptureStatus.Failed, FailureMessage = "We couldn't read that page." });

        Assert.Equal(("We couldn't make a card", "We couldn't read that page."), (push.Title, push.Body));
    }

    [Fact]
    public void ANewPlan_NamesTheOrganiserTheCardAndTheDate()
    {
        var push = PushWording.PlanCreated(["yas", "noa"], new PlanCreatedMessage(7, 2, "Uni friends", "Thrift Market", "Org", Saturday, true));

        Assert.Equal(("Uni friends", "Org suggested Thrift Market, Sat 20 Jul, 7pm"), (push.Title, push.Body));
        Assert.Equal(new Dictionary<string, string> { ["type"] = "plan", ["planId"] = "7" }, push.Data);
    }

    [Theory]
    [InlineData(PlanAnswer.Yes, "Yas is going")]
    [InlineData(PlanAnswer.No, "Yas can't make it")]
    public void AnAnswer_GoesToTheOrganiser(PlanAnswer answer, string body)
    {
        var push = PushWording.PlanAnswered("org", new PlanAnsweredMessage(7, "Thrift Market", "yas", "Yas", answer));

        Assert.Equal(["org"], push.UserIds);
        Assert.Equal(("Thrift Market", body), (push.Title, push.Body));
    }

    [Theory]
    [InlineData(PlanStatus.Confirmed, "Confirmed for Sat 20 Jul, 7pm")]
    [InlineData(PlanStatus.Cancelled, "Cancelled")]
    public void AConfirmOrCancel_SaysWhich(PlanStatus status, string body) =>
        Assert.Equal(body, PushWording.PlanStatusChanged(["yas"], new PlanStatusChangedMessage(7, 2, "Thrift Market", status, Saturday, true)).Body);

    [Theory]
    [InlineData(GroupMemberChange.Removed, "You were removed from the group")]
    [InlineData(GroupMemberChange.OwnerChanged, "You now run this group")]
    public void BeingRemovedOrMadeOwner_IsPushedToThatPersonOnly(GroupMemberChange change, string body)
    {
        var push = PushWording.GroupMembersChanged(["org", "yas", "noa"], new GroupMembersChangedMessage(2, "Uni friends", change, "noa", "Noa"));

        Assert.Equal(["noa"], push!.UserIds);
        Assert.Equal(("Uni friends", body), (push.Title, push.Body));
    }

    [Theory]
    [InlineData(GroupMemberChange.Joined)]
    [InlineData(GroupMemberChange.Left)]
    public void JoinsAndLeaves_ArentPushed(GroupMemberChange change) =>
        Assert.Null(PushWording.GroupMembersChanged(["org"], new GroupMembersChangedMessage(2, "Uni friends", change, "noa", "Noa")));
}
