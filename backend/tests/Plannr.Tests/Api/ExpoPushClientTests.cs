using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Plannr.Services.APIs;
using Plannr.Services.DependencyInjection;
using Plannr.Services.DTOs;
using Plannr.Services.Options;
using Plannr.Services.Services;
using Plannr.Tests.Retrieval;

namespace Plannr.Tests.Api;

/// <summary>R6.2: sending through Expo, against a stand-in, following Expo's own rules for batches, tickets and retries.</summary>
public sealed class ExpoPushClientTests
{
    private readonly FakeExpoPushApi _expo = new();
    private readonly FakeTimeProvider _time = new();

    private ExpoPushClient Client(int maxAttempts = 3) =>
        new(_expo, new ExpoOptions { MaxAttempts = maxAttempts }, _time, NullLogger<ExpoPushClient>.Instance);

    private static PushNotification Push(string token, string body = "Yas is going") =>
        new(token, "Thrift Market", body, new Dictionary<string, string> { ["type"] = "plan", ["planId"] = "7" });

    /// <summary>Runs a send, moving the fake clock on so its waits between tries pass at once.</summary>
    private async Task<IReadOnlyList<string>> SendAsync(ExpoPushClient client, IReadOnlyList<PushNotification> pushes)
    {
        var sending = client.SendAsync(pushes, CancellationToken.None);
        while (!sending.IsCompleted)
        {
            _time.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(5);
        }

        return await sending;
    }

    [Fact]
    public async Task ManyPushes_GoInBatchesOf100()
    {
        var pushes = Enumerable.Range(0, 250).Select(i => Push($"ExponentPushToken[{i}]")).ToList();

        await SendAsync(Client(), pushes);

        Assert.Equal([100, 100, 50], _expo.Batches.Select(b => b.Count));
        Assert.Equal(pushes.Select(p => p.Token), _expo.Messages.Select(m => m.To));
    }

    [Fact]
    public async Task AMessage_CarriesItsWordsAndData()
    {
        await SendAsync(Client(), [Push("ExponentPushToken[a]")]);

        var sent = Assert.Single(_expo.Messages);
        Assert.Equal(("Thrift Market", "Yas is going", "7"), (sent.Title, sent.Body, sent.Data["planId"]));
    }

    [Fact]
    public async Task ATokenExpoDoesntKnow_IsReturned_ByItsPositionInTheBatch()
    {
        _expo.DeadTokens.Add("ExponentPushToken[old]");

        var dead = await SendAsync(Client(), [Push("ExponentPushToken[a]"), Push("ExponentPushToken[old]"), Push("ExponentPushToken[b]")]);

        Assert.Equal(["ExponentPushToken[old]"], dead);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    public async Task ABusyOrFailingExpo_IsTriedAgain(HttpStatusCode status)
    {
        _expo.FailNext.Enqueue(status);

        await SendAsync(Client(), [Push("ExponentPushToken[a]")]);

        Assert.Equal(2, _expo.Calls);
        Assert.Single(_expo.Messages);
    }

    [Fact]
    public async Task A429_WaitsAsLongAsExpoAsks()
    {
        _expo.FailNext.Enqueue(HttpStatusCode.TooManyRequests);
        _expo.RetryAfter = TimeSpan.FromSeconds(20);
        var started = _time.GetUtcNow();

        await SendAsync(Client(), [Push("ExponentPushToken[a]")]);

        Assert.True(_time.GetUtcNow() - started >= TimeSpan.FromSeconds(20));
        Assert.Single(_expo.Messages);
    }

    [Fact]
    public async Task ARefusedRequest_IsNotTriedAgain()
    {
        _expo.FailNext.Enqueue(HttpStatusCode.BadRequest);

        var dead = await SendAsync(Client(), [Push("ExponentPushToken[a]")]);

        Assert.Equal(1, _expo.Calls);
        Assert.Empty(dead);
    }

    [Fact]
    public async Task AfterItsLastTry_ABatchIsDropped_AndTheNextStillGoes()
    {
        foreach (var _ in Enumerable.Range(0, 3))
        {
            _expo.FailNext.Enqueue(HttpStatusCode.ServiceUnavailable);
        }

        var pushes = Enumerable.Range(0, 101).Select(i => Push($"ExponentPushToken[{i}]")).ToList();
        await SendAsync(Client(maxAttempts: 3), pushes);

        Assert.Equal(4, _expo.Calls);
        Assert.Equal(["ExponentPushToken[100]"], _expo.Messages.Select(m => m.To));
    }

    [Fact]
    public async Task APushOverExposLimit_IsntSent()
    {
        await SendAsync(Client(), [Push("ExponentPushToken[big]", new string('x', ExpoPushClient.MaxPayloadBytes)), Push("ExponentPushToken[a]")]);

        Assert.Equal(["ExponentPushToken[a]"], _expo.Messages.Select(m => m.To));
    }

    // ---- the real Refit client, with a stand-in network ----

    private static async Task<HttpRequestMessage> SendThroughRefitAsync(ExpoOptions options)
    {
        HttpRequestMessage? seen = null;
        string? body = null;
        var services = new ServiceCollection().AddPlannrExpoPush(options);
        services.ConfigureAll<HttpClientFactoryOptions>(factory => factory.HttpMessageHandlerBuilderActions.Add(builder =>
            builder.PrimaryHandler = new StubHttpHandler(async (request, cancellationToken) =>
            {
                seen = request;
                body = await request.Content!.ReadAsStringAsync(cancellationToken);
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"data":[{"status":"ok","id":"x"}]}""", Encoding.UTF8, "application/json"),
                };
            })));
        await using var provider = services.BuildServiceProvider();

        var response = await provider.GetRequiredService<IExpoPushApi>().SendPushNotificationsAsync(
            [new ExpoPushMessage { To = "ExponentPushToken[a]", Title = "T", Body = "B" }]);

        Assert.Equal("ok", Assert.Single(response.Data).Status);
        Assert.StartsWith("""[{"to":"ExponentPushToken[a]","title":"T","body":"B","data":{}}]""", body);
        return seen!;
    }

    [Fact]
    public async Task TheRequest_GoesToExposSendAddress_AsAnArray_WithoutALoginByDefault()
    {
        var request = await SendThroughRefitAsync(new ExpoOptions());

        Assert.Equal(new Uri("https://exp.host/--/api/v2/push/send"), request.RequestUri);
        Assert.Null(request.Headers.Authorization);
    }

    [Fact]
    public async Task AnAccessToken_IsSentOnlyWhenSet()
    {
        var request = await SendThroughRefitAsync(new ExpoOptions { AccessToken = "test-token" });

        Assert.Equal(("Bearer", "test-token"), (request.Headers.Authorization!.Scheme, request.Headers.Authorization.Parameter));
    }
}
