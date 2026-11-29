using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Plannr.Api.Contracts;
using Plannr.Api.Notifications;
using Plannr.Data.Entities;
using Plannr.Tests.Data;
using Plannr.Tests.Diagnostics;

namespace Plannr.Tests.Api;

/// <summary>
/// C1: the live connection, through a real WebSocket to the server in memory,
/// with the token in the address as the app's client sends it.
/// </summary>
[Trait("Category", TestDatabase.Category)]
[Collection(ErrorReferenceCollection.Name)]
public sealed class LiveUpdateTests(ApiServer server) : IClassFixture<ApiServer>
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    private readonly HttpClient _client = server.Factory.CreateClient();

    private sealed record User(string Id, string AccessToken);

    private async Task<User> NewUserAsync()
    {
        var email = $"{Guid.NewGuid():N}@example.test";
        var register = await _client.PostAsJsonAsync("/api/v1/auth/register", new { email, password = "correct horse battery", displayName = "Sam" });
        var tokens = (await register.Content.ReadFromJsonAsync<TokenResponse>(JsonSerializerOptions.Web))!;
        using var me = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        me.Headers.Authorization = new("Bearer", tokens.AccessToken);
        var you = (await (await _client.SendAsync(me)).Content.ReadFromJsonAsync<MeResponse>(JsonSerializerOptions.Web))!;
        return new User(you.Id, tokens.AccessToken);
    }

    /// <summary>A connection to the hub; what arrives is kept as raw JSON, to check its names too.</summary>
    private async Task<(HubConnection Connection, TaskCompletionSource<JsonElement> Heard)> ConnectAsync(string? accessToken)
    {
        var address = new Uri(server.Factory.Server.BaseAddress, accessToken is null ? "hubs/updates" : $"hubs/updates?access_token={accessToken}");
        var connection = new HubConnectionBuilder()
            .WithUrl(address, options =>
            {
                options.Transports = HttpTransportType.WebSockets;
                options.SkipNegotiation = true;
                options.WebSocketFactory = async (context, cancellationToken) =>
                    await server.Factory.Server.CreateWebSocketClient().ConnectAsync(context.Uri, cancellationToken);
            })
            .Build();

        var heard = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On<JsonElement>("CaptureFinished", message => heard.TrySetResult(message));
        await connection.StartAsync();
        return (connection, heard);
    }

    private async Task TellAsync(Capture capture)
    {
        await using var scope = server.Factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<INotificationService>().CaptureFinishedAsync(capture);
    }

    private static Capture Done(User user) => new()
    {
        Id = 42, UserId = user.Id, SourceUrl = new Uri("https://example.test/market"), Status = CaptureStatus.Done,
        Card = new ActivityCard { Id = 9, UserId = user.Id, CaptureId = 42 },
    };

    [Fact]
    public async Task YourApp_HearsYourCaptureFinish()
    {
        var you = await NewUserAsync();
        var (connection, heard) = await ConnectAsync(you.AccessToken);
        await using var _ = connection;

        await TellAsync(Done(you));
        var message = await heard.Task.WaitAsync(Wait);

        Assert.Equal(42, message.GetProperty("captureId").GetInt64());
        Assert.Equal("done", message.GetProperty("status").GetString());
        Assert.Equal(9, message.GetProperty("cardId").GetInt64());
    }

    [Fact]
    public async Task AFailedCapture_CarriesItsMessageAndReference()
    {
        var you = await NewUserAsync();
        var (connection, heard) = await ConnectAsync(you.AccessToken);
        await using var _ = connection;

        await TellAsync(new Capture
        {
            Id = 43, UserId = you.Id, SourceUrl = new Uri("https://example.test/market"), Status = CaptureStatus.Failed,
            FailureMessage = "We couldn't read this page.", FailureReference = "ab12cd34:02:01",
        });
        var message = await heard.Task.WaitAsync(Wait);

        Assert.Equal("failed", message.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, message.GetProperty("cardId").ValueKind);
        Assert.Equal("We couldn't read this page.", message.GetProperty("failureMessage").GetString());
        Assert.Equal("ab12cd34:02:01", message.GetProperty("failureReference").GetString());
    }

    [Fact]
    public async Task SomeoneElsesApp_HearsNothing()
    {
        var you = await NewUserAsync();
        var someoneElse = await NewUserAsync();
        var (yours, youHeard) = await ConnectAsync(you.AccessToken);
        var (theirs, theyHeard) = await ConnectAsync(someoneElse.AccessToken);
        await using var _ = yours;
        await using var __ = theirs;

        await TellAsync(Done(you));
        await youHeard.Task.WaitAsync(Wait);

        // Yours has arrived, so theirs would have by now too.
        await Task.Delay(TimeSpan.FromMilliseconds(300));
        Assert.False(theyHeard.Task.IsCompleted);
    }

    [Fact]
    public async Task WithoutALogin_TheConnectionIsRefused() =>
        await Assert.ThrowsAnyAsync<Exception>(() => ConnectAsync(accessToken: null));
}
