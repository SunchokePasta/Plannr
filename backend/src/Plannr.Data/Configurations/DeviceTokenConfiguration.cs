using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Plannr.Data.Entities;

namespace Plannr.Data.Configurations;

internal sealed class DeviceTokenConfiguration : IEntityTypeConfiguration<DeviceToken>
{
    public void Configure(EntityTypeBuilder<DeviceToken> token)
    {
        token.ToTable("DeviceTokens");

        // A phone has one token, and it's one user's at a time.
        token.HasIndex(t => t.Token).IsUnique();

        // A user's phones, when a push goes out; deleting an account removes them.
        token.HasOne<PlannrUser>().WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);
        token.HasIndex(t => t.UserId);

        token.Property(t => t.Token).HasMaxLength(DeviceToken.TokenMaxLength);
    }
}
