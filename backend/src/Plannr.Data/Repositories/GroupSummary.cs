using Plannr.Data.Entities;

namespace Plannr.Data.Repositories;

/// <summary>One line of "my groups": the group, your role in it, and how many are in it.</summary>
public sealed record GroupSummary(long Id, string Name, GroupRole YourRole, int MemberCount);
