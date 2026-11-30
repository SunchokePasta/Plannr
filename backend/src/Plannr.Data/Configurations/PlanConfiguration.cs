using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Plannr.Data.Entities;

namespace Plannr.Data.Configurations;

internal sealed class PlanConfiguration : IEntityTypeConfiguration<Plan>
{
    public void Configure(EntityTypeBuilder<Plan> plan)
    {
        plan.ToTable("Plans");

        // A plan never points at nothing: the database refuses to delete a card
        // that still has plans. Deleting a card removes its finished plans
        // first, and refuses while one is open (CardRepository, R4.3).
        plan.HasOne(p => p.Card).WithMany().HasForeignKey(p => p.CardId).OnDelete(DeleteBehavior.Restrict);

        // A group's plans go with the group (its last member leaving), and an
        // organiser's with their account.
        plan.HasOne(p => p.Group).WithMany().HasForeignKey(p => p.GroupId).OnDelete(DeleteBehavior.Cascade);
        plan.HasOne(p => p.Organiser).WithMany().HasForeignKey(p => p.OrganiserId).OnDelete(DeleteBehavior.Cascade);
        plan.HasMany(p => p.Responses).WithOne().HasForeignKey(r => r.PlanId).OnDelete(DeleteBehavior.Cascade);

        // A group's plans, newest first; and "does this card have an open plan?".
        plan.HasIndex(p => new { p.GroupId, p.CreatedAt });
        plan.HasIndex(p => new { p.CardId, p.Status });

        plan.Property(p => p.Status).HasConversion<string>().HasMaxLength(ActivityCardConfiguration.EnumMaxLength);
        plan.Property(p => p.StartsAt).HasConversion(ActivityCardConfiguration.UtcStoredUkRead);
        plan.Property(p => p.RespondBy).HasConversion(ActivityCardConfiguration.UtcStoredUkRead);
    }
}

internal sealed class PlanResponseConfiguration : IEntityTypeConfiguration<PlanResponse>
{
    public void Configure(EntityTypeBuilder<PlanResponse> response)
    {
        response.ToTable("PlanResponses");

        // One answer per member per plan.
        response.HasKey(r => new { r.PlanId, r.UserId });
        response.HasOne(r => r.User).WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
        response.HasIndex(r => r.UserId);

        response.Property(r => r.Answer).HasConversion<string>().HasMaxLength(ActivityCardConfiguration.EnumMaxLength);
    }
}
