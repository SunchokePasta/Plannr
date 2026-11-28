using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Plannr.Data.Entities;
using Plannr.Services.Extraction;

namespace Plannr.Data.Configurations;

internal sealed class ActivityCardConfiguration : IEntityTypeConfiguration<ActivityCard>
{
    // Longer text is cut to fit before saving (S3.1): MySQL refuses it otherwise.
    public const int TitleMaxLength = ActivityCard.TitleMaxLength;
    public const int LocationNameMaxLength = ActivityCard.LocationNameMaxLength;
    public const int AddressMaxLength = ActivityCard.AddressMaxLength;
    public const int UrlMaxLength = 2048;
    public const int CategoryMaxLength = 30;
    public const int EnumMaxLength = 20;

    /// <summary>
    /// MySQL has no "time with its offset" type, so times are stored as UTC and
    /// read back in UK time: a date-only card in summer (midnight BST, 23:00 UTC
    /// the day before) comes back on its own day.
    /// </summary>
    internal static readonly ValueConverter<DateTimeOffset, DateTime> UtcStoredUkRead = new(
        time => time.UtcDateTime,
        utc => TimeZoneInfo.ConvertTime(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)), UkTime.Zone));

    public void Configure(EntityTypeBuilder<ActivityCard> card)
    {
        card.ToTable("ActivityCards");

        card.HasOne<PlannrUser>().WithMany().HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.Cascade);

        // One-to-one, so EF makes the CaptureId index unique: MySQL refuses a second card for a capture.
        card.HasOne<Capture>().WithOne(c => c.Card).HasForeignKey<ActivityCard>(c => c.CaptureId).OnDelete(DeleteBehavior.Cascade);

        card.HasMany(c => c.Flags).WithOne().HasForeignKey(f => f.CardId).OnDelete(DeleteBehavior.Cascade);

        // The wishlist: a user's cards, newest first.
        card.HasIndex(c => new { c.UserId, c.CreatedAt });

        card.Property(c => c.SourceType).HasConversion<string>().HasMaxLength(EnumMaxLength);
        card.Property(c => c.FetchedWith).HasConversion<string>().HasMaxLength(EnumMaxLength);
        card.Property(c => c.SourceUrl).HasConversion<string>().HasMaxLength(UrlMaxLength);
        card.Property(c => c.ThumbnailUrl).HasConversion<string>().HasMaxLength(UrlMaxLength);
        card.Property(c => c.Title).HasMaxLength(TitleMaxLength);

        // Up to 16 MB, so a description is never cut in practice.
        card.Property(c => c.Description).HasColumnType("mediumtext");

        card.Property(c => c.LocationName).HasMaxLength(LocationNameMaxLength);
        card.Property(c => c.Address).HasMaxLength(AddressMaxLength);
        card.Property(c => c.Currency).HasMaxLength(3).IsFixedLength();
        card.Property(c => c.Category).HasMaxLength(CategoryMaxLength);
        card.Property(c => c.StartsAt).HasConversion(UtcStoredUkRead);
        card.Property(c => c.EndsAt).HasConversion(UtcStoredUkRead);
    }
}
