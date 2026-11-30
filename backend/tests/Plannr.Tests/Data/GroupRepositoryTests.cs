using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Plannr.Data;
using Plannr.Data.Entities;
using Plannr.Data.Repositories;
using Plannr.Services.Exceptions;

namespace Plannr.Tests.Data;

/// <summary>R3: GroupRepository against real MySQL (plannr_test).</summary>
[Trait("Category", TestDatabase.Category)]
[Collection(TestDatabase.Collection)]
public sealed class GroupRepositoryTests : IAsyncLifetime
{
    private ServiceProvider _services = null!;

    public async Task InitializeAsync() => _services = await TestDatabase.ServicesAsync(("Groups:MaxMembers", "3"));

    public async Task DisposeAsync() => await _services.DisposeAsync();

    /// <summary>Each call gets its own request-sized scope, as the server would.</summary>
    private async Task<T> WithGroupsAsync<T>(Func<IGroupRepository, Task<T>> work)
    {
        await using var scope = _services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<IGroupRepository>());
    }

    private async Task<T> WithDbAsync<T>(Func<PlannrDbContext, Task<T>> work)
    {
        await using var scope = _services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<PlannrDbContext>());
    }

    private Task<string> NewUserAsync(string name = "Sam") => WithDbAsync(async db =>
    {
        var id = Guid.NewGuid().ToString();
        db.Users.Add(new PlannrUser { Id = id, UserName = $"{id}@example.test", Email = $"{id}@example.test", DisplayName = name });
        await db.SaveChangesAsync();
        return id;
    });

    private Task<Group> NewGroupAsync(string ownerId, string name = "Uni friends") =>
        WithGroupsAsync(groups => groups.AddGroupAsync(name, ownerId));

    private Task<Group?> JoinAsync(Group group, string userId) =>
        WithGroupsAsync(async groups => (await groups.JoinGroupByCodeAsync(group.InviteCode, userId))?.Group);

    /// <summary>The group's members as stored: (user, role), earliest joined first.</summary>
    private Task<List<(string UserId, GroupRole Role)>> GetMembersAsync(long groupId) => WithDbAsync(async db =>
        (await db.GroupMembers.Where(m => m.GroupId == groupId).OrderBy(m => m.JoinedAt).ThenBy(m => m.UserId).ToListAsync())
            .Select(m => (m.UserId, m.Role)).ToList());

    [Fact]
    public async Task MakingAGroup_MakesYouItsOwner_WithACode()
    {
        var you = await NewUserAsync();

        var group = await NewGroupAsync(you);

        Assert.Equal(8, group.InviteCode.Length);
        Assert.Equal([(you, GroupRole.Owner)], await GetMembersAsync(group.Id));
    }

    [Fact]
    public async Task YourGroups_AreOnlyYours_ByName_WithYourRoleAndHowManyAreIn()
    {
        var you = await NewUserAsync();
        var friend = await NewUserAsync();
        var walking = await NewGroupAsync(you, "Walking club");
        var uni = await NewGroupAsync(friend, "Brunch");
        await JoinAsync(uni, you);
        await NewGroupAsync(friend, "Not yours");

        var yours = await WithGroupsAsync(groups => groups.GetUserGroupsAsync(you));

        Assert.Equal(
            [new GroupSummary(uni.Id, "Brunch", GroupRole.Member, 2), new GroupSummary(walking.Id, "Walking club", GroupRole.Owner, 1)],
            yours);
    }

    [Fact]
    public async Task AGroup_ShowsItsMembersEarliestFirst_WithTheirNames_ButNotToOutsiders()
    {
        var you = await NewUserAsync("Sam");
        var friend = await NewUserAsync("Alex");
        var stranger = await NewUserAsync();
        var group = await NewGroupAsync(you);
        await JoinAsync(group, friend);

        var seen = await WithGroupsAsync(groups => groups.GetUserGroupAsync(group.Id, friend));
        var outsider = await WithGroupsAsync(groups => groups.GetUserGroupAsync(group.Id, stranger));

        Assert.Equal(["Sam", "Alex"], seen!.Members.Select(m => m.User!.DisplayName));
        Assert.Null(outsider);
    }

    [Fact]
    public async Task Joining_AddsYouAsAMember_AndJoiningAgainChangesNothing()
    {
        var owner = await NewUserAsync();
        var you = await NewUserAsync();
        var group = await NewGroupAsync(owner);

        var first = await JoinAsync(group, you);
        var again = (await WithGroupsAsync(groups => groups.JoinGroupByCodeAsync(group.InviteCode.ToLowerInvariant(), you)))?.Group;

        Assert.Equal(group.Id, first!.Id);
        Assert.Equal(group.Id, again!.Id);
        Assert.Equal([(owner, GroupRole.Owner), (you, GroupRole.Member)], await GetMembersAsync(group.Id));
    }

    [Fact]
    public async Task AnUnknownCode_JoinsNothing()
    {
        var you = await NewUserAsync();

        Assert.Null(await WithGroupsAsync(groups => groups.JoinGroupByCodeAsync("ZZZZZZZZ", you)));
    }

    [Fact]
    public async Task JoiningTwiceAtTheSameMoment_GivesOneMembership()
    {
        var owner = await NewUserAsync();
        var you = await NewUserAsync();
        var group = await NewGroupAsync(owner);

        var joins = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => JoinAsync(group, you)));

        Assert.All(joins, joined => Assert.Equal(group.Id, joined!.Id));
        Assert.Equal(2, (await GetMembersAsync(group.Id)).Count);
    }

    [Fact]
    public async Task AFullGroup_RefusesANewMember_ButNotSomeoneAlreadyIn()
    {
        var owner = await NewUserAsync();
        var group = await NewGroupAsync(owner);
        var second = await NewUserAsync();
        await JoinAsync(group, second);
        await JoinAsync(group, await NewUserAsync());

        var refused = await Assert.ThrowsAsync<GroupFullException>(async () => await JoinAsync(group, await NewUserAsync()));
        var already = await JoinAsync(group, second);

        Assert.Equal("This group is full (3 people).", refused.UserMessage);
        Assert.NotNull(already);
        Assert.Equal(3, (await GetMembersAsync(group.Id)).Count);
    }

    [Fact]
    public async Task AMember_CanLeave()
    {
        var owner = await NewUserAsync();
        var you = await NewUserAsync();
        var group = await NewGroupAsync(owner);
        await JoinAsync(group, you);

        var removal = await WithGroupsAsync(async groups => (await groups.RemoveGroupMemberAsync(group.Id, you, you)).Outcome);

        Assert.Equal(MemberRemoval.Left, removal);
        Assert.Equal([(owner, GroupRole.Owner)], await GetMembersAsync(group.Id));
    }

    [Fact]
    public async Task WhenTheOwnerLeaves_TheEarliestJoinerTakesOver()
    {
        var owner = await NewUserAsync();
        var earliest = await NewUserAsync();
        var later = await NewUserAsync();
        var group = await NewGroupAsync(owner);
        await JoinAsync(group, earliest);
        await JoinAsync(group, later);

        var removal = await WithGroupsAsync(async groups => (await groups.RemoveGroupMemberAsync(group.Id, owner, owner)).Outcome);

        Assert.Equal(MemberRemoval.LeftAndHandedOver, removal);
        Assert.Equal([(earliest, GroupRole.Owner), (later, GroupRole.Member)], await GetMembersAsync(group.Id));
    }

    [Fact]
    public async Task AJoin_SaysWhetherItWasNew()
    {
        var group = await NewGroupAsync(await NewUserAsync());
        var you = await NewUserAsync();

        var first = await WithGroupsAsync(groups => groups.JoinGroupByCodeAsync(group.InviteCode, you));
        var again = await WithGroupsAsync(groups => groups.JoinGroupByCodeAsync(group.InviteCode, you));

        Assert.Equal((true, false), (first!.NewlyJoined, again!.NewlyJoined));
    }

    [Fact]
    public async Task ARemoval_SaysWhoIsLeft_AndWhoTookOver()
    {
        var owner = await NewUserAsync("Org");
        var earliest = await NewUserAsync("Yas");
        var later = await NewUserAsync("Noa");
        var group = await NewGroupAsync(owner);
        await JoinAsync(group, earliest);
        await JoinAsync(group, later);

        var result = await WithGroupsAsync(groups => groups.RemoveGroupMemberAsync(group.Id, owner, owner));
        var refused = await WithGroupsAsync(groups => groups.RemoveGroupMemberAsync(group.Id, earliest, later));

        Assert.Equal(("Uni friends", "Org", new GroupPerson(earliest, "Yas")), (result.GroupName, result.MemberName, result.NewOwner));
        Assert.Equal([earliest, later], result.RemainingMemberIds);
        Assert.Empty(result.CancelledPlans);
        Assert.Equal(MemberRemovalResult.Nothing(MemberRemoval.NotOwner), refused);
    }

    [Fact]
    public async Task TheLastPersonLeaving_DeletesTheGroup()
    {
        var you = await NewUserAsync();
        var group = await NewGroupAsync(you);

        var removal = await WithGroupsAsync(async groups => (await groups.RemoveGroupMemberAsync(group.Id, you, you)).Outcome);

        Assert.Equal(MemberRemoval.LeftAndGroupDeleted, removal);
        Assert.False(await WithDbAsync(db => db.Groups.AnyAsync(g => g.Id == group.Id)));
        Assert.Null(await JoinAsync(group, await NewUserAsync()));
    }

    [Fact]
    public async Task TheOwnerAndTheEarliestJoinerLeavingAtOnce_StillLeaveExactlyOneOwner()
    {
        // Run several times: without the group's lock, the owner's request
        // could hand over to someone whose leaving is being saved at that moment.
        for (var round = 0; round < 5; round++)
        {
            var owner = await NewUserAsync();
            var earliest = await NewUserAsync();
            var later = await NewUserAsync();
            var group = await NewGroupAsync(owner);
            await JoinAsync(group, earliest);
            await JoinAsync(group, later);

            await Task.WhenAll(
                WithGroupsAsync(async groups => (await groups.RemoveGroupMemberAsync(group.Id, owner, owner)).Outcome),
                WithGroupsAsync(async groups => (await groups.RemoveGroupMemberAsync(group.Id, earliest, earliest)).Outcome));

            Assert.Equal([(later, GroupRole.Owner)], await GetMembersAsync(group.Id));
        }
    }

    [Fact]
    public async Task OnlyTheOwner_RemovesSomeoneElse()
    {
        var owner = await NewUserAsync();
        var member = await NewUserAsync();
        var other = await NewUserAsync();
        var group = await NewGroupAsync(owner);
        await JoinAsync(group, member);
        await JoinAsync(group, other);

        var byMember = await WithGroupsAsync(async groups => (await groups.RemoveGroupMemberAsync(group.Id, other, member)).Outcome);
        var byOwner = await WithGroupsAsync(async groups => (await groups.RemoveGroupMemberAsync(group.Id, other, owner)).Outcome);
        var again = await WithGroupsAsync(async groups => (await groups.RemoveGroupMemberAsync(group.Id, other, owner)).Outcome);

        Assert.Equal((MemberRemoval.NotOwner, MemberRemoval.Removed, MemberRemoval.AlreadyGone), (byMember, byOwner, again));
        Assert.Equal([(owner, GroupRole.Owner), (member, GroupRole.Member)], await GetMembersAsync(group.Id));
    }

    [Fact]
    public async Task Outsiders_CantRemoveAnyone()
    {
        var owner = await NewUserAsync();
        var group = await NewGroupAsync(owner);

        var removal = await WithGroupsAsync(async groups => (await groups.RemoveGroupMemberAsync(group.Id, owner, await NewUserAsync())).Outcome);
        var missing = await WithGroupsAsync(async groups => (await groups.RemoveGroupMemberAsync(999_999_999, owner, owner)).Outcome);

        Assert.Equal((MemberRemoval.NotInGroup, MemberRemoval.NotInGroup), (removal, missing));
    }

    [Fact]
    public async Task ANewCode_StopsTheOldOneWorking_AndIsTheOwnersAlone()
    {
        var owner = await NewUserAsync();
        var member = await NewUserAsync();
        var group = await NewGroupAsync(owner);
        await JoinAsync(group, member);

        var byMember = await WithGroupsAsync(groups => groups.ReplaceInviteCodeAsync(group.Id, member));
        var newCode = await WithGroupsAsync(groups => groups.ReplaceInviteCodeAsync(group.Id, owner));

        Assert.Null(byMember);
        Assert.NotEqual(group.InviteCode, newCode);
        Assert.Null(await JoinAsync(group, await NewUserAsync()));
        Assert.NotNull(await WithGroupsAsync(async groups => await groups.JoinGroupByCodeAsync(newCode!, await NewUserAsync())));
    }

    [Fact]
    public async Task DeletingAnAccount_RemovesItsMemberships()
    {
        var owner = await NewUserAsync();
        var you = await NewUserAsync();
        var group = await NewGroupAsync(owner);
        await JoinAsync(group, you);

        await WithDbAsync(db => db.Users.Where(u => u.Id == you).ExecuteDeleteAsync());

        Assert.Equal([(owner, GroupRole.Owner)], await GetMembersAsync(group.Id));
    }
}
