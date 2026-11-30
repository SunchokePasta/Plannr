using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Plannr.Api.Contracts;
using Plannr.Api.Notifications;
using Plannr.Data.Entities;
using Plannr.Data.Repositories;
using Plannr.Services.DTOs;
using Plannr.Tests.Data;
using Plannr.Tests.Diagnostics;

namespace Plannr.Tests.Api;

/// <summary>
/// R5: who hears what, over real WebSockets to the server in memory, with
/// Org, Yas and Noa each connected. Messages on one connection arrive in the
/// order they were sent, so when a later message arrives, everything sent to
/// that person before it has arrived too: that's how the tests check that
/// someone heard nothing, without waiting and hoping.
/// </summary>
[Trait("Category", TestDatabase.Category)]
[Collection(ErrorReferenceCollection.Name)]
public sealed class LivePlanMessageTests(ApiServer server) : IClassFixture<ApiServer>
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private static readonly DateTimeOffset Saturday = new(2030, 7, 20, 19, 0, 0, TimeSpan.FromHours(1));

    private static readonly JsonSerializerOptions Json = ServerJson();

    private static readonly string[] MessageNames =
        ["PlanCreated", "PlanAnswered", "PlanGoingChanged", "PlanStatusChanged", "GroupMembersChanged"];

    private static JsonSerializerOptions ServerJson()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        PlannrJson.Configure(options);
        return options;
    }

    private readonly HttpClient _client = server.Factory.CreateClient();

    /// <summary>A user with an open app: every message they hear, in order, by name.</summary>
    private sealed class Person(string id, string name, string accessToken) : IAsyncDisposable
    {
        private readonly Lock _lock = new();
        private readonly List<(string Name, JsonElement Body)> _heard = [];
        private readonly SemaphoreSlim _arrived = new(0);

        public string Id { get; } = id;

        public string Name { get; } = name;

        public string AccessToken { get; } = accessToken;

        public HubConnection? Connection { get; set; }

        public List<(string Name, JsonElement Body)> Heard
        {
            get
            {
                lock (_lock)
                {
                    return [.. _heard];
                }
            }
        }

        public void Record(string name, JsonElement body)
        {
            lock (_lock)
            {
                _heard.Add((name, body));
            }

            _arrived.Release();
        }

        /// <summary>Waits until a message matching <paramref name="match"/> has arrived; then everything sent before it has too.</summary>
        public async Task<JsonElement> WaitForAsync(string name, Func<JsonElement, bool>? match = null)
        {
            var deadline = DateTime.UtcNow + Wait;
            while (true)
            {
                var found = Heard.FirstOrDefault(m => m.Name == name && (match is null || match(m.Body)));
                if (found.Name is not null)
                {
                    return found.Body;
                }

                var left = deadline - DateTime.UtcNow;
                if (left <= TimeSpan.Zero || !await _arrived.WaitAsync(left))
                {
                    throw new TimeoutException($"{Name} never heard {name}. Heard: {string.Join(", ", Heard.Select(m => m.Name))}.");
                }
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (Connection is not null)
            {
                await Connection.DisposeAsync();
            }

            _arrived.Dispose();
        }
    }

    private async Task<Person> ConnectAsync(string displayName)
    {
        var email = $"{Guid.NewGuid():N}@example.test";
        var register = await _client.PostAsJsonAsync("/api/v1/auth/register", new { email, password = "correct horse battery", displayName });
        var tokens = (await register.Content.ReadFromJsonAsync<TokenResponse>(Json))!;
        var me = await ReadAsync<MeResponse>(await SendAsync(HttpMethod.Get, "/api/v1/me", tokens.AccessToken));
        var person = new Person(me.Id, displayName, tokens.AccessToken);

        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(server.Factory.Server.BaseAddress, $"hubs/updates?access_token={tokens.AccessToken}"), options =>
            {
                options.Transports = HttpTransportType.WebSockets;
                options.SkipNegotiation = true;
                options.WebSocketFactory = async (context, cancellationToken) =>
                    await server.Factory.Server.CreateWebSocketClient().ConnectAsync(context.Uri, cancellationToken);
            })
            .Build();
        foreach (var name in MessageNames)
        {
            connection.On<JsonElement>(name, body => person.Record(name, body));
        }

        await connection.StartAsync();
        person.Connection = connection;
        return person;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string accessToken, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: Json);
        }

        return await _client.SendAsync(request);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response) => (await response.Content.ReadFromJsonAsync<T>(Json))!;

    private async Task<GroupResponse> CreateGroupAsync(Person owner) =>
        await ReadAsync<GroupResponse>(await SendAsync(HttpMethod.Post, "/api/v1/groups", owner.AccessToken, new { name = "Uni friends" }));

    private Task<HttpResponseMessage> JoinAsync(Person person, GroupResponse group) =>
        SendAsync(HttpMethod.Post, "/api/v1/groups/join", person.AccessToken, new { inviteCode = group.InviteCode });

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

    private async Task<long> SendPlanAsync(Person organiser, GroupResponse group) =>
        (await ReadAsync<PlanDetailsResponse>(await SendAsync(HttpMethod.Post, "/api/v1/plans", organiser.AccessToken,
            new { cardId = await AddCardAsync(organiser.Id), groupId = group.Id, startsAt = Saturday, startTimeKnown = true }))).Id;

    private Task<HttpResponseMessage> AnswerAsync(Person person, long planId, string answer) =>
        SendAsync(HttpMethod.Put, $"/api/v1/plans/{planId}/response", person.AccessToken, new { answer });

    private static string Text(JsonElement body, string property) => body.GetProperty(property).ToString();

    private static List<string> Names(Person person) => person.Heard.Select(m => m.Name).ToList();

    /// <summary>Org's group with Yas and Noa in it, everyone connected, the join messages already heard.</summary>
    private async Task<(Person Org, Person Yas, Person Noa, GroupResponse Group)> NewGroupAsync()
    {
        var org = await ConnectAsync("Org");
        var yas = await ConnectAsync("Yas");
        var noa = await ConnectAsync("Noa");
        var group = await CreateGroupAsync(org);
        await JoinAsync(yas, group);
        await JoinAsync(noa, group);
        await yas.WaitForAsync("GroupMembersChanged", m => Text(m, "userId") == noa.Id);
        return (org, yas, noa, group);
    }

    [Fact]
    public async Task ANewPlan_ReachesTheMembers_NotTheOrganiser()
    {
        var (org, yas, noa, group) = await NewGroupAsync();
        await using (org)
        await using (yas)
        await using (noa)
        {
            var planId = await SendPlanAsync(org, group);

            var heard = await yas.WaitForAsync("PlanCreated");
            await noa.WaitForAsync("PlanCreated");
            await AnswerAsync(yas, planId, "yes");
            await org.WaitForAsync("PlanAnswered");

            Assert.Equal((planId, "Uni friends", "Thrift Market", "Org"),
                (heard.GetProperty("planId").GetInt64(), Text(heard, "groupName"), Text(heard, "cardTitle"), Text(heard, "organiserName")));
            Assert.DoesNotContain("PlanCreated", Names(org));
        }
    }

    [Fact]
    public async Task Answers_TheOrganiserHearsAll_MembersHearOnlyWhenGoingChanges()
    {
        var (org, yas, noa, group) = await NewGroupAsync();
        await using (org)
        await using (yas)
        await using (noa)
        {
            var planId = await SendPlanAsync(org, group);
            await yas.WaitForAsync("PlanCreated");
            await noa.WaitForAsync("PlanCreated");

            await AnswerAsync(noa, planId, "no");
            await AnswerAsync(noa, planId, "no");
            await AnswerAsync(yas, planId, "yes");
            await AnswerAsync(yas, planId, "no");
            await SendAsync(HttpMethod.Post, $"/api/v1/plans/{planId}/confirm", org.AccessToken);

            // Each wait is the last message that person should get, so everything before it has arrived.
            await org.WaitForAsync("PlanAnswered", m => Text(m, "userId") == yas.Id && Text(m, "answer") == "no");
            await noa.WaitForAsync("PlanStatusChanged");
            await yas.WaitForAsync("PlanStatusChanged");

            var toOrg = org.Heard.Where(m => m.Name == "PlanAnswered").Select(m => (Text(m.Body, "displayName"), Text(m.Body, "answer")));
            Assert.Equal([("Noa", "no"), ("Yas", "yes"), ("Yas", "no")], toOrg);

            var toNoa = noa.Heard.Where(m => m.Name.StartsWith("Plan", StringComparison.Ordinal)).Select(m => (m.Name, m.Body.TryGetProperty("going", out var going) ? going.ToString() : ""));
            Assert.Equal([("PlanCreated", ""), ("PlanGoingChanged", "True"), ("PlanGoingChanged", "False"), ("PlanStatusChanged", "")], toNoa);

            // Yas hears nothing about Noa's no, or about their own answers.
            Assert.Equal(["PlanCreated", "PlanStatusChanged"], yas.Heard.Where(m => m.Name.StartsWith("Plan", StringComparison.Ordinal)).Select(m => m.Name));
            Assert.Equal("confirmed", Text(await yas.WaitForAsync("PlanStatusChanged"), "status"));
        }
    }

    [Fact]
    public async Task Joins_ReachTheOthers_AndJoiningAgainSendsNothing()
    {
        var org = await ConnectAsync("Org");
        var yas = await ConnectAsync("Yas");
        var noa = await ConnectAsync("Noa");
        await using (org)
        await using (yas)
        await using (noa)
        {
            var group = await CreateGroupAsync(org);
            await JoinAsync(yas, group);
            await JoinAsync(noa, group);
            await JoinAsync(yas, group);
            await SendAsync(HttpMethod.Delete, $"/api/v1/groups/{group.Id}/members/{noa.Id}", org.AccessToken);

            await yas.WaitForAsync("GroupMembersChanged", m => Text(m, "change") == "removed");
            await noa.WaitForAsync("GroupMembersChanged", m => Text(m, "change") == "removed");
            await org.WaitForAsync("GroupMembersChanged", m => Text(m, "userId") == noa.Id);

            var toYas = yas.Heard.Select(m => (Text(m.Body, "change"), Text(m.Body, "displayName")));
            Assert.Equal([("joined", "Noa"), ("removed", "Noa")], toYas);
            var toOrg = org.Heard.Select(m => (Text(m.Body, "change"), Text(m.Body, "displayName")));
            Assert.Equal([("joined", "Yas"), ("joined", "Noa")], toOrg.Take(2));
            Assert.Equal([("removed", "Noa")], noa.Heard.Select(m => (Text(m.Body, "change"), Text(m.Body, "displayName"))));
        }
    }

    [Fact]
    public async Task WhenTheOwnerLeaves_TheOthersHearItThenTheNewOwner()
    {
        var (org, yas, noa, group) = await NewGroupAsync();
        await using (org)
        await using (yas)
        await using (noa)
        {
            await SendAsync(HttpMethod.Delete, $"/api/v1/groups/{group.Id}/members/{org.Id}", org.AccessToken);

            await noa.WaitForAsync("GroupMembersChanged", m => Text(m, "change") == "ownerChanged");

            var toNoa = noa.Heard.Select(m => (Text(m.Body, "change"), Text(m.Body, "displayName")));
            Assert.Equal([("left", "Org"), ("ownerChanged", "Yas")], toNoa.TakeLast(2));
        }
    }

    [Fact]
    public async Task WhenAnOrganiserLeaves_TheirOpenPlansAreHeardAsCancelled()
    {
        var (org, yas, noa, group) = await NewGroupAsync();
        await using (org)
        await using (yas)
        await using (noa)
        {
            var planId = await SendPlanAsync(yas, group);
            await noa.WaitForAsync("PlanCreated");

            await SendAsync(HttpMethod.Delete, $"/api/v1/groups/{group.Id}/members/{yas.Id}", yas.AccessToken);

            var heard = await org.WaitForAsync("PlanStatusChanged");
            await noa.WaitForAsync("PlanStatusChanged");
            Assert.Equal((planId, "cancelled"), (heard.GetProperty("planId").GetInt64(), Text(heard, "status")));
            Assert.Contains(org.Heard, m => m.Name == "GroupMembersChanged" && Text(m.Body, "change") == "left");
        }
    }

    [Fact]
    public async Task AMessageThatCantBeSent_DoesntFailTheChange()
    {
        await using var factory = server.Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<INotificationService, BrokenNotifications>()));
        var client = factory.CreateClient();

        async Task<HttpResponseMessage> Send(HttpMethod method, string path, string token, object? body = null)
        {
            using var request = new HttpRequestMessage(method, path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Content = body is null ? null : JsonContent.Create(body, options: Json);
            return await client.SendAsync(request);
        }

        async Task<(string Id, string Token)> Register(string name)
        {
            var tokens = await ReadAsync<TokenResponse>(await client.PostAsJsonAsync("/api/v1/auth/register",
                new { email = $"{Guid.NewGuid():N}@example.test", password = "correct horse battery", displayName = name }));
            return ((await ReadAsync<MeResponse>(await Send(HttpMethod.Get, "/api/v1/me", tokens.AccessToken))).Id, tokens.AccessToken);
        }

        var org = await Register("Org");
        var yas = await Register("Yas");
        var group = await ReadAsync<GroupResponse>(await Send(HttpMethod.Post, "/api/v1/groups", org.Token, new { name = "Uni friends" }));
        var joined = await Send(HttpMethod.Post, "/api/v1/groups/join", yas.Token, new { inviteCode = group.InviteCode });
        var cardId = await AddCardAsync(org.Id);
        var sent = await Send(HttpMethod.Post, "/api/v1/plans", org.Token, new { cardId, groupId = group.Id, startsAt = Saturday, startTimeKnown = true });
        var planId = (await ReadAsync<PlanDetailsResponse>(sent)).Id;
        var answered = await Send(HttpMethod.Put, $"/api/v1/plans/{planId}/response", yas.Token, new { answer = "yes" });
        var seen = await ReadAsync<PlanDetailsResponse>(await Send(HttpMethod.Get, $"/api/v1/plans/{planId}", org.Token));

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.Created, HttpStatusCode.OK), (joined.StatusCode, sent.StatusCode, answered.StatusCode));
        Assert.Equal(["Org", "Yas"], seen.Going.Select(p => p.DisplayName));
    }

    /// <summary>A notifier whose every plan and group message fails, as a broken connection to other servers might.</summary>
    private sealed class BrokenNotifications : INotificationService
    {
        public Task CaptureFinishedAsync(Capture capture, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task PlanCreatedAsync(IReadOnlyList<string> userIds, PlanCreatedMessage message, CancellationToken cancellationToken = default) => Fail();

        public Task PlanAnsweredAsync(string organiserId, PlanAnsweredMessage message, CancellationToken cancellationToken = default) => Fail();

        public Task PlanGoingChangedAsync(IReadOnlyList<string> userIds, PlanGoingChangedMessage message, CancellationToken cancellationToken = default) => Fail();

        public Task PlanStatusChangedAsync(IReadOnlyList<string> userIds, PlanStatusChangedMessage message, CancellationToken cancellationToken = default) => Fail();

        public Task GroupMembersChangedAsync(IReadOnlyList<string> userIds, GroupMembersChangedMessage message, CancellationToken cancellationToken = default) => Fail();

        private static Task Fail() => Task.FromException(new InvalidOperationException("The live connection is down."));
    }
}
