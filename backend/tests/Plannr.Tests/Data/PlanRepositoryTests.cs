using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Plannr.Data;
using Plannr.Data.Entities;
using Plannr.Data.Repositories;
using Plannr.Services.DTOs;
using Plannr.Services.Exceptions;

namespace Plannr.Tests.Data;

/// <summary>R4: PlanRepository, and what plans change in cards and groups, against real MySQL (plannr_test).</summary>
[Trait("Category", TestDatabase.Category)]
[Collection(TestDatabase.Collection)]
public sealed class PlanRepositoryTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Saturday = new(2030, 7, 20, 19, 0, 0, TimeSpan.FromHours(1));

    private ServiceProvider _services = null!;

    public async Task InitializeAsync() => _services = await TestDatabase.ServicesAsync();

    public async Task DisposeAsync() => await _services.DisposeAsync();

    private async Task<T> WithAsync<TService, T>(Func<TService, Task<T>> work)
        where TService : notnull
    {
        await using var scope = _services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<TService>());
    }

    private Task<T> WithPlansAsync<T>(Func<IPlanRepository, Task<T>> work) => WithAsync(work);

    private Task<T> WithDbAsync<T>(Func<PlannrDbContext, Task<T>> work) => WithAsync(work);

    private Task<string> NewUserAsync(string name = "Sam") => WithDbAsync(async db =>
    {
        var id = Guid.NewGuid().ToString();
        db.Users.Add(new PlannrUser { Id = id, UserName = $"{id}@example.test", Email = $"{id}@example.test", DisplayName = name });
        await db.SaveChangesAsync();
        return id;
    });

    private async Task<long> NewCardAsync(string userId, string title = "Thrift Market")
    {
        await using var scope = _services.CreateAsyncScope();
        var capture = await scope.ServiceProvider.GetRequiredService<ICaptureRepository>().AddCaptureAsync(userId, new Uri("https://example.test/market"));
        return await scope.ServiceProvider.GetRequiredService<ICardRepository>().AddCardFromDraftAsync(capture.Id, userId, new CardDraft
        {
            SourceUrl = new Uri("https://example.test/market"),
            SourceType = SourceType.WebPage,
            Title = title,
        });
    }

    /// <summary>An organiser with a card, in a group with <paramref name="memberCount"/> others.</summary>
    private async Task<(string Organiser, long CardId, Group Group, string[] Members)> NewGroupWithCardAsync(int memberCount = 2)
    {
        var organiser = await NewUserAsync("Org");
        var cardId = await NewCardAsync(organiser);
        var group = await WithAsync<IGroupRepository, Group>(groups => groups.AddGroupAsync("Uni friends", organiser));
        var members = new string[memberCount];
        for (var i = 0; i < memberCount; i++)
        {
            members[i] = await NewUserAsync($"Member {i}");
            await WithAsync<IGroupRepository, GroupJoin?>(groups => groups.JoinGroupByCodeAsync(group.InviteCode, members[i]));
        }

        return (organiser, cardId, group, members);
    }

    private async Task<long> SendAsync(string organiser, long cardId, long groupId) =>
        (await WithPlansAsync(plans => plans.AddPlanAsync(cardId, groupId, organiser, Saturday, true, null)))!.Value;

    private Task<Plan?> GetPlanAsync(long planId, string userId) => WithPlansAsync(plans => plans.GetUserPlanAsync(planId, userId));

    private Task<PlanStatus> GetStatusAsync(long planId) =>
        WithDbAsync(db => db.Plans.Where(p => p.Id == planId).Select(p => p.Status).SingleAsync());

    [Fact]
    public async Task APlan_PointsAtTheCard_SoEditsShowInside()
    {
        var (organiser, cardId, group, members) = await NewGroupWithCardAsync();
        var planId = await SendAsync(organiser, cardId, group.Id);

        await WithAsync<ICardRepository, ActivityCard?>(cards => cards.UpdateUserCardAsync(cardId, organiser,
            new CardEdit("Thrift Market (moved)", null, null, false, null, false, null, null, null, null, null, null, [])));
        var seen = await GetPlanAsync(planId, members[0]);

        Assert.Equal("Thrift Market (moved)", seen!.Card!.Title);
        Assert.Equal((Saturday, true, PlanStatus.Open), (seen.StartsAt, seen.StartTimeKnown, seen.Status));
        Assert.Equal(3, seen.Group!.Members.Count);
    }

    [Fact]
    public async Task OnlyTheGroup_SeesAPlan()
    {
        var (organiser, cardId, group, _) = await NewGroupWithCardAsync();
        var planId = await SendAsync(organiser, cardId, group.Id);

        Assert.Null(await GetPlanAsync(planId, await NewUserAsync()));
    }

    [Fact]
    public async Task SomeoneElsesCard_CantBeSent()
    {
        var (_, cardId, group, members) = await NewGroupWithCardAsync();

        Assert.Null(await WithPlansAsync(plans => plans.AddPlanAsync(cardId, group.Id, members[0], Saturday, true, null)));
    }

    [Fact]
    public async Task ACardHasOneOpenPlanPerGroup_ButCanGoToAnotherGroup()
    {
        var (organiser, cardId, group, _) = await NewGroupWithCardAsync();
        var otherGroup = await WithAsync<IGroupRepository, Group>(groups => groups.AddGroupAsync("Walking club", organiser));
        await SendAsync(organiser, cardId, group.Id);

        var again = await Assert.ThrowsAsync<PlanConflictException>(() => SendAsync(organiser, cardId, group.Id));
        var elsewhere = await SendAsync(organiser, cardId, otherGroup.Id);

        Assert.Equal("This card already has an open plan in this group.", again.UserMessage);
        Assert.True(elsewhere > 0);
    }

    [Fact]
    public async Task SendingTwiceAtOnce_MakesOnePlan()
    {
        var (organiser, cardId, group, _) = await NewGroupWithCardAsync();

        var sends = Enumerable.Range(0, 4).Select(async _ =>
        {
            try
            {
                await SendAsync(organiser, cardId, group.Id);
            }
            catch (PlanConflictException)
            {
                // The others are refused.
            }
        });
        await Task.WhenAll(sends);

        Assert.Equal(1, await WithDbAsync(db => db.Plans.CountAsync(p => p.CardId == cardId)));
    }

    [Fact]
    public async Task AGroupsPlans_AreNewestFirst()
    {
        var (organiser, cardId, group, _) = await NewGroupWithCardAsync();
        var first = await SendAsync(organiser, cardId, group.Id);
        var second = await SendAsync(organiser, await NewCardAsync(organiser, "Walk"), group.Id);

        var list = await WithPlansAsync(plans => plans.GetGroupPlansAsync(group.Id));

        Assert.Equal([second, first], list.Select(p => p.Id));
        Assert.Equal("Walk", list[0].Card!.Title);
    }

    [Fact]
    public async Task AnAnswer_CanBeChanged_AndIsOnePerPerson()
    {
        var (organiser, cardId, group, members) = await NewGroupWithCardAsync();
        var planId = await SendAsync(organiser, cardId, group.Id);

        await WithPlansAsync(async plans => (await plans.SaveAnswerAsync(planId, members[0], PlanAnswer.Yes)).Change);
        var changed = await WithPlansAsync(async plans => (await plans.SaveAnswerAsync(planId, members[0], PlanAnswer.No)).Change);

        Assert.Equal(PlanChange.Done, changed);
        Assert.Equal([(members[0], PlanAnswer.No)], (await GetPlanAsync(planId, organiser))!.Responses.Select(r => (r.UserId, r.Answer)));
    }

    [Fact]
    public async Task AnAnswer_SaysWhatItReplaced_AndTheSameAnswerAgainIsNoChange()
    {
        var (organiser, cardId, group, members) = await NewGroupWithCardAsync();
        var planId = await SendAsync(organiser, cardId, group.Id);

        var first = await WithPlansAsync(plans => plans.SaveAnswerAsync(planId, members[0], PlanAnswer.Yes));
        var same = await WithPlansAsync(plans => plans.SaveAnswerAsync(planId, members[0], PlanAnswer.Yes));
        var changed = await WithPlansAsync(plans => plans.SaveAnswerAsync(planId, members[0], PlanAnswer.No));

        Assert.Equal(new PlanAnswerResult(PlanChange.Done, null), first);
        Assert.Equal(new PlanAnswerResult(PlanChange.NoChange, PlanAnswer.Yes), same);
        Assert.Equal(new PlanAnswerResult(PlanChange.Done, PlanAnswer.Yes), changed);
    }

    [Fact]
    public async Task AnOrganiserLeaving_ListsThePlansItCancelled()
    {
        var (organiser, cardId, group, _) = await NewGroupWithCardAsync();
        var planId = await SendAsync(organiser, cardId, group.Id);

        var result = await WithAsync<IGroupRepository, MemberRemovalResult>(groups => groups.RemoveGroupMemberAsync(group.Id, organiser, organiser));

        Assert.Equal([new CancelledPlan(planId, "Thrift Market", Saturday, true)], result.CancelledPlans);
    }

    [Fact]
    public async Task TheOrganiser_DoesntAnswer_AndOutsidersCant()
    {
        var (organiser, cardId, group, _) = await NewGroupWithCardAsync();
        var planId = await SendAsync(organiser, cardId, group.Id);

        var own = await WithPlansAsync(async plans => (await plans.SaveAnswerAsync(planId, organiser, PlanAnswer.Yes)).Change);
        var stranger = await NewUserAsync();
        var outsider = await WithPlansAsync(async plans => (await plans.SaveAnswerAsync(planId, stranger, PlanAnswer.Yes)).Change);

        Assert.Equal((PlanChange.IsOrganiser, PlanChange.NotFound), (own, outsider));
    }

    [Fact]
    public async Task OnlyTheOrganiser_Confirms_AndThenAnswersClose()
    {
        var (organiser, cardId, group, members) = await NewGroupWithCardAsync();
        var planId = await SendAsync(organiser, cardId, group.Id);

        var byMember = await WithPlansAsync(plans => plans.SetPlanStatusAsync(planId, members[0], PlanStatus.Confirmed));
        var byOrganiser = await WithPlansAsync(plans => plans.SetPlanStatusAsync(planId, organiser, PlanStatus.Confirmed));
        var again = await WithPlansAsync(plans => plans.SetPlanStatusAsync(planId, organiser, PlanStatus.Confirmed));
        var late = await WithPlansAsync(async plans => (await plans.SaveAnswerAsync(planId, members[0], PlanAnswer.Yes)).Change);

        Assert.Equal((PlanChange.NotOrganiser, PlanChange.Done, PlanChange.NoChange, PlanChange.AlreadyConfirmed), (byMember, byOrganiser, again, late));
        Assert.Equal(PlanStatus.Confirmed, await GetStatusAsync(planId));
    }

    [Fact]
    public async Task AConfirmedPlan_CanBeCancelled_ButACancelledOneCantBeConfirmed()
    {
        var (organiser, cardId, group, _) = await NewGroupWithCardAsync();
        var planId = await SendAsync(organiser, cardId, group.Id);
        await WithPlansAsync(plans => plans.SetPlanStatusAsync(planId, organiser, PlanStatus.Confirmed));

        var cancelled = await WithPlansAsync(plans => plans.SetPlanStatusAsync(planId, organiser, PlanStatus.Cancelled));
        var confirmed = await WithPlansAsync(plans => plans.SetPlanStatusAsync(planId, organiser, PlanStatus.Confirmed));

        Assert.Equal((PlanChange.Done, PlanChange.AlreadyCancelled), (cancelled, confirmed));
        Assert.Equal(PlanStatus.Cancelled, await GetStatusAsync(planId));
    }

    [Fact]
    public async Task AnAnswerAndAConfirmAtOnce_NeverLeaveAnAnswerSavedAfterTheConfirm()
    {
        // Several rounds: without the plan's lock, an answer could read "open"
        // just before the confirm and be saved just after it.
        for (var round = 0; round < 5; round++)
        {
            var (organiser, cardId, group, members) = await NewGroupWithCardAsync(memberCount: 1);
            var planId = await SendAsync(organiser, cardId, group.Id);

            var answer = WithPlansAsync(async plans => (await plans.SaveAnswerAsync(planId, members[0], PlanAnswer.Yes)).Change);
            var confirm = WithPlansAsync(plans => plans.SetPlanStatusAsync(planId, organiser, PlanStatus.Confirmed));
            await Task.WhenAll(answer, confirm);

            var saved = await WithDbAsync(db => db.PlanResponses.AnyAsync(r => r.PlanId == planId));
            Assert.Equal(PlanChange.Done, await confirm);
            Assert.Equal(await answer == PlanChange.Done, saved);
        }
    }

    // ---- R4.3: deleting a card ----

    [Fact]
    public async Task ACardInAnOpenPlan_CantBeDeleted()
    {
        var (organiser, cardId, group, _) = await NewGroupWithCardAsync();
        await SendAsync(organiser, cardId, group.Id);

        var refused = await Assert.ThrowsAsync<PlanConflictException>(() => WithAsync<ICardRepository, bool>(cards => cards.DeleteUserCardAsync(cardId, organiser)));

        Assert.Equal("This card is in a plan; cancel the plan first.", refused.UserMessage);
        Assert.True(await WithDbAsync(db => db.Cards.AnyAsync(c => c.Id == cardId)));
    }

    [Fact]
    public async Task DeletingACard_TakesItsFinishedPlansWithIt()
    {
        var (organiser, cardId, group, members) = await NewGroupWithCardAsync();
        var planId = await SendAsync(organiser, cardId, group.Id);
        await WithPlansAsync(async plans => (await plans.SaveAnswerAsync(planId, members[0], PlanAnswer.Yes)).Change);
        await WithPlansAsync(plans => plans.SetPlanStatusAsync(planId, organiser, PlanStatus.Cancelled));

        var deleted = await WithAsync<ICardRepository, bool>(cards => cards.DeleteUserCardAsync(cardId, organiser));

        Assert.True(deleted);
        Assert.False(await WithDbAsync(db => db.Plans.AnyAsync(p => p.Id == planId)));
        Assert.False(await WithDbAsync(db => db.PlanResponses.AnyAsync(r => r.PlanId == planId)));
    }

    // ---- what leaving a group does to plans ----

    [Fact]
    public async Task LeavingAGroup_CancelsYourOpenPlans_AndRemovesYourAnswers()
    {
        var (organiser, cardId, group, members) = await NewGroupWithCardAsync();
        var yourPlan = await SendAsync(organiser, cardId, group.Id);
        var theirCard = await NewCardAsync(members[1]);
        var theirPlan = await SendAsync(members[1], theirCard, group.Id);
        await WithPlansAsync(async plans => (await plans.SaveAnswerAsync(theirPlan, organiser, PlanAnswer.Yes)).Change);

        await WithAsync<IGroupRepository, MemberRemovalResult>(groups => groups.RemoveGroupMemberAsync(group.Id, organiser, organiser));

        Assert.Equal(PlanStatus.Cancelled, await GetStatusAsync(yourPlan));
        Assert.Equal(PlanStatus.Open, await GetStatusAsync(theirPlan));
        Assert.False(await WithDbAsync(db => db.PlanResponses.AnyAsync(r => r.PlanId == theirPlan)));
    }

    [Fact]
    public async Task AConfirmedPlan_StaysConfirmed_WhenItsOrganiserIsRemoved()
    {
        var (owner, _, group, members) = await NewGroupWithCardAsync();
        var theirCard = await NewCardAsync(members[0]);
        var planId = await SendAsync(members[0], theirCard, group.Id);
        await WithPlansAsync(plans => plans.SetPlanStatusAsync(planId, members[0], PlanStatus.Confirmed));

        await WithAsync<IGroupRepository, MemberRemovalResult>(groups => groups.RemoveGroupMemberAsync(group.Id, members[0], owner));

        Assert.Equal(PlanStatus.Confirmed, await GetStatusAsync(planId));
    }

    [Fact]
    public async Task WhenTheLastPersonLeaves_TheGroupsPlansGoToo()
    {
        var organiser = await NewUserAsync();
        var cardId = await NewCardAsync(organiser);
        var group = await WithAsync<IGroupRepository, Group>(groups => groups.AddGroupAsync("Solo", organiser));
        var planId = await SendAsync(organiser, cardId, group.Id);

        await WithAsync<IGroupRepository, MemberRemovalResult>(groups => groups.RemoveGroupMemberAsync(group.Id, organiser, organiser));

        Assert.False(await WithDbAsync(db => db.Plans.AnyAsync(p => p.Id == planId)));
        Assert.True(await WithAsync<ICardRepository, bool>(cards => cards.DeleteUserCardAsync(cardId, organiser)));
    }
}
