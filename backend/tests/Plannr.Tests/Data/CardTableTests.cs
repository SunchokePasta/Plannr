using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Plannr.Data;
using Plannr.Data.Entities;
using Plannr.Services.DTOs;

namespace Plannr.Tests.Data;

/// <summary>S2: the cards, flags and captures tables against real MySQL (plannr_test).</summary>
[Trait("Category", TestDatabase.Category)]
[Collection(TestDatabase.Collection)]
public sealed class CardTableTests : IAsyncLifetime
{
    private ServiceProvider _services = null!;

    public async Task InitializeAsync() => _services = await TestDatabase.ServicesAsync();

    public async Task DisposeAsync() => await _services.DisposeAsync();

    /// <summary>A fresh scope per step, so what's read comes back from MySQL, not from an earlier context's memory.</summary>
    private async Task<T> InScopeAsync<T>(Func<PlannrDbContext, Task<T>> work)
    {
        await using var scope = _services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<PlannrDbContext>());
    }

    private Task InScopeAsync(Func<PlannrDbContext, Task> work) =>
        InScopeAsync(async db => { await work(db); return true; });

    /// <summary>A new user with one capture, each test its own, so tests can't see each other's rows.</summary>
    private Task<(string UserId, long CaptureId)> UserWithCaptureAsync() => InScopeAsync(async db =>
    {
        var userId = Guid.NewGuid().ToString();
        db.Users.Add(new PlannrUser { Id = userId, UserName = $"{userId}@example.test", Email = $"{userId}@example.test", DisplayName = "Sam" });
        var capture = new Capture { UserId = userId, SourceUrl = new Uri("https://example.test/market"), CreatedAt = DateTimeOffset.UtcNow };
        db.Captures.Add(capture);
        await db.SaveChangesAsync();
        return (userId, capture.Id);
    });

    private static ActivityCard Card(string userId, long captureId) => new()
    {
        UserId = userId,
        CaptureId = captureId,
        SourceType = SourceType.WebPage,
        SourceUrl = new Uri("https://example.test/market"),
        Title = "Thrift Market",
        Description = "Vintage clothes and records.",
        StartsAt = new DateTimeOffset(2026, 7, 18, 10, 0, 0, TimeSpan.FromHours(1)),
        StartTimeKnown = true,
        LocationName = "Hammersmith Town Hall",
        Address = "King Street, London W6 9JU",
        PriceMinPence = 0,
        Currency = "GBP",
        Category = "markets",
        UsedLlm = true,
        HasEventData = true,
        FetchedWith = FetchMethod.Http,
        CreatedAt = DateTimeOffset.UtcNow,
        UpdatedAt = DateTimeOffset.UtcNow,
        Flags = [new CardFieldFlag { Field = CardField.EndsAt, Reason = FlagReason.Missing }],
    };

    [Fact]
    public async Task ACardWithItsFlags_IsSavedAndReadBack()
    {
        var (userId, captureId) = await UserWithCaptureAsync();
        await InScopeAsync(db => { db.Cards.Add(Card(userId, captureId)); return db.SaveChangesAsync(); });

        var saved = await InScopeAsync(db => db.Cards.Include(c => c.Flags).SingleAsync(c => c.CaptureId == captureId));

        Assert.Equal("Thrift Market", saved.Title);
        Assert.Equal(new DateTimeOffset(2026, 7, 18, 10, 0, 0, TimeSpan.FromHours(1)), saved.StartsAt);
        Assert.Equal(0, saved.PriceMinPence);
        Assert.Equal("GBP", saved.Currency);
        Assert.True(saved.UsedLlm);
        Assert.True(saved.HasEventData);
        Assert.Equal(FetchMethod.Http, saved.FetchedWith);
        var flag = Assert.Single(saved.Flags);
        Assert.Equal((CardField.EndsAt, FlagReason.Missing), (flag.Field, flag.Reason));
    }

    [Fact]
    public async Task ASecondCardForTheSameCapture_IsRefused()
    {
        var (userId, captureId) = await UserWithCaptureAsync();
        await InScopeAsync(db => { db.Cards.Add(Card(userId, captureId)); return db.SaveChangesAsync(); });

        await Assert.ThrowsAsync<DbUpdateException>(() =>
            InScopeAsync(db => { db.Cards.Add(Card(userId, captureId)); return db.SaveChangesAsync(); }));
    }

    [Fact]
    public async Task ASummerDateOnlyCard_KeepsItsUkDate()
    {
        var (userId, captureId) = await UserWithCaptureAsync();
        var card = Card(userId, captureId);
        card.StartsAt = new DateTimeOffset(2026, 7, 18, 0, 0, 0, TimeSpan.FromHours(1));
        card.StartTimeKnown = false;
        await InScopeAsync(db => { db.Cards.Add(card); return db.SaveChangesAsync(); });

        var saved = await InScopeAsync(db => db.Cards.SingleAsync(c => c.CaptureId == captureId));

        Assert.Equal(card.StartsAt, saved.StartsAt);
        Assert.Equal(18, saved.StartsAt!.Value.Day);
    }

    [Fact]
    public async Task ACapturesCard_IsFoundThroughTheLink()
    {
        var (userId, captureId) = await UserWithCaptureAsync();
        var cardId = await InScopeAsync(async db =>
        {
            var card = Card(userId, captureId);
            db.Cards.Add(card);
            await db.SaveChangesAsync();
            return card.Id;
        });

        var capture = await InScopeAsync(db => db.Captures.Include(c => c.Card).SingleAsync(c => c.Id == captureId));

        Assert.Equal(cardId, capture.Card?.Id);
    }

    [Fact]
    public async Task DeletingAnAccount_DeletesItsCapturesCardsAndFlags()
    {
        var (userId, captureId) = await UserWithCaptureAsync();
        var cardId = await InScopeAsync(async db =>
        {
            var card = Card(userId, captureId);
            db.Cards.Add(card);
            await db.SaveChangesAsync();
            return card.Id;
        });

        await InScopeAsync(async db =>
        {
            db.Users.Remove(await db.Users.SingleAsync(u => u.Id == userId));
            await db.SaveChangesAsync();
        });

        await InScopeAsync(async db =>
        {
            Assert.False(await db.Captures.AnyAsync(c => c.Id == captureId));
            Assert.False(await db.Cards.AnyAsync(c => c.Id == cardId));
            Assert.False(await db.Set<CardFieldFlag>().AnyAsync(f => f.CardId == cardId));
        });
    }

    [Fact]
    public async Task TheMigrations_BuiltTheTestDatabase()
    {
        var (applied, pending) = await InScopeAsync(async db =>
            (await db.Database.GetAppliedMigrationsAsync(), await db.Database.GetPendingMigrationsAsync()));

        Assert.Contains(applied, m => m.EndsWith("_InitialCreate", StringComparison.Ordinal));
        Assert.Empty(pending);
    }
}
