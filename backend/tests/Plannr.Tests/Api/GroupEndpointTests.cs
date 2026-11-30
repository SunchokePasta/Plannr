using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Plannr.Api.Contracts;
using Plannr.Api.Models;
using Plannr.Api.Services;
using Plannr.Data.Entities;
using Plannr.Services.DTOs;
using Plannr.Tests.Data;
using Plannr.Tests.Diagnostics;

namespace Plannr.Tests.Api;

/// <summary>R3.2: the group endpoints through the real server and MySQL, as several users.</summary>
[Trait("Category", TestDatabase.Category)]
[Collection(ErrorReferenceCollection.Name)]
public sealed class GroupEndpointTests(ApiServer server) : IClassFixture<ApiServer>
{
    private static readonly JsonSerializerOptions Json = ServerJson();

    private static JsonSerializerOptions ServerJson()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        PlannrJson.Configure(options);
        return options;
    }

    private readonly HttpClient _client = server.Factory.CreateClient();

    private sealed record User(string Id, string AccessToken);

    private static async Task<User> NewUserAsync(HttpClient client, string displayName = "Sam")
    {
        var email = $"{Guid.NewGuid():N}@example.test";
        var register = await client.PostAsJsonAsync("/api/v1/auth/register", new { email, password = "correct horse battery", displayName });
        var tokens = (await register.Content.ReadFromJsonAsync<TokenResponse>(Json))!;
        var me = await SendAsync(client, HttpMethod.Get, "/api/v1/me", tokens.AccessToken);
        return new User((await me.Content.ReadFromJsonAsync<MeResponse>(Json))!.Id, tokens.AccessToken);
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, string? accessToken, object? body = null)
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

        return await client.SendAsync(request);
    }

    private Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, User? user, object? body = null) =>
        SendAsync(_client, method, path, user?.AccessToken, body);

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response) => (await response.Content.ReadFromJsonAsync<T>(Json))!;

    private async Task<GroupResponse> CreateGroupAsync(User owner, string name = "Uni friends") =>
        await ReadAsync<GroupResponse>(await SendAsync(HttpMethod.Post, "/api/v1/groups", owner, new { name }));

    private Task<HttpResponseMessage> JoinAsync(User user, string inviteCode) =>
        SendAsync(HttpMethod.Post, "/api/v1/groups/join", user, new { inviteCode });

    [Fact]
    public async Task MakingAGroup_Is201_WithYouAsOwner_AndACode()
    {
        var you = await NewUserAsync(_client);

        var response = await SendAsync(HttpMethod.Post, "/api/v1/groups", you, new { name = "  Uni friends " });
        var group = await ReadAsync<GroupResponse>(response);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal($"/api/v1/groups/{group.Id}", response.Headers.Location?.ToString());
        Assert.Equal(("Uni friends", GroupRole.Owner, 8), (group.Name, group.YourRole, group.InviteCode.Length));
        Assert.Equal([(you.Id, "Sam", GroupRole.Owner)], group.Members.Select(m => (m.UserId, m.DisplayName, m.Role)));
    }

    [Theory]
    [InlineData("", "Give the group a name.")]
    [InlineData("   ", "Give the group a name.")]
    [InlineData("This name is far too long for a group of friends to have", "Group names are 50 characters at most.")]
    public async Task ABadName_Is400_WithItsMessage(string name, string message)
    {
        var response = await SendAsync(HttpMethod.Post, "/api/v1/groups", await NewUserAsync(_client), new { name });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(message, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task AFriendJoinsWithTheCode_AndBothSeeEachOther_ButNoEmails()
    {
        var you = await NewUserAsync(_client, "Sam");
        var friend = await NewUserAsync(_client, "Alex");
        var group = await CreateGroupAsync(you);

        var joined = await JoinAsync(friend, group.InviteCode.ToLowerInvariant());
        var json = await (await SendAsync(HttpMethod.Get, $"/api/v1/groups/{group.Id}", you)).Content.ReadAsStringAsync();
        var seen = JsonSerializer.Deserialize<GroupResponse>(json, Json)!;

        Assert.Equal(HttpStatusCode.OK, joined.StatusCode);
        Assert.Equal(GroupRole.Member, (await ReadAsync<GroupResponse>(joined)).YourRole);
        Assert.Equal(["Sam", "Alex"], seen.Members.Select(m => m.DisplayName));
        Assert.DoesNotContain("@example.test", json);
    }

    [Fact]
    public async Task JoiningAgain_JustSaysOk()
    {
        var group = await CreateGroupAsync(await NewUserAsync(_client));
        var friend = await NewUserAsync(_client);
        await JoinAsync(friend, group.InviteCode);

        var again = await JoinAsync(friend, group.InviteCode);

        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(2, (await ReadAsync<GroupResponse>(again)).Members.Count);
    }

    [Fact]
    public async Task AnUnknownCode_Is404()
    {
        var response = await JoinAsync(await NewUserAsync(_client), "ZZZZZZZZ");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("We couldn't find that invite code.", (await ReadAsync<ApiErrorResponse>(response)).Message);
    }

    [Fact]
    public async Task YourGroups_ListOnlyYours()
    {
        var you = await NewUserAsync(_client);
        var mine = await CreateGroupAsync(you, "Brunch");
        await CreateGroupAsync(await NewUserAsync(_client), "Not yours");

        var list = await ReadAsync<List<GroupSummaryResponse>>(await SendAsync(HttpMethod.Get, "/api/v1/groups", you));

        Assert.Equal([new GroupSummaryResponse(mine.Id, "Brunch", GroupRole.Owner, 1)], list);
    }

    [Fact]
    public async Task AGroupYoureNotIn_AndAMissingOne_GetTheSame404()
    {
        var group = await CreateGroupAsync(await NewUserAsync(_client));
        var stranger = await NewUserAsync(_client);

        var notYours = await SendAsync(HttpMethod.Get, $"/api/v1/groups/{group.Id}", stranger);
        var missing = await SendAsync(HttpMethod.Get, "/api/v1/groups/999999999", stranger);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (notYours.StatusCode, missing.StatusCode));
        Assert.Equal("We couldn't find that group.", (await ReadAsync<ApiErrorResponse>(notYours)).Message);
    }

    [Fact]
    public async Task AMemberRemovingSomeone_Is403_TheOwnerRemovingThem_Is204()
    {
        var owner = await NewUserAsync(_client);
        var member = await NewUserAsync(_client);
        var other = await NewUserAsync(_client);
        var group = await CreateGroupAsync(owner);
        await JoinAsync(member, group.InviteCode);
        await JoinAsync(other, group.InviteCode);

        var byMember = await SendAsync(HttpMethod.Delete, $"/api/v1/groups/{group.Id}/members/{other.Id}", member);
        var byOwner = await SendAsync(HttpMethod.Delete, $"/api/v1/groups/{group.Id}/members/{other.Id}", owner);
        var again = await SendAsync(HttpMethod.Delete, $"/api/v1/groups/{group.Id}/members/{other.Id}", owner);

        Assert.Equal(HttpStatusCode.Forbidden, byMember.StatusCode);
        Assert.Equal("Only the group's owner can remove people.", (await ReadAsync<ApiErrorResponse>(byMember)).Message);
        Assert.Equal((HttpStatusCode.NoContent, HttpStatusCode.NoContent), (byOwner.StatusCode, again.StatusCode));
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"/api/v1/groups/{group.Id}", other)).StatusCode);
    }

    [Fact]
    public async Task WhenTheOwnerLeaves_TheEarliestJoinerIsOwner()
    {
        var owner = await NewUserAsync(_client);
        var earliest = await NewUserAsync(_client);
        var group = await CreateGroupAsync(owner);
        await JoinAsync(earliest, group.InviteCode);
        await JoinAsync(await NewUserAsync(_client), group.InviteCode);

        var left = await SendAsync(HttpMethod.Delete, $"/api/v1/groups/{group.Id}/members/{owner.Id}", owner);
        var seen = await ReadAsync<GroupResponse>(await SendAsync(HttpMethod.Get, $"/api/v1/groups/{group.Id}", earliest));

        Assert.Equal(HttpStatusCode.NoContent, left.StatusCode);
        Assert.Equal(GroupRole.Owner, seen.YourRole);
        Assert.Equal(2, seen.Members.Count);
    }

    [Fact]
    public async Task ANewCode_IsTheOwnersAlone_AndTheOldOneStopsWorking()
    {
        var owner = await NewUserAsync(_client);
        var member = await NewUserAsync(_client);
        var group = await CreateGroupAsync(owner);
        await JoinAsync(member, group.InviteCode);

        var byMember = await SendAsync(HttpMethod.Post, $"/api/v1/groups/{group.Id}/invite-code", member);
        var byStranger = await SendAsync(HttpMethod.Post, $"/api/v1/groups/{group.Id}/invite-code", await NewUserAsync(_client));
        var byOwner = await SendAsync(HttpMethod.Post, $"/api/v1/groups/{group.Id}/invite-code", owner);
        var newCode = (await ReadAsync<InviteCodeResponse>(byOwner)).InviteCode;

        Assert.Equal((HttpStatusCode.Forbidden, HttpStatusCode.NotFound, HttpStatusCode.OK), (byMember.StatusCode, byStranger.StatusCode, byOwner.StatusCode));
        Assert.Equal(HttpStatusCode.NotFound, (await JoinAsync(await NewUserAsync(_client), group.InviteCode)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await JoinAsync(await NewUserAsync(_client), newCode)).StatusCode);
    }

    [Fact]
    public async Task AFullGroup_Is409()
    {
        // A server of its own with a small group limit.
        await using var factory = server.Factory.WithWebHostBuilder(builder => builder.UseSetting("Groups:MaxMembers", "2"));
        var client = factory.CreateClient();
        var owner = await NewUserAsync(client);
        var group = await ReadAsync<GroupResponse>(await SendAsync(client, HttpMethod.Post, "/api/v1/groups", owner.AccessToken, new { name = "Pair" }));
        await SendAsync(client, HttpMethod.Post, "/api/v1/groups/join", (await NewUserAsync(client)).AccessToken, new { inviteCode = group.InviteCode });

        var refused = await SendAsync(client, HttpMethod.Post, "/api/v1/groups/join", (await NewUserAsync(client)).AccessToken, new { inviteCode = group.InviteCode });

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal("This group is full (2 people).", (await ReadAsync<ApiErrorResponse>(refused)).Message);
    }

    [Fact]
    public async Task WhenTheJoinAllowanceRunsOut_JoiningIs429_WithItsOwnMessage()
    {
        await using var factory = server.Factory.WithWebHostBuilder(builder => builder
            .UseSetting("Groups:JoinAllowance", "3")
            .UseSetting("Groups:JoinRefillSeconds", "3600"));
        var client = factory.CreateClient();
        var you = await NewUserAsync(client);

        var statuses = new List<HttpStatusCode>();
        for (var attempt = 0; attempt < 4; attempt++)
        {
            statuses.Add((await SendAsync(client, HttpMethod.Post, "/api/v1/groups/join", you.AccessToken, new { inviteCode = "ZZZZZZZZ" })).StatusCode);
        }

        var refused = await SendAsync(client, HttpMethod.Post, "/api/v1/groups/join", you.AccessToken, new { inviteCode = "ZZZZZZZZ" });
        var sharing = await SendAsync(client, HttpMethod.Post, "/api/v1/captures", you.AccessToken, new { sharedText = $"https://example.test/{Guid.NewGuid():N}" });

        Assert.Equal(new[] { HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.TooManyRequests }, statuses);
        Assert.Equal(Allowances.JoinTooManyMessage, (await ReadAsync<ApiErrorResponse>(refused)).Message);
        Assert.Equal(HttpStatusCode.Accepted, sharing.StatusCode);
    }

    [Fact]
    public async Task Groups_NeedALogin() =>
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, "/api/v1/groups", user: null)).StatusCode);
}
