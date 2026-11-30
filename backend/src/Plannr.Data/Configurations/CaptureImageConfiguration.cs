using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Plannr.Data.Entities;

namespace Plannr.Data.Configurations;

internal sealed class CaptureImageConfiguration : IEntityTypeConfiguration<CaptureImage>
{
    public const int MediaTypeMaxLength = 20;

    /// <summary>A SHA-256 is always 32 bytes.</summary>
    public const int FingerprintLength = 32;

    public void Configure(EntityTypeBuilder<CaptureImage> image)
    {
        image.ToTable("CaptureImages");
        image.HasKey(i => i.CaptureId);

        // Removing a capture (or its user) removes its picture with it.
        image.HasOne(i => i.Capture).WithOne().HasForeignKey<CaptureImage>(i => i.CaptureId).OnDelete(DeleteBehavior.Cascade);

        // The double-share check: "this picture, already waiting?"
        image.HasIndex(i => i.Fingerprint);

        image.Property(i => i.Bytes).IsRequired();
        image.Property(i => i.MediaType).HasMaxLength(MediaTypeMaxLength);
        image.Property(i => i.Fingerprint).HasMaxLength(FingerprintLength).IsFixedLength();
    }
}
