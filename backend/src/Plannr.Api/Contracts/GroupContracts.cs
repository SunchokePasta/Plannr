using System.ComponentModel.DataAnnotations;
using Plannr.Data.Entities;
using Plannr.Data.Repositories;

namespace Plannr.Api.Contracts;

// The shapes /api/v1/groups reads and writes (R3.2).

public sealed record CreateGroupRequest(
    [Required(ErrorMessage = "Give the group a name.")]
    [StringLength(Group.NameMaxLength, ErrorMessage = "Group names are 50 characters at most.")]
    string Name);

/// <summary>An invite code as typed or carried by the invite link: any case; spaces and dashes are ignored.</summary>
public sealed record JoinGroupRequest(
    [Required(ErrorMessage = "Enter an invite code.")]
    [StringLength(30, ErrorMessage = "That isn't an invite code.")]
    string InviteCode);

/// <summary>
/// A group as its members see it. Every member sees the invite code, so
/// anyone in the group can invite friends; only the owner can replace it.
/// Members are listed earliest joined first.
/// </summary>
public sealed record GroupResponse(
    long Id,
    string Name,
    string InviteCode,
    GroupRole YourRole,
    IReadOnlyList<GroupMemberResponse> Members,
    DateTimeOffset CreatedAt)
{
    public static GroupResponse From(Group group, string userId) => new(
        group.Id,
        group.Name,
        group.InviteCode,
        group.Members.Single(m => m.UserId == userId).Role,
        group.Members.Select(GroupMemberResponse.From).ToList(),
        group.CreatedAt);
}

/// <summary>Someone in a group: the name they chose, never their email.</summary>
public sealed record GroupMemberResponse(string UserId, string DisplayName, GroupRole Role, DateTimeOffset JoinedAt)
{
    public static GroupMemberResponse From(GroupMember member) =>
        new(member.UserId, member.User?.DisplayName ?? string.Empty, member.Role, member.JoinedAt);
}

/// <summary>One line of "my groups".</summary>
public sealed record GroupSummaryResponse(long Id, string Name, GroupRole YourRole, int MemberCount)
{
    public static GroupSummaryResponse From(GroupSummary summary) =>
        new(summary.Id, summary.Name, summary.YourRole, summary.MemberCount);
}

/// <summary>A group's new invite code; the old one no longer works.</summary>
public sealed record InviteCodeResponse(string InviteCode);
