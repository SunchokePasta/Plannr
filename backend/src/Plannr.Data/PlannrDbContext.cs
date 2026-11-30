using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Plannr.Data.Entities;

namespace Plannr.Data;

/// <summary>
/// The whole database: Identity's tables (users, roles, logins, tokens) for
/// <see cref="PlannrUser"/>, plus Plannr's own. Each table's mapping is its
/// own class in Configurations/; changes to them reach a database through
/// the migrations in Migrations/ (dotnet ef migrations add, then
/// dotnet ef database update; docs/guides/server.md).
/// </summary>
public sealed class PlannrDbContext(DbContextOptions<PlannrDbContext> options)
    : IdentityDbContext<PlannrUser>(options)
{
    public DbSet<Capture> Captures => Set<Capture>();

    /// <summary>Screenshots waiting to be read (R2), one per capture.</summary>
    public DbSet<CaptureImage> CaptureImages => Set<CaptureImage>();

    public DbSet<ActivityCard> Cards => Set<ActivityCard>();

    /// <summary>Groups of friends (R3), each with its members.</summary>
    public DbSet<Group> Groups => Set<Group>();

    public DbSet<GroupMember> GroupMembers => Set<GroupMember>();

    /// <summary>Cards sent to groups (R4), each with its members' answers.</summary>
    public DbSet<Plan> Plans => Set<Plan>();

    public DbSet<PlanResponse> PlanResponses => Set<PlanResponse>();

    /// <summary>Phones' push addresses (R6).</summary>
    public DbSet<DeviceToken> DeviceTokens => Set<DeviceToken>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        // Identity's tables first, so Plannr's mappings can refer to them.
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(PlannrDbContext).Assembly);
    }
}
