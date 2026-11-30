using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Plannr.Services.Diagnostics;
using Plannr.Tests.Diagnostics;

namespace Plannr.Tests.Api;

/// <summary>The real server, started once, and the API description it serves (no database needed).</summary>
public sealed class ApiDescriptionServer : IAsyncLifetime
{
    public PlannrApiFactory Factory { get; } = new();

    public JsonNode Document { get; private set; } = null!;

    public async Task InitializeAsync() =>
        Document = JsonNode.Parse(await Factory.CreateClient().GetStringAsync("/openapi/v1.json"))!;

    public async Task DisposeAsync()
    {
        await Factory.DisposeAsync();
        ErrorReference.Reset();
    }
}

/// <summary>
/// S6: the API description the phone app's client is generated from. The
/// first test is the drift check: the copy saved in the repository must match
/// what the server describes now.
/// </summary>
[Collection(ErrorReferenceCollection.Name)]
public sealed class ApiDescriptionTests(ApiDescriptionServer server) : IClassFixture<ApiDescriptionServer>
{
    private const string SavedPath = "docs/api/plannr-api.json";

    /// <summary>Set to 1 to rewrite the saved copy from the server instead of comparing (docs/guides/server.md, S6).</summary>
    private const string UpdateSwitch = "PLANNR_UPDATE_API_DESCRIPTION";

    private JsonNode Paths => server.Document["paths"]!;

    private static string SavedFile()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(directory.FullName, "docs", "guides")))
        {
            directory = directory.Parent ?? throw new InvalidOperationException($"docs/ not found above {AppContext.BaseDirectory}.");
        }

        return Path.Combine(directory.FullName, SavedPath.Replace('/', Path.DirectorySeparatorChar));
    }

    [Fact]
    public void TheSavedApiDescription_MatchesTheServer()
    {
        var file = SavedFile();
        if (Environment.GetEnvironmentVariable(UpdateSwitch) == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, server.Document.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
            return;
        }

        Assert.True(File.Exists(file) && JsonNode.DeepEquals(JsonNode.Parse(File.ReadAllText(file)), server.Document),
            $"The API changed, so {SavedPath} is out of date. Update it with {UpdateSwitch}=1 (docs/guides/server.md, S6), and commit it with the change.");
    }

    [Fact]
    public void ItDescribesTheAppsEndpoints_AndNoneOfTheHandOffs()
    {
        var paths = Paths.AsObject().Select(p => p.Key).ToList();

        Assert.Equal(
            new[] { "/api/v1/auth/login", "/api/v1/auth/logout", "/api/v1/auth/refresh", "/api/v1/auth/register", "/api/v1/captures", "/api/v1/captures/{captureId}", "/api/v1/captures/image", "/api/v1/cards", "/api/v1/cards/{cardId}", "/api/v1/groups", "/api/v1/groups/{groupId}", "/api/v1/groups/{groupId}/invite-code", "/api/v1/groups/{groupId}/members/{userId}", "/api/v1/groups/{groupId}/plans", "/api/v1/groups/join", "/api/v1/me", "/api/v1/me/push-token", "/api/v1/plans", "/api/v1/plans/{planId}", "/api/v1/plans/{planId}/cancel", "/api/v1/plans/{planId}/confirm", "/api/v1/plans/{planId}/response" },
            paths.Order());
        Assert.DoesNotContain(paths, p => p.StartsWith("/internal", StringComparison.Ordinal));
    }

    [Fact]
    public void CardsAndMe_NeedTheLogin_AndSignUpDoesnt()
    {
        Assert.NotNull(Paths["/api/v1/cards"]!["get"]!["security"]);
        Assert.NotNull(Paths["/api/v1/me"]!["get"]!["security"]);
        Assert.NotNull(Paths["/api/v1/cards"]!["get"]!["responses"]!["401"]);
        Assert.Null(Paths["/api/v1/auth/register"]!["post"]!["security"]);
        Assert.Equal("bearer", (string?)server.Document["components"]!["securitySchemes"]!["Bearer"]!["scheme"]);
    }

    [Fact]
    public void Enums_AreNames_AsTheServerSendsThem()
    {
        var cardField = server.Document["components"]!["schemas"]!["CardField"]!["enum"]!.AsArray().Select(v => (string?)v).ToList();

        // camelCase, as PlannrJson writes them: "price", not "Price" or 5.
        Assert.Contains("price", cardField);
        Assert.Contains("title", cardField);
    }

    [Fact]
    public void GettingACard_DocumentsItsNotFound()
    {
        var notFound = Paths["/api/v1/cards/{cardId}"]!["get"]!["responses"]!["404"]!["content"]!["application/json"]!["schema"]!;

        Assert.EndsWith("ApiErrorResponse", (string?)notFound["$ref"]);
    }

    [Fact]
    public void TheRequestsLimits_AreDescribed()
    {
        var schemas = server.Document["components"]!["schemas"]!;

        Assert.Equal(4000, (int?)schemas["ShareRequest"]!["properties"]!["sharedText"]!["maxLength"]);
        Assert.Equal(50, (int?)schemas["RegisterRequest"]!["properties"]!["displayName"]!["maxLength"]);
        Assert.Equal("email", (string?)schemas["RegisterRequest"]!["properties"]!["email"]!["format"]);
        Assert.Equal("^[A-Z]{3}$", (string?)schemas["UpdateCardRequest"]!["properties"]!["currency"]!["pattern"]);
    }

    [Fact]
    public void Numbers_AreNumbersOnly()
    {
        var price = server.Document["components"]!["schemas"]!["UpdateCardRequest"]!["properties"]!["priceMinPence"]!;

        Assert.DoesNotContain("string", price["type"]!.AsArray().Select(t => (string?)t));
        Assert.Null(price["pattern"]);
    }

    [Fact]
    public void TheLiveMessage_IsDescribed_SoTheAppGetsItsTypeToo()
    {
        var message = server.Document["components"]!["schemas"]!["CaptureFinishedMessage"]!["properties"]!.AsObject().Select(p => p.Key);

        Assert.Equal(new[] { "captureId", "cardId", "failureMessage", "failureReference", "status" }, message.Order());
    }

    [Theory]
    [InlineData("PlanCreatedMessage", "cardTitle,groupId,groupName,organiserName,planId,startTimeKnown,startsAt")]
    [InlineData("PlanAnsweredMessage", "answer,cardTitle,displayName,planId,userId")]
    [InlineData("PlanGoingChangedMessage", "cardTitle,displayName,going,planId,userId")]
    [InlineData("PlanStatusChangedMessage", "cardTitle,groupId,planId,startTimeKnown,startsAt,status")]
    [InlineData("GroupMembersChangedMessage", "change,displayName,groupId,groupName,userId")]
    public void ThePlanAndGroupMessages_AreDescribed(string name, string properties)
    {
        var message = server.Document["components"]!["schemas"]![name]!["properties"]!.AsObject().Select(p => p.Key);

        Assert.Equal(properties.Split(','), message.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task TheTryItPage_IsServedOnTheLaptop() =>
        Assert.Equal(HttpStatusCode.OK, (await server.Factory.CreateClient().GetAsync("/scalar/v1")).StatusCode);
}
