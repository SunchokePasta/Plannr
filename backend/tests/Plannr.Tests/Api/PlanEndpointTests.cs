using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plannr.Api.Contracts;
using Plannr.Api.Models;
using Plannr.Data.Entities;
using Plannr.Data.Repositories;
using Plannr.Services.DTOs;
using Plannr.Tests.Data;
using Plannr.Tests.Diagnostics;

namespace Plannr.Tests.Api;

/// <summary>R4: the plan endpoints through the real server and MySQL, with three accounts.</summary>
[Trait("Category", TestDatabase.Category)]
[Collection(ErrorReferenceCollection.Name)]
public sealed class PlanEndpointTests(ApiServer server) : IClassFixture<ApiServer>
{
    private static readonly JsonSerializerOptions Json = ServerJson();

    /// <summary>A summer Saturday evening, far enough ahead never to have passed.</summary>
    private static readonly DateTimeOffset Saturday = new(2030, 7, 20, 19, 0, 0, TimeSpan.FromHours(1));

    private static JsonSerializerOptions ServerJson()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        PlannrJson.Configure(options);
        return options;
    }

    private readonly HttpClient _client = server.Factory.CreateClient();

    private sealed record User(string Id, string AccessToken);

    private async Task<User> NewUserAsync(string displayName)
    {
        var email = $"{Guid.NewGuid():N}@example.test";
        var register = await _client.PostAsJsonAsync("/api/v1/auth/register", new { email, password = "correct horse battery", displayName });
        var tokens = (await register.Content.ReadFromJsonAsync<TokenResponse>(Json))!;
        var me = await SendAsync(HttpMethod.Get, "/api/v1/me", tokens.AccessToken);
        return new User((await me.Content.ReadFromJsonAsync<MeResponse>(Json))!.Id, tokens.AccessToken);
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

    private Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, User? user, object? body = null) =>
        SendAsync(method, path, user?.AccessToken, body);

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response) => (await response.Content.ReadFromJsonAsync<T>(Json))!;

    private static async Task<string> MessageAsync(HttpResponseMessage response) => (await ReadAsync<ApiErrorResponse>(response)).Message;

    /// <summary>A card as a worker would have made it.</summary>
    private async Task<long> AddCardAsync(User user)
    {
        await using var scope = server.Factory.Services.CreateAsyncScope();
        var capture = await scope.ServiceProvider.GetRequiredService<ICaptureRepository>().AddCaptureAsync(user.Id, new Uri("https://example.test/market"));
        return await scope.ServiceProvider.GetRequiredService<ICardRepository>().AddCardFromDraftAsync(capture.Id, user.Id, new CardDraft
        {
            SourceUrl = new Uri("https://example.test/market"),
            SourceType = SourceType.WebPage,
            Title = "Thrift Market",
            LocationName = "Hammersmith Town Hall",
            Flags = [new FieldFlag(CardField.Price, FlagReason.Missing)],
        });
    }

    /// <summary>Org's card sent to a group with Yas and Noa in it.</summary>
    private async Task<(User Org, User Yas, User Noa, long CardId, long GroupId, PlanDetailsResponse Plan)> NewPlanAsync()
    {
        var org = await NewUserAsync("Org");
        var yas = await NewUserAsync("Yas");
        var noa = await NewUserAsync("Noa");
        var group = await ReadAsync<GroupResponse>(await SendAsync(HttpMethod.Post, "/api/v1/groups", org, new { name = "Uni friends" }));
        await SendAsync(HttpMethod.Post, "/api/v1/groups/join", yas, new { inviteCode = group.InviteCode });
        await SendAsync(HttpMethod.Post, "/api/v1/groups/join", noa, new { inviteCode = group.InviteCode });
        var cardId = await AddCardAsync(org);
        var sent = await SendAsync(HttpMethod.Post, "/api/v1/plans", org, new { cardId, groupId = group.Id, startsAt = Saturday, startTimeKnown = true });
        Assert.Equal(HttpStatusCode.Created, sent.StatusCode);
        return (org, yas, noa, cardId, group.Id, await ReadAsync<PlanDetailsResponse>(sent));
    }

    private Task<HttpResponseMessage> AnswerAsync(User user, long planId, string answer) =>
        SendAsync(HttpMethod.Put, $"/api/v1/plans/{planId}/response", user, new { answer });

    [Fact]
    public async Task SendingACard_Is201_WithTheCardInside_AndTheOrganiserGoing()
    {
        var (org, _, _, cardId, groupId, plan) = await NewPlanAsync();

        Assert.Equal((cardId, groupId, PlanStatus.Open, Saturday), (plan.Card.Id, plan.GroupId, plan.Status, plan.StartsAt));
        Assert.Equal("Thrift Market", plan.Card.Title);
        Assert.True(plan.YouAreOrganiser);
        Assert.Equal([(org.Id, "Org")], plan.Going.Select(p => (p.UserId, p.DisplayName)));
        Assert.Equal(["Yas", "Noa"], plan.Waiting!.Select(p => p.DisplayName));
    }

    [Fact]
    public async Task OnlyTheOrganiser_SeesTheNo()
    {
        var (org, yas, noa, _, _, plan) = await NewPlanAsync();
        await AnswerAsync(yas, plan.Id, "yes");
        await AnswerAsync(noa, plan.Id, "no");

        var byOrg = await ReadAsync<PlanDetailsResponse>(await SendAsync(HttpMethod.Get, $"/api/v1/plans/{plan.Id}", org));
        var byYasJson = await (await SendAsync(HttpMethod.Get, $"/api/v1/plans/{plan.Id}", yas)).Content.ReadAsStringAsync();
        var byYas = JsonSerializer.Deserialize<PlanDetailsResponse>(byYasJson, Json)!;

        Assert.Equal(["Org", "Yas"], byOrg.Going.Select(p => p.DisplayName));
        Assert.Equal(["Noa"], byOrg.NotGoing!.Select(p => p.DisplayName));
        Assert.Empty(byOrg.Waiting!);
        Assert.Equal(["Org", "Yas"], byYas.Going.Select(p => p.DisplayName));
        Assert.Null(byYas.NotGoing);
        Assert.Null(byYas.Waiting);
        Assert.DoesNotContain("Noa", byYasJson);
    }

    [Fact]
    public async Task AMemberConfirming_Is403_TheOrganiser_Is200_AndLateAnswersAre409()
    {
        var (org, yas, _, _, _, plan) = await NewPlanAsync();

        var byYas = await SendAsync(HttpMethod.Post, $"/api/v1/plans/{plan.Id}/confirm", yas);
        var byOrg = await SendAsync(HttpMethod.Post, $"/api/v1/plans/{plan.Id}/confirm", org);
        var late = await AnswerAsync(yas, plan.Id, "yes");

        Assert.Equal(HttpStatusCode.Forbidden, byYas.StatusCode);
        Assert.Equal("Only the plan's organiser can confirm it.", await MessageAsync(byYas));
        Assert.Equal(PlanStatus.Confirmed, (await ReadAsync<PlanDetailsResponse>(byOrg)).Status);
        Assert.Equal(HttpStatusCode.Conflict, late.StatusCode);
        Assert.Equal("This plan is already confirmed.", await MessageAsync(late));
    }

    [Fact]
    public async Task TheCard_IsntInMembersWishlists_OrOpenToThem()
    {
        var (_, yas, _, cardId, _, _) = await NewPlanAsync();

        var wishlist = await ReadAsync<List<CardResponse>>(await SendAsync(HttpMethod.Get, "/api/v1/cards", yas));

        Assert.Empty(wishlist);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"/api/v1/cards/{cardId}", yas)).StatusCode);
    }

    [Fact]
    public async Task DeletingTheCard_Is409WhileThePlanIsOpen_And204OnceCancelled()
    {
        var (org, _, _, cardId, _, plan) = await NewPlanAsync();

        var refused = await SendAsync(HttpMethod.Delete, $"/api/v1/cards/{cardId}", org);
        await SendAsync(HttpMethod.Post, $"/api/v1/plans/{plan.Id}/cancel", org);
        var deleted = await SendAsync(HttpMethod.Delete, $"/api/v1/cards/{cardId}", org);

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal("This card is in a plan; cancel the plan first.", await MessageAsync(refused));
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"/api/v1/plans/{plan.Id}", org)).StatusCode);
    }

    [Fact]
    public async Task AGroupsPlans_AreListed_ButNotToOutsiders()
    {
        var (_, yas, _, _, groupId, plan) = await NewPlanAsync();

        var list = await ReadAsync<List<PlanSummaryResponse>>(await SendAsync(HttpMethod.Get, $"/api/v1/groups/{groupId}/plans", yas));
        var outsider = await SendAsync(HttpMethod.Get, $"/api/v1/groups/{groupId}/plans", await NewUserAsync("Out"));
        var outsiderPlan = await SendAsync(HttpMethod.Get, $"/api/v1/plans/{plan.Id}", await NewUserAsync("Out"));

        Assert.Equal([(plan.Id, "Thrift Market", 1)], list.Select(p => (p.Id, p.CardTitle, p.GoingCount)));
        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (outsider.StatusCode, outsiderPlan.StatusCode));
        Assert.Equal("We couldn't find that plan.", await MessageAsync(outsiderPlan));
    }

    [Fact]
    public async Task SendingToAGroupYoureNotIn_OrSomeoneElsesCard_Is404()
    {
        var (_, yas, _, cardId, groupId, _) = await NewPlanAsync();
        var stranger = await NewUserAsync("Out");

        var notYourGroup = await SendAsync(HttpMethod.Post, "/api/v1/plans", stranger, new { cardId = await AddCardAsync(stranger), groupId, startsAt = Saturday, startTimeKnown = true });
        var notYourCard = await SendAsync(HttpMethod.Post, "/api/v1/plans", yas, new { cardId, groupId, startsAt = Saturday, startTimeKnown = true });

        Assert.Equal("We couldn't find that group.", await MessageAsync(notYourGroup));
        Assert.Equal("We couldn't find that card.", await MessageAsync(notYourCard));
    }

    [Fact]
    public async Task APassedDate_Is400_WithItsMessage()
    {
        var (org, _, _, _, groupId, _) = await NewPlanAsync();
        var cardId = await AddCardAsync(org);

        var response = await SendAsync(HttpMethod.Post, "/api/v1/plans", org, new { cardId, groupId, startsAt = new DateTimeOffset(2020, 1, 1, 12, 0, 0, TimeSpan.Zero), startTimeKnown = true });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("That date has already passed.", await MessageAsync(response));
    }

    [Fact]
    public async Task SendingTheSameCardAgain_Is409()
    {
        var (org, _, _, cardId, groupId, _) = await NewPlanAsync();

        var again = await SendAsync(HttpMethod.Post, "/api/v1/plans", org, new { cardId, groupId, startsAt = Saturday, startTimeKnown = true });

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("This card already has an open plan in this group.", await MessageAsync(again));
    }

    [Fact]
    public async Task Plans_NeedALogin() =>
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, "/api/v1/plans/1", user: null)).StatusCode);
}
