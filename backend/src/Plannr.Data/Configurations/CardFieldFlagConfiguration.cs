using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Plannr.Data.Entities;

namespace Plannr.Data.Configurations;

internal sealed class CardFieldFlagConfiguration : IEntityTypeConfiguration<CardFieldFlag>
{
    public void Configure(EntityTypeBuilder<CardFieldFlag> flag)
    {
        flag.ToTable("CardFieldFlags");
        flag.Property(f => f.Field).HasConversion<string>().HasMaxLength(ActivityCardConfiguration.EnumMaxLength);
        flag.Property(f => f.Reason).HasConversion<string>().HasMaxLength(ActivityCardConfiguration.EnumMaxLength);
    }
}
