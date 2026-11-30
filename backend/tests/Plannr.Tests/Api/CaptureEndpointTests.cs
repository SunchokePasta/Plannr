using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Plannr.Api.Contracts;
using Plannr.Api.Models;
using Plannr.Api.Services;
using Plannr.Data.Entities;
using Plannr.Data.Repositories;
using Plannr.Services.DTOs;
using Plannr.Tests.Data;
using Plannr.Tests.Diagnostics;

namespace Plannr.Tests.Api;

/// <summary>C3: sharing links through the real server and MySQL, as different users.</summary>
[Trait("Category", TestDatabase.Category)]
[Collection(ErrorReferenceCollection.Name)]
public sealed class CaptureEndpointTests(ApiServer server) : IClassFixture<ApiServer>
{
    private static readonly JsonSerializerOptions Json = ServerJson();

    private readonly HttpClient _client = server.Factory.CreateClient();

    private static JsonSerializerOptions ServerJson()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        PlannrJson.Configure(options);
        return options;
    }

    private sealed record User(string Id, string AccessToken);

    private static string NewLink() => $"https://example.test/event/{Guid.NewGuid():N}";

    private static async Task<User> NewUserAsync(HttpClient client)
    {
        var email = $"{Guid.NewGuid():N}@example.test";
        var register = await client.PostAsJsonAsync("/api/v1/auth/register", new { email, password = "correct horse battery", displayName = "Sam" });
        var tokens = (await register.Content.ReadFromJsonAsync<TokenResponse>(Json))!;
        using var me = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        me.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
        return new User((await (await client.SendAsync(me)).Content.ReadFromJsonAsync<MeResponse>(Json))!.Id, tokens.AccessToken);
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, User? user, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (user is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", user.AccessToken);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: Json);
        }

        return await client.SendAsync(request);
    }

    private Task<HttpResponseMessage> ShareAsync(User? user, string sharedText) =>
        SendAsync(_client, HttpMethod.Post, "/api/v1/captures", user, new { sharedText });

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response) => (await response.Content.ReadFromJsonAsync<T>(Json))!;

    private async Task<T> WithCapturesAsync<T>(Func<ICaptureRepository, ICardRepository, Task<T>> work)
    {
        await using var scope = server.Factory.Services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<ICaptureRepository>(), scope.ServiceProvider.GetRequiredService<ICardRepository>());
    }

    [Fact]
    public async Task ASharedLink_IsAcceptedAtOnce_AsAWaitingCapture()
    {
        var you = await NewUserAsync(_client);
        var link = NewLink();

        var response = await ShareAsync(you, $"Check this out! {link} #london");
        var capture = await ReadAsync<CaptureResponse>(response);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal($"/api/v1/captures/{capture.Id}", response.Headers.Location?.OriginalString);
        Assert.Equal((CaptureStatus.Waiting, new Uri(link)), (capture.Status, capture.SourceUrl));
        Assert.NotNull(await WithCapturesAsync((captures, _) => captures.GetUserCaptureAsync(capture.Id, you.Id)));
    }

    [Theory]
    [InlineData("Thrift Market on Saturday", "That doesn't contain a link. Share the page itself, or a screenshot of it.")]
    [InlineData("https://www.instagram.com/p/abc123/", "Instagram links aren't supported yet. Share a screenshot of the post instead.")]
    public async Task WhatCantBeRead_Is400_WithItsMessage(string sharedText, string message)
    {
        var response = await ShareAsync(await NewUserAsync(_client), sharedText);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(message, (await ReadAsync<ApiErrorResponse>(response)).Message);
    }

    [Fact]
    public async Task NothingShared_Is400_WithOurOwnMessage()
    {
        var response = await SendAsync(_client, HttpMethod.Post, "/api/v1/captures", await NewUserAsync(_client), new { });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Nothing was shared.", (await ReadAsync<ApiErrorResponse>(response)).Message);
    }

    [Fact]
    public async Task SharingNeedsALogin() =>
        Assert.Equal(HttpStatusCode.Unauthorized, (await ShareAsync(user: null, NewLink())).StatusCode);

    [Fact]
    public async Task TheSameLinkSharedTwiceWhileWaiting_IsOneCapture()
    {
        var you = await NewUserAsync(_client);
        var link = NewLink();

        var first = await ReadAsync<CaptureResponse>(await ShareAsync(you, link));
        var again = await ReadAsync<CaptureResponse>(await ShareAsync(you, $"Again: {link}"));

        Assert.Equal(first.Id, again.Id);
        Assert.Single(await ReadAsync<List<CaptureResponse>>(await SendAsync(_client, HttpMethod.Get, "/api/v1/captures", you)));
    }

    [Fact]
    public async Task ALinkSharedAgainAfterItFailed_IsANewCapture()
    {
        var you = await NewUserAsync(_client);
        var link = NewLink();
        var first = await ReadAsync<CaptureResponse>(await ShareAsync(you, link));
        await WithCapturesAsync((captures, _) => captures.MarkCaptureFailedAsync(first.Id, "We couldn't read this page.", "ab12cd34:01:01"));

        var again = await ReadAsync<CaptureResponse>(await ShareAsync(you, link));

        Assert.NotEqual(first.Id, again.Id);
    }

    [Fact]
    public async Task TheList_ShowsOnlyYourUnfinishedAndFailedCaptures_NewestFirst()
    {
        var you = await NewUserAsync(_client);
        var someoneElse = await NewUserAsync(_client);
        var done = await ReadAsync<CaptureResponse>(await ShareAsync(you, NewLink()));
        var failed = await ReadAsync<CaptureResponse>(await ShareAsync(you, NewLink()));
        var waiting = await ReadAsync<CaptureResponse>(await ShareAsync(you, NewLink()));
        await ShareAsync(someoneElse, NewLink());
        await WithCapturesAsync((captures, _) => captures.MarkCaptureDoneAsync(done.Id));
        await WithCapturesAsync((captures, _) => captures.MarkCaptureFailedAsync(failed.Id, "We couldn't read this page.", "ab12cd34:01:01"));

        var list = await ReadAsync<List<CaptureResponse>>(await SendAsync(_client, HttpMethod.Get, "/api/v1/captures", you));

        Assert.Equal(new[] { waiting.Id, failed.Id }, list.Select(c => c.Id));
        Assert.Equal("We couldn't read this page.", list[1].FailureMessage);
    }

    [Fact]
    public async Task SomeoneElsesCapture_Is404()
    {
        var you = await NewUserAsync(_client);
        var theirs = await ReadAsync<CaptureResponse>(await ShareAsync(await NewUserAsync(_client), NewLink()));

        var response = await SendAsync(_client, HttpMethod.Get, $"/api/v1/captures/{theirs.Id}", you);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("We couldn't find that capture.", (await ReadAsync<ApiErrorResponse>(response)).Message);
    }

    [Fact]
    public async Task RemovingAFailedCapture_Works_AndIsSafeToRepeat()
    {
        var you = await NewUserAsync(_client);
        var failed = await ReadAsync<CaptureResponse>(await ShareAsync(you, NewLink()));
        await WithCapturesAsync((captures, _) => captures.MarkCaptureFailedAsync(failed.Id, "We couldn't read this page.", "ab12cd34:01:01"));

        var first = await SendAsync(_client, HttpMethod.Delete, $"/api/v1/captures/{failed.Id}", you);
        var again = await SendAsync(_client, HttpMethod.Delete, $"/api/v1/captures/{failed.Id}", you);

        Assert.Equal((HttpStatusCode.NoContent, HttpStatusCode.NoContent), (first.StatusCode, again.StatusCode));
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(_client, HttpMethod.Get, $"/api/v1/captures/{failed.Id}", you)).StatusCode);
    }

    [Fact]
    public async Task RemovingACaptureThatMadeACard_LeavesTheCaptureAndTheCard()
    {
        var you = await NewUserAsync(_client);
        var capture = await ReadAsync<CaptureResponse>(await ShareAsync(you, NewLink()));
        var cardId = await WithCapturesAsync(async (captures, cards) =>
        {
            var id = await cards.AddCardFromDraftAsync(capture.Id, you.Id, new CardDraft { SourceUrl = capture.SourceUrl, SourceType = SourceType.WebPage, Title = "Thrift Market" });
            await captures.MarkCaptureDoneAsync(capture.Id);
            return id;
        });

        var response = await SendAsync(_client, HttpMethod.Delete, $"/api/v1/captures/{capture.Id}", you);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var kept = await ReadAsync<CaptureResponse>(await SendAsync(_client, HttpMethod.Get, $"/api/v1/captures/{capture.Id}", you));
        Assert.Equal((CaptureStatus.Done, cardId), (kept.Status, kept.CardId));
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(_client, HttpMethod.Get, $"/api/v1/cards/{cardId}", you)).StatusCode);
    }

    [Fact]
    public async Task WhenTheAllowanceRunsOut_SharingIs429_UntilItRefills()
    {
        // A server of its own with a small allowance, so the test doesn't need 50 shares.
        await using var factory = server.Factory.WithWebHostBuilder(builder => builder
            .UseSetting("Captures:ShareAllowance", "3")
            .UseSetting("Captures:ShareRefillSeconds", "3600"));
        var client = factory.CreateClient();
        var you = await NewUserAsync(client);

        var statuses = new List<HttpStatusCode>();
        for (var share = 0; share < 4; share++)
        {
            statuses.Add((await SendAsync(client, HttpMethod.Post, "/api/v1/captures", you, new { sharedText = NewLink() })).StatusCode);
        }

        var refused = await SendAsync(client, HttpMethod.Post, "/api/v1/captures", you, new { sharedText = NewLink() });
        var someoneElse = await SendAsync(client, HttpMethod.Post, "/api/v1/captures", await NewUserAsync(client), new { sharedText = NewLink() });

        Assert.Equal(new[] { HttpStatusCode.Accepted, HttpStatusCode.Accepted, HttpStatusCode.Accepted, HttpStatusCode.TooManyRequests }, statuses);
        Assert.Equal(Allowances.ShareTooManyMessage, (await ReadAsync<ApiErrorResponse>(refused)).Message);
        Assert.True(refused.Headers.RetryAfter is not null);
        Assert.Equal(HttpStatusCode.Accepted, someoneElse.StatusCode);
    }


    // ---- R2.1: sharing a screenshot ----

    /// <summary>A PNG as far as anyone can tell, different every time so tests don't share one.</summary>
    private static byte[] NewPng() => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. Guid.NewGuid().ToByteArray()];

    private async Task<HttpResponseMessage> ShareImageAsync(User? user, byte[] bytes, string contentType = "image/png")
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/captures/image");
        if (user is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", user.AccessToken);
        }

        var picture = new ByteArrayContent(bytes);
        picture.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        request.Content = new MultipartFormDataContent { { picture, "image", "screenshot.png" } };
        return await _client.SendAsync(request);
    }

    [Fact]
    public async Task AScreenshot_IsAccepted_AsAWaitingImageCapture_InTheWishlist()
    {
        var you = await NewUserAsync(_client);

        var shared = await ShareImageAsync(you, NewPng());

        Assert.Equal(HttpStatusCode.Accepted, shared.StatusCode);
        var capture = await ReadAsync<CaptureResponse>(shared);
        Assert.Equal(CaptureKind.Image, capture.Kind);
        Assert.Null(capture.SourceUrl);
        Assert.Equal(CaptureStatus.Waiting, capture.Status);

        var listed = await ReadAsync<List<CaptureResponse>>(await SendAsync(_client, HttpMethod.Get, "/api/v1/captures", you));
        Assert.Equal(capture.Id, Assert.Single(listed).Id);
    }

    [Fact]
    public async Task TheSameScreenshotTwice_IsOneCapture()
    {
        var you = await NewUserAsync(_client);
        var picture = NewPng();

        var first = await ReadAsync<CaptureResponse>(await ShareImageAsync(you, picture));
        var again = await ReadAsync<CaptureResponse>(await ShareImageAsync(you, picture));

        Assert.Equal(first.Id, again.Id);
    }

    [Fact]
    public async Task AFileThatIsntAPicture_Is400_WithItsMessage()
    {
        var you = await NewUserAsync(_client);

        var response = await ShareImageAsync(you, "%PDF-1.7 a document"u8.ToArray());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("That file isn't a screenshot Plannr can read. Share a PNG, JPEG or WebP image.",
            (await ReadAsync<ApiErrorResponse>(response)).Message);
    }

    [Fact]
    public async Task AScreenshotWithoutALogin_Is401() =>
        Assert.Equal(HttpStatusCode.Unauthorized, (await ShareImageAsync(null, NewPng())).StatusCode);
}
