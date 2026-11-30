using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Plannr.Api.Contracts;
using Plannr.Api.Models;
using Plannr.Api.Notifications;
using Plannr.Data;
using Plannr.Data.Entities;
using Plannr.Data.Repositories;
using Plannr.Services.DTOs;
using Plannr.Tests.Data;
using Plannr.Tests.Diagnostics;

namespace Plannr.Tests.Api;

/// <summary>
/// R6: registering a phone, logging out, and pushes through the real server
/// to Expo's stand-in, which every test server uses instead of Expo.
/// </summary>
[Trait("Category", TestDatabase.Category)]
[Collection(ErrorReferenceCollection.Name)]
public sealed class PushEndpointTests(ApiServer server) : IClassFixture<ApiServer>
{
    private static readonly DateTimeOffset Saturday = new(2030, 7, 20, 19, 0, 0, TimeSpan.FromHours(1));

    private static readonly JsonSerializerOptions Json = ServerJson();

    private static JsonSerializerOptions ServerJson()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        PlannrJson.Configure(options);
        return options;
    }

    private readonly HttpClient _client = server.Factory.CreateClient();

    private FakeExpoPushApi Expo => server.Factory.Expo;

    /// <summary>A user with one registered phone.</summary>
    private sealed record Person(string Id, string Name, string AccessToken, string RefreshToken, string Phone);

    private async Task<Person> NewPersonAsync(string name)
    {
        var tokens = await ReadAsync<TokenResponse>(await _client.PostAsJsonAsync("/api/v1/auth/register",
            new { email = $"{Guid.NewGuid():N}@example.test", password = "correct horse battery", displayName = name }));
        var me = await ReadAsync<MeResponse>(await SendAsync(HttpMethod.Get, "/api/v1/me", tokens.AccessToken));
        var phone = $"ExponentPushToken[{Guid.NewGuid():N}]";
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Put, "/api/v1/me/push-token", tokens.AccessToken, new { token = phone })).StatusCode);
        return new Person(me.Id, name, tokens.AccessToken, tokens.RefreshToken, phone);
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

    private async Task<long> AddCardAsync(string userId)
    {
        await using var scope = server.Factory.Services.CreateAsyncScope();
        var capture = await scope.ServiceProvider.GetRequiredService<ICaptureRepository>().AddCaptureAsync(userId, new Uri("https://example.test/market"));
        return await scope.ServiceProvider.GetRequiredService<ICardRepository>().AddCardFromDraftAsync(capture.Id, userId, new CardDraft
        {
            SourceUrl = new Uri("https://example.test/market"),
            SourceType = SourceType.WebPage,
            Title = "Thrift Market",
        });
    }

    private async Task<List<string>> GetPhonesAsync(string userId)
    {
        await using var scope = server.Factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<PlannrDbContext>().DeviceTokens.Where(t => t.UserId == userId).Select(t => t.Token).ToListAsync();
    }

    /// <summary>Org's group with Yas and Noa in it, and Org's plan sent to it.</summary>
    private async Task<(Person Org, Person Yas, Person Noa, long PlanId)> NewPlanAsync()
    {
        var org = await NewPersonAsync("Org");
        var yas = await NewPersonAsync("Yas");
        var noa = await NewPersonAsync("Noa");
        var group = await ReadAsync<GroupResponse>(await SendAsync(HttpMethod.Post, "/api/v1/groups", org.AccessToken, new { name = "Uni friends" }));
        await SendAsync(HttpMethod.Post, "/api/v1/groups/join", yas.AccessToken, new { inviteCode = group.InviteCode });
        await SendAsync(HttpMethod.Post, "/api/v1/groups/join", noa.AccessToken, new { inviteCode = group.InviteCode });
        var plan = await ReadAsync<PlanDetailsResponse>(await SendAsync(HttpMethod.Post, "/api/v1/plans", org.AccessToken,
            new { cardId = await AddCardAsync(org.Id), groupId = group.Id, startsAt = Saturday, startTimeKnown = true }));
        return (org, yas, noa, plan.Id);
    }

    [Theory]
    [InlineData("not a token")]
    [InlineData("ExponentPushToken[]")]
    [InlineData("ExponentPushToken[has space]")]
    public async Task AnythingButAnExpoPushAddress_Is400(string token)
    {
        var you = await NewPersonAsync("Sam");

        var response = await SendAsync(HttpMethod.Put, "/api/v1/me/push-token", you.AccessToken, new { token });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("That isn't a push address.", (await ReadAsync<ApiErrorResponse>(response)).Message);
    }

    [Fact]
    public async Task RegisteringAPhone_NeedsALogin() =>
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await SendAsync(HttpMethod.Put, "/api/v1/me/push-token", accessToken: null, new { token = "ExponentPushToken[abc]" })).StatusCode);

    [Fact]
    public async Task LoggingOut_WithThePhonesAddress_RemovesIt()
    {
        var you = await NewPersonAsync("Sam");

        var response = await _client.PostAsJsonAsync("/api/v1/auth/logout", new { refreshToken = you.RefreshToken, pushToken = you.Phone });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await GetPhonesAsync(you.Id));
    }

    [Fact]
    public async Task LoggingOut_WithSomeoneElsesRefreshToken_LeavesYourPhone()
    {
        var you = await NewPersonAsync("Sam");
        var someoneElse = await NewPersonAsync("Alex");

        await _client.PostAsJsonAsync("/api/v1/auth/logout", new { refreshToken = someoneElse.RefreshToken, pushToken = you.Phone });

        Assert.Equal([you.Phone], await GetPhonesAsync(you.Id));
    }

    [Fact]
    public async Task ANewPlan_IsPushedToTheMembersPhones_NotTheOrganisers()
    {
        var (org, yas, noa, _) = await NewPlanAsync();

        var toYas = await Expo.WaitForAsync(yas.Phone, m => m.Body.Contains("suggested", StringComparison.Ordinal));
        await Expo.WaitForAsync(noa.Phone, m => m.Body.Contains("suggested", StringComparison.Ordinal));

        Assert.Equal(("Uni friends", "Org suggested Thrift Market, Sat 20 Jul, 7pm"), (toYas.Title, toYas.Body));
        Assert.DoesNotContain(Expo.Messages, m => m.To == org.Phone);
    }

    [Fact]
    public async Task ANo_IsPushedToTheOrganiser_AndAGoingChangeIsntPushed()
    {
        var (org, yas, noa, planId) = await NewPlanAsync();

        await SendAsync(HttpMethod.Put, $"/api/v1/plans/{planId}/response", yas.AccessToken, new { answer = "yes" });
        await SendAsync(HttpMethod.Put, $"/api/v1/plans/{planId}/response", noa.AccessToken, new { answer = "no" });

        // Pushes are sent in order, so once Noa's has gone, Yas's would have too.
        await Expo.WaitForAsync(org.Phone, m => m.Body == "Noa can't make it");
        Assert.Contains(Expo.Messages, m => m.To == org.Phone && m.Body == "Yas is going");
        Assert.DoesNotContain(Expo.Messages, m => m.To == noa.Phone && m.Body.Contains("Yas", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ACardReady_IsPushedToItsOwner()
    {
        var you = await NewPersonAsync("Sam");
        var cardId = await AddCardAsync(you.Id);

        await using (var scope = server.Factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<INotificationService>().CaptureFinishedAsync(new Capture
            {
                Id = 1, UserId = you.Id, Status = CaptureStatus.Done, Card = new ActivityCard { Id = cardId, Title = "Thrift Market" },
            });
        }

        var push = await Expo.WaitForAsync(you.Phone);
        Assert.Equal(("Your card is ready", "Thrift Market", cardId.ToString(System.Globalization.CultureInfo.InvariantCulture)), (push.Title, push.Body, push.Data["cardId"]));
    }

    [Fact]
    public async Task APhoneExpoNoLongerKnows_IsForgotten()
    {
        var (org, yas, noa, planId) = await NewPlanAsync();
        await Expo.WaitForAsync(yas.Phone);
        Expo.DeadTokens.Add(yas.Phone);

        await SendAsync(HttpMethod.Post, $"/api/v1/plans/{planId}/confirm", org.AccessToken);
        await Expo.WaitForAsync(noa.Phone, m => m.Body.StartsWith("Confirmed", StringComparison.Ordinal));

        // The dead token was in the same batch as Noa's, and is deleted straight after it.
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while ((await GetPhonesAsync(yas.Id)).Count > 0 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(50);
        }

        Assert.Empty(await GetPhonesAsync(yas.Id));
        Assert.Equal([noa.Phone], await GetPhonesAsync(noa.Id));
    }

    [Fact]
    public async Task AFailingExpo_DoesntAffectTheRequest()
    {
        var (_, yas, _, planId) = await NewPlanAsync();
        foreach (var _ in Enumerable.Range(0, 10))
        {
            Expo.FailNext.Enqueue(HttpStatusCode.BadRequest);
        }

        try
        {
            var answered = await SendAsync(HttpMethod.Put, $"/api/v1/plans/{planId}/response", yas.AccessToken, new { answer = "yes" });

            Assert.Equal(HttpStatusCode.OK, answered.StatusCode);
            Assert.Equal(PlanAnswer.Yes, (await ReadAsync<PlanDetailsResponse>(answered)).YourAnswer);
        }
        finally
        {
            Expo.FailNext.Clear();
        }
    }
}
