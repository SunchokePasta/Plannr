using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Plannr.Api.Accounts;
using Plannr.Api.Contracts;
using Plannr.Api.Models;
using Plannr.Api.Services;
using Plannr.Data.Repositories;
using Plannr.Services.Exceptions;

namespace Plannr.Api.Controllers;

/// <summary>
/// Groups of friends (§13 ①, R3). You only see groups you're in: any other
/// answers exactly as a missing one does, a 404. Removing someone else and
/// replacing the invite code are the owner's alone (a 403 for anyone else).
/// </summary>
[ApiController]
[Route("api/v1/groups")]
public sealed class GroupsController(IGroupRepository groups) : ControllerBase
{
    private readonly IGroupRepository _groups = groups;

    /// <summary>Makes a group with a new invite code; you're its owner.</summary>
    [HttpPost]
    [ProducesResponseType<GroupResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    public async Task<CreatedResult> CreateGroupAsync(CreateGroupRequest request, CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();
        var created = await _groups.AddGroupAsync(request.Name.Trim(), userId, cancellationToken);

        // Read back with the members' names, as every other answer has them.
        var group = await _groups.GetUserGroupAsync(created.Id, userId, cancellationToken) ?? throw GroupNotFound(created.Id);
        return Created($"/api/v1/groups/{group.Id}", GroupResponse.From(group, userId));
    }

    /// <summary>The groups you're in, by name, with your role and how many are in each.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<GroupSummaryResponse>>(StatusCodes.Status200OK)]
    public async Task<IReadOnlyList<GroupSummaryResponse>> GetGroupsAsync(CancellationToken cancellationToken) =>
        (await _groups.GetUserGroupsAsync(User.GetUserId(), cancellationToken)).Select(GroupSummaryResponse.From).ToList();

    /// <summary>One of your groups, with its members, earliest joined first.</summary>
    [HttpGet("{groupId:long}")]
    [ProducesResponseType<GroupResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<GroupResponse> GetGroupAsync(long groupId, CancellationToken cancellationToken) =>
        GroupResponse.From(await _groups.GetUserGroupAsync(groupId, User.GetUserId(), cancellationToken) ?? throw GroupNotFound(groupId), User.GetUserId());

    /// <summary>
    /// Joins the group with this invite code. Already in it? The same answer,
    /// nothing changed. Each try uses the join allowance, so codes can't be
    /// tried by the thousand.
    /// </summary>
    [HttpPost("join")]
    [EnableRateLimiting(Allowances.JoinPolicyName)]
    [ProducesResponseType<GroupResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status429TooManyRequests)]
    public async Task<GroupResponse> JoinGroupAsync(JoinGroupRequest request, CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();
        var group = await _groups.JoinGroupByCodeAsync(request.InviteCode, userId, cancellationToken)
            ?? throw new EntityNotFoundException("invite code", $"invite code tried by user {userId}");
        return GroupResponse.From(group, userId);
    }

    /// <summary>
    /// Your own id: you leave (an owner's role passes to the member who joined
    /// earliest; the last person out deletes the group). Someone else's: the
    /// owner removes them. Safe to repeat: someone already gone still answers 204.
    /// </summary>
    [HttpDelete("{groupId:long}/members/{userId}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RemoveGroupMemberAsync(long groupId, string userId, CancellationToken cancellationToken)
    {
        var removal = await _groups.RemoveGroupMemberAsync(groupId, userId, User.GetUserId(), cancellationToken);
        return removal switch
        {
            MemberRemoval.NotInGroup => throw GroupNotFound(groupId),
            MemberRemoval.NotOwner => throw new NotAllowedException(
                "Only the group's owner can remove people.", $"user {User.GetUserId()} tried to remove {userId} from group {groupId}"),
            _ => NoContent(),
        };
    }

    /// <summary>A new invite code (owner only); the old one stops working at once.</summary>
    [HttpPost("{groupId:long}/invite-code")]
    [ProducesResponseType<InviteCodeResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<InviteCodeResponse> ReplaceInviteCodeAsync(long groupId, CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();
        var code = await _groups.ReplaceInviteCodeAsync(groupId, userId, cancellationToken);
        if (code is not null)
        {
            return new InviteCodeResponse(code);
        }

        // Not the owner: a member is told why; anyone else learns nothing.
        _ = await _groups.GetUserGroupAsync(groupId, userId, cancellationToken) ?? throw GroupNotFound(groupId);
        throw new NotAllowedException("Only the group's owner can make a new invite code.", $"user {userId} tried to replace group {groupId}'s code");
    }

    private EntityNotFoundException GroupNotFound(long groupId) => new("group", $"group {groupId} for user {User.GetUserId()}");
}
