using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Plannr.Data.Entities;

namespace Plannr.Data.Configurations;

internal sealed class CaptureConfiguration : IEntityTypeConfiguration<Capture>
{
    public const int ClaimedByMaxLength = 100;
    public const int FailureMessageMaxLength = 500;
    public const int FailureReferenceMaxLength = 32;

    public void Configure(EntityTypeBuilder<Capture> capture)
    {
        capture.ToTable("Captures");

        capture.HasOne<PlannrUser>().WithMany().HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.Cascade);

        // The claim's search, "the oldest Waiting capture": read from the index in order, not the whole table.
        capture.HasIndex(c => new { c.Status, c.CreatedAt });

        // The announcer's search, "finished, and nobody's been told yet".
        capture.HasIndex(c => new { c.Status, c.AnnouncedAt });

        capture.Property(c => c.Status).HasConversion<string>().HasMaxLength(ActivityCardConfiguration.EnumMaxLength);
        capture.Property(c => c.Kind).HasConversion<string>().HasMaxLength(ActivityCardConfiguration.EnumMaxLength);
        capture.Property(c => c.SourceUrl).HasConversion<string>().HasMaxLength(Capture.SourceUrlMaxLength);
        capture.Property(c => c.ClaimedBy).HasMaxLength(ClaimedByMaxLength);
        capture.Property(c => c.FailureMessage).HasMaxLength(FailureMessageMaxLength);
        capture.Property(c => c.FailureReference).HasMaxLength(FailureReferenceMaxLength);
    }
}
