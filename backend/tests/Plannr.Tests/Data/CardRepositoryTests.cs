using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Plannr.Data;
using Plannr.Data.Configurations;
using Plannr.Data.Entities;
using Plannr.Data.Repositories;
using Plannr.Services.DTOs;

namespace Plannr.Tests.Data;

/// <summary>S3.1: CardRepository against real MySQL (plannr_test).</summary>
[Trait("Category", TestDatabase.Category)]
[Collection(TestDatabase.Collection)]
public sealed class CardRepositoryTests : IAsyncLifetime
{
    private ServiceProvider _services = null!;

    public async Task InitializeAsync() => _services = await TestDatabase.ServicesAsync();

    public async Task DisposeAsync() => await _services.DisposeAsync();

    /// <summary>Each call gets its own request-sized scope, as the server would.</summary>
    private async Task<T> WithCardsAsync<T>(Func<ICardRepository, Task<T>> work)
    {
        await using var scope = _services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<ICardRepository>());
    }

    private async Task<T> WithDbAsync<T>(Func<PlannrDbContext, Task<T>> work)
    {
        await using var scope = _services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<PlannrDbContext>());
    }

    private Task<string> NewUserAsync() => WithDbAsync(async db =>
    {
        var id = Guid.NewGuid().ToString();
        db.Users.Add(new PlannrUser { Id = id, UserName = $"{id}@example.test", Email = $"{id}@example.test", DisplayName = "Sam" });
        await db.SaveChangesAsync();
        return id;
    });

    private Task<long> NewCaptureAsync(string userId) => WithDbAsync(async db =>
    {
        var capture = new Capture { UserId = userId, SourceUrl = new Uri("https://example.test/market"), CreatedAt = DateTimeOffset.UtcNow };
        db.Captures.Add(capture);
        await db.SaveChangesAsync();
        return capture.Id;
    });

    private static CardDraft Draft(string title = "Thrift Market") => new()
    {
        SourceUrl = new Uri("https://example.test/market"),
        SourceType = SourceType.WebPage,
        HasEventData = true,
        FetchedWith = FetchMethod.Http,
        UsedLlm = true,
        Title = title,
        Description = "Vintage clothes and records.",
        StartsAt = new DateTimeOffset(2026, 7, 18, 10, 0, 0, TimeSpan.FromHours(1)),
        StartTimeKnown = true,
        LocationName = "Hammersmith Town Hall",
        PriceMinPence = 0,
        Currency = "GBP",
        Category = "markets",
        Flags = [new FieldFlag(CardField.EndsAt, FlagReason.Missing), new FieldFlag(CardField.Price, FlagReason.Uncertain, 0.4)],
    };

    [Fact]
    public async Task ADraft_BecomesTheUsersCard_WithItsFlags()
    {
        var userId = await NewUserAsync();
        var captureId = await NewCaptureAsync(userId);

        var cardId = await WithCardsAsync(cards => cards.AddCardFromDraftAsync(captureId, userId, Draft()));
        var card = await WithCardsAsync(cards => cards.GetUserCardAsync(cardId, userId));

        Assert.NotNull(card);
        Assert.Equal(captureId, card.CaptureId);
        Assert.Equal("Thrift Market", card.Title);
        Assert.True(card.UsedLlm);
        Assert.Equal(FetchMethod.Http, card.FetchedWith);
        Assert.Equal(2, card.Flags.Count);
        Assert.Contains(card.Flags, f => f is { Field: CardField.Price, Reason: FlagReason.Uncertain, Confidence: 0.4 });
    }

    [Fact]
    public async Task ATitleThatsTooLong_IsCutToFit()
    {
        var userId = await NewUserAsync();
        var captureId = await NewCaptureAsync(userId);

        var cardId = await WithCardsAsync(cards => cards.AddCardFromDraftAsync(captureId, userId, Draft(string.Join(' ', Enumerable.Repeat("market", 60)))));
        var card = await WithCardsAsync(cards => cards.GetUserCardAsync(cardId, userId));

        Assert.True(card!.Title!.Length <= ActivityCardConfiguration.TitleMaxLength);
        Assert.EndsWith(TextFit.Ellipsis, card.Title);
    }

    [Fact]
    public async Task SavingACapturesCardTwice_KeepsTheFirst()
    {
        var userId = await NewUserAsync();
        var captureId = await NewCaptureAsync(userId);

        var first = await WithCardsAsync(cards => cards.AddCardFromDraftAsync(captureId, userId, Draft("First copy")));
        var second = await WithCardsAsync(cards => cards.AddCardFromDraftAsync(captureId, userId, Draft("Second copy")));

        Assert.Equal(first, second);
        var titles = await WithDbAsync(db => db.Cards.Where(c => c.CaptureId == captureId).Select(c => c.Title).ToListAsync());
        Assert.Equal(new[] { "First copy" }, titles);
    }

    [Fact]
    public async Task TwoCopiesOfAResultAtOnce_MakeOneCard()
    {
        var userId = await NewUserAsync();

        // A few rounds, so the two saves really do overlap at least once.
        for (var round = 0; round < 5; round++)
        {
            var captureId = await NewCaptureAsync(userId);

            var ids = await Task.WhenAll(
                Task.Run(() => WithCardsAsync(cards => cards.AddCardFromDraftAsync(captureId, userId, Draft()))),
                Task.Run(() => WithCardsAsync(cards => cards.AddCardFromDraftAsync(captureId, userId, Draft()))));

            Assert.Equal(ids[0], ids[1]);
            Assert.Equal(1, await WithDbAsync(db => db.Cards.CountAsync(c => c.CaptureId == captureId)));
        }
    }

    [Fact]
    public async Task TheWishlist_HasOnlyTheUsersCards_NewestFirst()
    {
        var userId = await NewUserAsync();
        var someoneElse = await NewUserAsync();
        var older = await WithCardsAsync(async cards => await cards.AddCardFromDraftAsync(await NewCaptureAsync(userId), userId, Draft("Older")));
        var newer = await WithCardsAsync(async cards => await cards.AddCardFromDraftAsync(await NewCaptureAsync(userId), userId, Draft("Newer")));
        await WithCardsAsync(async cards => await cards.AddCardFromDraftAsync(await NewCaptureAsync(someoneElse), someoneElse, Draft("Not yours")));

        var wishlist = await WithCardsAsync(cards => cards.GetUserCardsAsync(userId));

        Assert.Equal(new[] { newer, older }, wishlist.Select(c => c.Id));
        Assert.All(wishlist, c => Assert.NotEmpty(c.Flags));
    }

    [Fact]
    public async Task SomeoneElsesCard_IsNotFound()
    {
        var owner = await NewUserAsync();
        var someoneElse = await NewUserAsync();
        var cardId = await WithCardsAsync(async cards => await cards.AddCardFromDraftAsync(await NewCaptureAsync(owner), owner, Draft()));

        Assert.Null(await WithCardsAsync(cards => cards.GetUserCardAsync(cardId, someoneElse)));
    }

    [Fact]
    public async Task DeletingYourCard_RemovesItAndItsFlags_AndKeepsItsCapture()
    {
        var userId = await NewUserAsync();
        var captureId = await NewCaptureAsync(userId);
        var cardId = await WithCardsAsync(cards => cards.AddCardFromDraftAsync(captureId, userId, Draft()));

        Assert.True(await WithCardsAsync(cards => cards.DeleteUserCardAsync(cardId, userId)));

        Assert.Null(await WithCardsAsync(cards => cards.GetUserCardAsync(cardId, userId)));
        Assert.False(await WithDbAsync(db => db.Set<CardFieldFlag>().AnyAsync(f => f.CardId == cardId)));
        var capture = await WithDbAsync(db => db.Captures.Include(c => c.Card).SingleAsync(c => c.Id == captureId));
        Assert.Null(capture.Card);
    }

    [Fact]
    public async Task DeletingSomeoneElsesCard_DoesNothing()
    {
        var owner = await NewUserAsync();
        var someoneElse = await NewUserAsync();
        var cardId = await WithCardsAsync(async cards => await cards.AddCardFromDraftAsync(await NewCaptureAsync(owner), owner, Draft()));

        Assert.False(await WithCardsAsync(cards => cards.DeleteUserCardAsync(cardId, someoneElse)));
        Assert.NotNull(await WithCardsAsync(cards => cards.GetUserCardAsync(cardId, owner)));
    }
}
