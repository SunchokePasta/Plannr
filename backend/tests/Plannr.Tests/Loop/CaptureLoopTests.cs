using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Plannr.Api.Contracts;
using Plannr.Data;
using Plannr.Scraping.Retrieval;
using Plannr.Services.Diagnostics;
using Plannr.Services.DTOs;
using Plannr.Services.Exceptions;
using Plannr.Services.Interfaces;
using Plannr.Tests.Api;
using Plannr.Tests.Data;
using Plannr.Tests.HandOffs;
using Plannr.Worker.HandOffs;

namespace Plannr.Tests.Loop;

/// <summary>Runs after every other test, by itself: the worker here claims any waiting capture in plannr_test.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class WholeLoopCollection
{
    public const string Name = "Whole loop";
}

/// <summary>
/// C5: the whole of §3 at once. The real server and the real worker run in
/// memory, wired to each other: every request one makes to the other (the
/// nudge, the claim, the result) goes through the other's real pipeline,
/// shared-secret check and JSON, just without a network. Only the web page and
/// the AI are stand-ins; the extraction pipeline between them is the real one.
/// </summary>
[Trait("Category", TestDatabase.Category)]
[Collection(WholeLoopCollection.Name)]
public sealed class CaptureLoopTests : IAsyncLifetime
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(30);

    private static readonly JsonSerializerOptions Json = ServerJson();

    private const string EventPage = """
        <html><head><title>Thrift Market</title>
        <script type="application/ld+json">
        {"@context": "https://schema.org", "@type": "Event", "name": "Thrift Market",
         "startDate": "2027-07-17T10:00:00+01:00",
         "description": "Vintage clothes and records, every Saturday.",
         "location": {"@type": "Place", "name": "Hammersmith Town Hall", "address": "King Street, London W6 9JU"},
         "offers": {"@type": "Offer", "price": "0", "priceCurrency": "GBP"}}
        </script></head>
        <body><h1>Thrift Market</h1><p>Vintage clothes and records, every Saturday at Hammersmith Town Hall.</p></body></html>
        """;

    private WebApplicationFactory<Program> _server = null!;
    private WebApplicationFactory<JobLoop> _worker = null!;

    // What the stand-in web page does; a test can change it before sharing.
    private Func<Uri, FetchedPage> _page = url => new FetchedPage(url, 200, EventPage, FetchMethod.Http);

    private static JsonSerializerOptions ServerJson()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        PlannrJson.Configure(options);
        return options;
    }

    private sealed class StandInPage(Func<Uri, FetchedPage> answer) : IPageFetcher
    {
        public Task<FetchedPage> FetchAsync(Uri url, CancellationToken cancellationToken = default) => Task.FromResult(answer(url));
    }

    private sealed class StandInAi : ILlmExtractor
    {
        public Task<LlmCardFields> ExtractAsync(RetrievedContent content, CancellationToken cancellationToken = default) =>
            Task.FromResult(new LlmCardFields { Category = new LlmField("markets", 0.9) });
    }

    public async Task InitializeAsync()
    {
        var connectionString = await TestDatabase.ConnectionStringAsync();

        // Alone, so it can start from no captures at all.
        await using (var services = await TestDatabase.ServicesAsync())
        await using (var scope = services.CreateAsyncScope())
        {
            // Plans first: the database won't delete a card a plan points at (R4).
            var db = scope.ServiceProvider.GetRequiredService<PlannrDbContext>();
            await db.Plans.ExecuteDeleteAsync();
            await db.Captures.ExecuteDeleteAsync();
        }

        // The server, with its announcer on; its nudges go to the worker in memory.
        _server = new PlannrApiFactory(connectionString, runAnnouncer: true).WithWebHostBuilder(builder =>
        {
            builder.UseSetting("HandOffs:AnnouncementSweepSeconds", "2");
            builder.ConfigureTestServices(services => SendEverythingTo(services, () => _worker.Server.CreateHandler()));
        });

        // The worker: its real Program.cs (found through JobLoop, any public class of its project).
        // Its claims and results go to the server in memory.
        _worker = new WebApplicationFactory<JobLoop>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Worker:Secret", HandOffTestData.Secret);
            builder.UseSetting("Worker:SweepSeconds", "2");
            builder.UseSetting("Groq:ApiKey", "not-used-by-the-stand-in");
            builder.UseSetting("Retrieval:BrowserFallbackEnabled", "false");
            builder.ConfigureTestServices(services =>
            {
                SendEverythingTo(services, () => _server.Server.CreateHandler());
                services.AddSingleton<IPageFetcher>(new StandInPage(url => _page(url)));
                services.AddSingleton<ILlmExtractor>(new StandInAi());
            });
        });

        _ = _server.Server;
        _ = _worker.Server;
    }

    /// <summary>
    /// Every web request this program makes goes to the other one in memory,
    /// never out over the network. Refit sets each client's own handler after
    /// the general defaults, so this is added last of all (PostConfigureAll);
    /// otherwise the requests would reach whatever really listens on
    /// localhost:5043 or 5044, such as a copy you're running yourself.
    /// </summary>
    private static void SendEverythingTo(IServiceCollection services, Func<HttpMessageHandler> otherProgram) =>
        services.PostConfigureAll<HttpClientFactoryOptions>(factory =>
            factory.HttpMessageHandlerBuilderActions.Add(handlers => handlers.PrimaryHandler = otherProgram()));

    public async Task DisposeAsync()
    {
        await _worker.DisposeAsync();
        await _server.DisposeAsync();
        ErrorReference.Reset();
    }

    private sealed record User(string AccessToken);

    private async Task<User> SignUpAsync(HttpClient client)
    {
        var email = $"{Guid.NewGuid():N}@example.test";
        var register = await client.PostAsJsonAsync("/api/v1/auth/register", new { email, password = "correct horse battery", displayName = "Sam" });
        return new User((await register.Content.ReadFromJsonAsync<TokenResponse>(Json))!.AccessToken);
    }

    /// <summary>The live connection, as the app opens it: a WebSocket with the token in its address.</summary>
    private async Task<(HubConnection Connection, TaskCompletionSource<JsonElement> Heard)> ListenAsync(User user)
    {
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(_server.Server.BaseAddress, $"hubs/updates?access_token={user.AccessToken}"), options =>
            {
                options.Transports = HttpTransportType.WebSockets;
                options.SkipNegotiation = true;
                options.WebSocketFactory = async (context, cancellationToken) =>
                    await _server.Server.CreateWebSocketClient().ConnectAsync(context.Uri, cancellationToken);
            })
            .Build();

        var heard = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On<JsonElement>("CaptureFinished", message => heard.TrySetResult(message));
        await connection.StartAsync();
        return (connection, heard);
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, User user, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", user.AccessToken);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: Json);
        }

        return await client.SendAsync(request);
    }

    // TODO(R7.1): a TikTok link and a screenshot become cards; a whole group plan with two users (docs/guides/rest-of-server.md).
    [Fact]
    public async Task ASharedLink_BecomesACard_AndTheAppIsTold()
    {
        var client = _server.CreateClient();
        var you = await SignUpAsync(client);
        var (connection, heard) = await ListenAsync(you);
        await using var _ = connection;

        var shared = await SendAsync(client, HttpMethod.Post, "/api/v1/captures", you, new { sharedText = "Look at this! https://events.test/thrift-market" });
        Assert.Equal(HttpStatusCode.Accepted, shared.StatusCode);

        var message = await heard.Task.WaitAsync(Wait);
        Assert.Equal("done", message.GetProperty("status").GetString());

        var cardId = message.GetProperty("cardId").GetInt64();
        var card = (await (await SendAsync(client, HttpMethod.Get, $"/api/v1/cards/{cardId}", you)).Content.ReadFromJsonAsync<CardResponse>(Json))!;
        Assert.Equal("Thrift Market", card.Title);
        Assert.Equal(new DateTimeOffset(2027, 7, 17, 10, 0, 0, TimeSpan.FromHours(1)), card.StartsAt);
        Assert.Equal(TimeSpan.FromHours(1), card.StartsAt!.Value.Offset);
        Assert.Equal("Hammersmith Town Hall", card.LocationName);

        var placeholders = (await (await SendAsync(client, HttpMethod.Get, "/api/v1/captures", you)).Content.ReadFromJsonAsync<List<CaptureResponse>>(Json))!;
        Assert.Empty(placeholders);
    }

    [Fact]
    public async Task APageThatCantBeOpened_EndsFailed_AndTheAppIsTold()
    {
        _page = _ => throw new ContentUnavailableException("The stand-in page said 404.");
        var client = _server.CreateClient();
        var you = await SignUpAsync(client);
        var (connection, heard) = await ListenAsync(you);
        await using var _ = connection;

        await SendAsync(client, HttpMethod.Post, "/api/v1/captures", you, new { sharedText = "https://events.test/gone" });

        var message = await heard.Task.WaitAsync(Wait);
        Assert.Equal("failed", message.GetProperty("status").GetString());
        Assert.Equal("We couldn't open that link. You can fill the card in yourself.", message.GetProperty("failureMessage").GetString());
        Assert.False(string.IsNullOrEmpty(message.GetProperty("failureReference").GetString()));

        var placeholders = (await (await SendAsync(client, HttpMethod.Get, "/api/v1/captures", you)).Content.ReadFromJsonAsync<List<CaptureResponse>>(Json))!;
        Assert.Equal(Plannr.Data.Entities.CaptureStatus.Failed, Assert.Single(placeholders).Status);
    }
}
