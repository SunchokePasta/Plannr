using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plannr.Data;
using Plannr.Data.Configurations;
using Plannr.Data.DependencyInjection;
using Plannr.Data.Entities;

namespace Plannr.Tests.Data;

/// <summary>S2: how the tables are mapped, read from EF's model; no database needed.</summary>
public sealed class TableMappingTests : IAsyncLifetime
{
    private ServiceProvider _services = null!;
    private AsyncServiceScope _scope;

    private PlannrDbContext Context => _scope.ServiceProvider.GetRequiredService<PlannrDbContext>();

    private IEntityType Table<T>() => Context.Model.FindEntityType(typeof(T))!;

    public Task InitializeAsync()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection([new("Database:ConnectionString", TestDatabase.Unreachable)])
            .Build();
        _services = new ServiceCollection().AddLogging().AddPlannrData(config).BuildServiceProvider();
        _scope = _services.CreateAsyncScope();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _scope.DisposeAsync();
        await _services.DisposeAsync();
    }

    [Fact]
    public void NoTableChange_IsMissingAMigration() =>
        Assert.False(Context.Database.HasPendingModelChanges(),
            "A table class changed without a migration: run dotnet ef migrations add (docs/guides/server.md).");

    [Fact]
    public void ACapture_MakesAtMostOneCard()
    {
        var index = Assert.Single(Table<ActivityCard>().GetIndexes(), i => i.Properties is [{ Name: nameof(ActivityCard.CaptureId) }]);

        Assert.True(index.IsUnique);
    }

    [Fact]
    public void TheCaptureCardLink_IsStoredOnlyOnTheCard()
    {
        Assert.Null(Table<Capture>().FindProperty("CardId"));
        Assert.NotNull(Table<Capture>().FindNavigation(nameof(Capture.Card)));
    }

    [Fact]
    public void Captures_HaveTheClaimAndAnnouncerIndexes()
    {
        var indexes = Table<Capture>().GetIndexes().Select(i => string.Join(",", i.Properties.Select(p => p.Name))).ToList();

        Assert.Contains("Status,CreatedAt", indexes);
        Assert.Contains("Status,AnnouncedAt", indexes);
    }

    [Fact]
    public void TheWishlist_HasItsIndex() =>
        Assert.Contains(Table<ActivityCard>().GetIndexes(), i => string.Join(",", i.Properties.Select(p => p.Name)) == "UserId,CreatedAt");

    [Theory]
    [InlineData(typeof(Capture), nameof(Capture.Status))]
    [InlineData(typeof(ActivityCard), nameof(ActivityCard.SourceType))]
    [InlineData(typeof(ActivityCard), nameof(ActivityCard.FetchedWith))]
    [InlineData(typeof(CardFieldFlag), nameof(CardFieldFlag.Field))]
    [InlineData(typeof(CardFieldFlag), nameof(CardFieldFlag.Reason))]
    public void Enums_AreStoredByName(Type table, string property) =>
        Assert.Equal("varchar(20)", Context.Model.FindEntityType(table)!.FindProperty(property)!.GetColumnType());

    [Fact]
    public void CardText_HasItsLimits()
    {
        var card = Table<ActivityCard>();

        Assert.Equal(ActivityCardConfiguration.TitleMaxLength, card.FindProperty(nameof(ActivityCard.Title))!.GetMaxLength());
        Assert.Equal(ActivityCardConfiguration.LocationNameMaxLength, card.FindProperty(nameof(ActivityCard.LocationName))!.GetMaxLength());
        Assert.Equal(ActivityCardConfiguration.AddressMaxLength, card.FindProperty(nameof(ActivityCard.Address))!.GetMaxLength());
        Assert.Equal("mediumtext", card.FindProperty(nameof(ActivityCard.Description))!.GetColumnType());
    }

    [Fact]
    public void ASummerDateOnlyTime_IsStoredAsUtc_AndReadBackOnItsOwnDay()
    {
        var converter = ActivityCardConfiguration.UtcStoredUkRead;
        var midnightBst = new DateTimeOffset(2026, 7, 18, 0, 0, 0, TimeSpan.FromHours(1));

        var stored = (DateTime)converter.ConvertToProvider(midnightBst)!;
        // MySQL hands datetimes back with no kind, as here.
        var readBack = (DateTimeOffset)converter.ConvertFromProvider(DateTime.SpecifyKind(stored, DateTimeKind.Unspecified))!;

        Assert.Equal(new DateTime(2026, 7, 17, 23, 0, 0), stored);
        Assert.Equal(midnightBst, readBack);
        Assert.Equal(TimeSpan.FromHours(1), readBack.Offset);
        Assert.Equal(18, readBack.Day);
    }

    [Fact]
    public void AWinterTime_IsUnchanged()
    {
        var converter = ActivityCardConfiguration.UtcStoredUkRead;
        var winterEvening = new DateTimeOffset(2026, 12, 5, 19, 30, 0, TimeSpan.Zero);

        var readBack = (DateTimeOffset)converter.ConvertFromProvider(converter.ConvertToProvider(winterEvening))!;

        Assert.Equal(winterEvening, readBack);
        Assert.Equal(TimeSpan.Zero, readBack.Offset);
    }
}
