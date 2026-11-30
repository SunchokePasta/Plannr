using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plannr.Api.Contracts;
using Plannr.Api.Models;
using Plannr.Data.Repositories;
using Plannr.Services.DTOs;
using Plannr.Tests.Data;
using Plannr.Tests.Diagnostics;

namespace Plannr.Tests.Api;

/// <summary>S5: the card endpoints through the real server and MySQL, as two different users.</summary>
[Trait("Category", TestDatabase.Category)]
[Collection(ErrorReferenceCollection.Name)]
public sealed class CardEndpointTests(ApiServer server) : IClassFixture<ApiServer>
{
    private static readonly JsonSerializerOptions Json = ServerJson();

    /// <summary>Read and write as the server does: web defaults, enums as names.</summary>
    private static JsonSerializerOptions ServerJson()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        PlannrJson.Configure(options);
        return options;
    }

    /// <summary>7pm on a summer Saturday, UK time.</summary>
    private static readonly DateTimeOffset SummerEvening = new(2026, 7, 18, 19, 0, 0, TimeSpan.FromHours(1));

    private readonly HttpClient _client = server.Factory.CreateClient();

    private sealed record User(string Id, string AccessToken);

    private async Task<User> NewUserAsync()
    {
        var email = $"{Guid.NewGuid():N}@example.test";
        var register = await _client.PostAsJsonAsync("/api/v1/auth/register", new { email, password = "correct horse battery", displayName = "Sam" });
        var tokens = (await register.Content.ReadFromJsonAsync<TokenResponse>(Json))!;
        var me = await SendAsync(HttpMethod.Get, "/api/v1/me", tokens.AccessToken);
        return new User((await me.Content.ReadFromJsonAsync<MeResponse>(Json))!.Id, tokens.AccessToken);
    }

    /// <summary>A card as a worker would have made it, flagged on its price, end and address.</summary>
    private async Task<long> AddCardAsync(User user, string title = "Thrift Market")
    {
        await using var scope = server.Factory.Services.CreateAsyncScope();
        var capture = await scope.ServiceProvider.GetRequiredService<ICaptureRepository>().AddCaptureAsync(user.Id, new Uri("https://example.test/market"));
        return await scope.ServiceProvider.GetRequiredService<ICardRepository>().AddCardFromDraftAsync(capture.Id, user.Id, new CardDraft
        {
            SourceUrl = new Uri("https://example.test/market"),
            SourceType = SourceType.WebPage,
            Title = title,
            StartsAt = SummerEvening,
            StartTimeKnown = true,
            LocationName = "Hammersmith Town Hall",
            PriceMinPence = 0,
            Currency = "GBP",
            Category = "markets",
            Flags = [new FieldFlag(CardField.Price, FlagReason.Uncertain, 0.4), new FieldFlag(CardField.EndsAt, FlagReason.Missing), new FieldFlag(CardField.Address, FlagReason.Missing)],
        });
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string? accessToken, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (accessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: Json);
        }

        return await _client.SendAsync(request);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response) => (await response.Content.ReadFromJsonAsync<T>(Json))!;

    private async Task<CardResponse> GetCardAsync(User user, long cardId) =>
        await ReadAsync<CardResponse>(await SendAsync(HttpMethod.Get, $"/api/v1/cards/{cardId}", user.AccessToken));

    /// <summary>The edit screen as the card stands, with the changes the test makes.</summary>
    private static UpdateCardRequest EditOf(CardResponse card) => new(
        card.Title, card.Description, card.StartsAt, card.StartTimeKnown, card.EndsAt, card.EndTimeKnown,
        card.LocationName, card.Address, card.PriceMinPence, card.PriceMaxPence, card.Currency, card.Category, []);

    [Fact]
    public async Task TheWishlist_ShowsOnlyYourCards_NewestFirst_WithFlags()
    {
        var you = await NewUserAsync();
        var someoneElse = await NewUserAsync();
        var older = await AddCardAsync(you, "Older");
        var newer = await AddCardAsync(you, "Newer");
        await AddCardAsync(someoneElse, "Not yours");

        var response = await SendAsync(HttpMethod.Get, "/api/v1/cards", you.AccessToken);
        var wishlist = await ReadAsync<List<CardResponse>>(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new[] { newer, older }, wishlist.Select(c => c.Id));
        Assert.All(wishlist, c => Assert.Equal(3, c.Flags.Count));
    }

    [Fact]
    public async Task TheWishlist_NeedsALogin() =>
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, "/api/v1/cards", accessToken: null)).StatusCode);

    [Fact]
    public async Task ACard_ComesBackInUkTime()
    {
        var you = await NewUserAsync();
        var cardId = await AddCardAsync(you);

        var json = await (await SendAsync(HttpMethod.Get, $"/api/v1/cards/{cardId}", you.AccessToken)).Content.ReadAsStringAsync();

        Assert.Contains("\"startsAt\":\"2026-07-18T19:00:00+01:00\"", json);
    }

    [Fact]
    public async Task SomeoneElsesCard_AndAMissingCard_GetTheSame404()
    {
        var you = await NewUserAsync();
        var someoneElse = await NewUserAsync();
        var theirs = await AddCardAsync(someoneElse);

        var notYours = await SendAsync(HttpMethod.Get, $"/api/v1/cards/{theirs}", you.AccessToken);
        var missing = await SendAsync(HttpMethod.Get, "/api/v1/cards/999999999", you.AccessToken);

        Assert.Equal(HttpStatusCode.NotFound, notYours.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal("We couldn't find that card.", (await ReadAsync<ApiErrorResponse>(notYours)).Message);
        Assert.Equal("We couldn't find that card.", (await ReadAsync<ApiErrorResponse>(missing)).Message);
    }

    [Fact]
    public async Task AnEdit_ChangesFields_ClearsTheirFlags_AndKeepsTheOthers()
    {
        var you = await NewUserAsync();
        var cardId = await AddCardAsync(you);
        var before = await GetCardAsync(you, cardId);

        var response = await SendAsync(HttpMethod.Put, $"/api/v1/cards/{cardId}", you.AccessToken,
            EditOf(before) with { Title = "Thrift Market (summer)", PriceMinPence = 500 });
        var after = await ReadAsync<CardResponse>(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(("Thrift Market (summer)", 500), (after.Title, after.PriceMinPence));
        Assert.Equal(new[] { CardField.EndsAt, CardField.Address }.Order(), after.Flags.Select(f => f.Field).Order());
        Assert.True(after.UpdatedAt > before.UpdatedAt);
    }

    [Fact]
    public async Task TickingAFieldAsChecked_ClearsItsFlag_WithoutAChange()
    {
        var you = await NewUserAsync();
        var cardId = await AddCardAsync(you);
        var before = await GetCardAsync(you, cardId);

        var after = await ReadAsync<CardResponse>(await SendAsync(HttpMethod.Put, $"/api/v1/cards/{cardId}", you.AccessToken,
            EditOf(before) with { CheckedFields = [CardField.Address] }));

        Assert.Null(after.Address);
        Assert.DoesNotContain(after.Flags, f => f.Field == CardField.Address);
        Assert.Equal(2, after.Flags.Count);
    }

    [Fact]
    public async Task AnInvalidEdit_Is400_WithOurMessage()
    {
        var you = await NewUserAsync();
        var cardId = await AddCardAsync(you);
        var before = await GetCardAsync(you, cardId);

        var tooLong = await SendAsync(HttpMethod.Put, $"/api/v1/cards/{cardId}", you.AccessToken, EditOf(before) with { Title = new string('a', 201) });
        var endBeforeStart = await SendAsync(HttpMethod.Put, $"/api/v1/cards/{cardId}", you.AccessToken, EditOf(before) with { EndsAt = SummerEvening.AddHours(-1) });

        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Equal("Titles are 200 characters at most.", (await ReadAsync<ApiErrorResponse>(tooLong)).Message);
        Assert.Equal("The end can't be before the start.", (await ReadAsync<ApiErrorResponse>(endBeforeStart)).Message);
    }

    [Fact]
    public async Task APriceSentAsText_Is400_AndChangesNothing()
    {
        var you = await NewUserAsync();
        var cardId = await AddCardAsync(you);
        var json = JsonSerializer.Serialize(EditOf(await GetCardAsync(you, cardId)) with { PriceMinPence = 500 }, Json)
            .Replace("\"priceMinPence\":500", "\"priceMinPence\":\"500\"", StringComparison.Ordinal);
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/cards/{cardId}") { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", you.AccessToken);

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("That request wasn't in the right shape.", (await ReadAsync<ApiErrorResponse>(response)).Message);
        Assert.Equal(0, (await GetCardAsync(you, cardId)).PriceMinPence);
    }

    [Fact]
    public async Task EditingSomeoneElsesCard_Is404_AndChangesNothing()
    {
        var you = await NewUserAsync();
        var someoneElse = await NewUserAsync();
        var theirs = await AddCardAsync(someoneElse);
        var before = await GetCardAsync(someoneElse, theirs);

        var response = await SendAsync(HttpMethod.Put, $"/api/v1/cards/{theirs}", you.AccessToken, EditOf(before) with { Title = "Mine now" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("Thrift Market", (await GetCardAsync(someoneElse, theirs)).Title);
    }

    [Fact]
    public async Task Deleting_IsSafeToRepeat_AndLeavesOtherPeoplesCards()
    {
        var you = await NewUserAsync();
        var someoneElse = await NewUserAsync();
        var yours = await AddCardAsync(you);
        var theirs = await AddCardAsync(someoneElse);

        var first = await SendAsync(HttpMethod.Delete, $"/api/v1/cards/{yours}", you.AccessToken);
        var again = await SendAsync(HttpMethod.Delete, $"/api/v1/cards/{yours}", you.AccessToken);
        var notYours = await SendAsync(HttpMethod.Delete, $"/api/v1/cards/{theirs}", you.AccessToken);

        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, again.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, notYours.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"/api/v1/cards/{yours}", you.AccessToken)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, $"/api/v1/cards/{theirs}", someoneElse.AccessToken)).StatusCode);
    }
}
