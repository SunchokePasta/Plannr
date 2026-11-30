using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Plannr.Data.Entities;

namespace Plannr.Data.Configurations;

internal sealed class GroupConfiguration : IEntityTypeConfiguration<Group>
{
    public void Configure(EntityTypeBuilder<Group> group)
    {
        group.ToTable("Groups");

        // Joining looks a group up by its code; no two groups share one.
        group.HasIndex(g => g.InviteCode).IsUnique();

        // Removing a group removes its members with it.
        group.HasMany(g => g.Members).WithOne().HasForeignKey(m => m.GroupId).OnDelete(DeleteBehavior.Cascade);

        group.Property(g => g.Name).HasMaxLength(Group.NameMaxLength);
        group.Property(g => g.InviteCode).HasMaxLength(Group.InviteCodeLength).IsFixedLength();
    }
}

internal sealed class GroupMemberConfiguration : IEntityTypeConfiguration<GroupMember>
{
    public void Configure(EntityTypeBuilder<GroupMember> member)
    {
        member.ToTable("GroupMembers");

        // One row per person per group: the database refuses a second.
        member.HasKey(m => new { m.GroupId, m.UserId });

        // Deleting an account removes its memberships. The key's own index
        // starts with GroupId, so "my groups" gets an index of its own.
        member.HasOne(m => m.User).WithMany().HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.Cascade);
        member.HasIndex(m => m.UserId);

        member.Property(m => m.Role).HasConversion<string>().HasMaxLength(ActivityCardConfiguration.EnumMaxLength);
    }
}
