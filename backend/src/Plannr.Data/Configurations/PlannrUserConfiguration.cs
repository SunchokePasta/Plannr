using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Plannr.Data.Entities;

namespace Plannr.Data.Configurations;

/// <summary>Plannr's one addition to Identity's users table.</summary>
internal sealed class PlannrUserConfiguration : IEntityTypeConfiguration<PlannrUser>
{
    public const int DisplayNameMaxLength = 50;

    public void Configure(EntityTypeBuilder<PlannrUser> user) =>
        user.Property(u => u.DisplayName).HasMaxLength(DisplayNameMaxLength);
}
