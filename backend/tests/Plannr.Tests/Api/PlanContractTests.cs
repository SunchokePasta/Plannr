using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Plannr.Api.Contracts;
using Plannr.Data.Entities;

namespace Plannr.Tests.Api;

/// <summary>R4.2: a plan's date checks, and who sees which answers.</summary>
public sealed class PlanContractTests
{
    /// <summary>Friday 17 July 2026, 3pm UK time.</summary>
    private static readonly DateTimeOffset Now = new(2026, 7, 17, 15, 0, 0, TimeSpan.FromHours(1));

    private static List<string?> Problems(CreatePlanRequest request)
    {
        using var services = new ServiceCollection().AddSingleton<TimeProvider>(new FakeTimeProvider(Now)).BuildServiceProvider();
        return request.Validate(new ValidationContext(request, services, null)).Select(r => r.ErrorMessage).ToList();
    }

    private static CreatePlanRequest Send(DateTimeOffset startsAt, bool startTimeKnown = true, DateTimeOffset? respondBy = null) =>
        new(1, 2, startsAt, startTimeKnown, respondBy);

    [Fact]
    public void AFutureDate_WithAnAnswerByBeforeIt_IsFine() =>
        Assert.Empty(Problems(Send(Now.AddDays(1), respondBy: Now.AddHours(20))));

    [Fact]
    public void APassedTime_IsRefused() =>
        Assert.Equal(["That date has already passed."], Problems(Send(Now.AddMinutes(-1))));

    [Fact]
    public void Today_AsADateOnly_IsStillFine() =>
        Assert.Empty(Problems(Send(new DateTimeOffset(2026, 7, 17, 0, 0, 0, TimeSpan.FromHours(1)), startTimeKnown: false)));

    [Fact]
    public void Yesterday_AsADateOnly_IsRefused() =>
        Assert.Equal(["That date has already passed."], Problems(Send(new DateTimeOffset(2026, 7, 16, 0, 0, 0, TimeSpan.FromHours(1)), startTimeKnown: false)));

    [Fact]
    public void AnAnswerByThatHasPassed_IsRefused() =>
        Assert.Equal(["The answer-by date has already passed."], Problems(Send(Now.AddDays(2), respondBy: Now.AddHours(-1))));

    [Fact]
    public void AnAnswerByAfterThePlan_IsRefused() =>
        Assert.Equal(["Ask for answers before the plan's date."], Problems(Send(Now.AddDays(2), respondBy: Now.AddDays(3))));

    [Fact]
    public void ADateOnlyPlan_CanAskForAnswersByTheEndOfItsDay() =>
        Assert.Empty(Problems(Send(new DateTimeOffset(2026, 7, 18, 0, 0, 0, TimeSpan.FromHours(1)), startTimeKnown: false,
            respondBy: new DateTimeOffset(2026, 7, 18, 18, 0, 0, TimeSpan.FromHours(1)))));

    // ---- who sees which answers ----

    private static PlannrUser Person(string id, string name) => new() { Id = id, DisplayName = name };

    /// <summary>Org's plan in a group of five: Yas said yes, Noa said no, Wai and Wen haven't answered.</summary>
    private static Plan FivePersonPlan()
    {
        var people = new[] { Person("org", "Org"), Person("yas", "Yas"), Person("noa", "Noa"), Person("wai", "Wai"), Person("wen", "Wen") };
        return new Plan
        {
            Id = 7,
            GroupId = 3,
            OrganiserId = "org",
            Organiser = people[0],
            StartsAt = Now.AddDays(1),
            StartTimeKnown = true,
            Card = new ActivityCard { Id = 11, Title = "Thrift Market" },
            Group = new Group { Members = people.Select(p => new GroupMember { UserId = p.Id, User = p }).ToList() },
            Responses =
            [
                new PlanResponse { UserId = "yas", User = people[1], Answer = PlanAnswer.Yes, AnsweredAt = Now },
                new PlanResponse { UserId = "noa", User = people[2], Answer = PlanAnswer.No, AnsweredAt = Now },
            ],
        };
    }

    [Fact]
    public void TheOrganiser_SeesWhoSaidNo_AndWhoHasntAnswered()
    {
        var seen = PlanDetailsResponse.From(FivePersonPlan(), "org");

        Assert.True(seen.YouAreOrganiser);
        Assert.Equal(["Org", "Yas"], seen.Going.Select(p => p.DisplayName));
        Assert.Equal(["Noa"], seen.NotGoing!.Select(p => p.DisplayName));
        Assert.Equal(["Wai", "Wen"], seen.Waiting!.Select(p => p.DisplayName));
    }

    [Fact]
    public void AMember_SeesOnlyWhoIsGoing_AndTheirOwnAnswer()
    {
        var byNoa = PlanDetailsResponse.From(FivePersonPlan(), "noa");
        var byWai = PlanDetailsResponse.From(FivePersonPlan(), "wai");

        Assert.Equal(["Org", "Yas"], byNoa.Going.Select(p => p.DisplayName));
        Assert.Null(byNoa.NotGoing);
        Assert.Null(byNoa.Waiting);
        Assert.Equal(PlanAnswer.No, byNoa.YourAnswer);
        Assert.Null(byWai.YourAnswer);
    }

    [Fact]
    public void TheList_CountsTheOrganiserAsGoing() =>
        Assert.Equal(2, PlanSummaryResponse.From(FivePersonPlan(), "wai").GoingCount);
}
