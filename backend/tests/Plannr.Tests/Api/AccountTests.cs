using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Plannr.Api.Contracts;
using Plannr.Api.Models;
using Plannr.Api.Options;
using Plannr.Api.Services;
using Plannr.Data.Entities;
using Plannr.Data.Repositories;
using Plannr.Tests.Data;
using Plannr.Tests.Diagnostics;

namespace Plannr.Tests.Api;

/// <summary>S4: sign-up, login, the tokens and logged-in-by-default, through the real server and MySQL.</summary>
[Trait("Category", TestDatabase.Category)]
[Collection(ErrorReferenceCollection.Name)]
public sealed class AccountTests(ApiServer server) : IClassFixture<ApiServer>
{
    private const string Password = "correct horse battery";

    private readonly HttpClient _client = server.Factory.CreateClient();

    private static string NewEmail() => $"{Guid.NewGuid():N}@example.test";

    private Task<HttpResponseMessage> PostAsync(string path, object body) => _client.PostAsJsonAsync($"/api/v1/auth/{path}", body);

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<T>(JsonSerializerOptions.Web))!;

    private async Task<TokenResponse> RegisterAsync(string email, string password = Password)
    {
        var response = await PostAsync("register", new { email, password, displayName = "Sam" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ReadAsync<TokenResponse>(response);
    }

    private async Task<HttpResponseMessage> GetMeAsync(string? accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        if (accessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        return await _client.SendAsync(request);
    }

    [Fact]
    public async Task SigningUp_LogsYouIn_AndMeKnowsYou()
    {
        var email = NewEmail();

        var tokens = await RegisterAsync(email);
        var me = await GetMeAsync(tokens.AccessToken);

        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        var you = await ReadAsync<MeResponse>(me);
        Assert.Equal((email, "Sam"), (you.Email, you.DisplayName));
    }

    [Fact]
    public async Task ATakenEmail_Is409()
    {
        var email = NewEmail();
        await RegisterAsync(email);

        var again = await PostAsync("register", new { email, password = Password, displayName = "Someone else" });

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Contains("already has an account", (await ReadAsync<ApiErrorResponse>(again)).Message);
    }

    [Fact]
    public async Task AShortPassword_Is400_WithTheRule()
    {
        var response = await PostAsync("register", new { email = NewEmail(), password = "short", displayName = "Sam" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("8", (await ReadAsync<ApiErrorResponse>(response)).Message);
    }

    [Fact]
    public async Task AMissingEmail_Is400_WithOurOwnMessage()
    {
        var response = await PostAsync("register", new { password = Password, displayName = "Sam" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Enter your email address.", (await ReadAsync<ApiErrorResponse>(response)).Message);
    }

    [Fact]
    public async Task TwoSignUpsWithOneEmailAtOnce_MakeOneAccount()
    {
        // A few rounds, so the two really do overlap at least once. Whether the
        // second is caught by Identity's check or by MySQL's unique index, it's a 409.
        for (var round = 0; round < 3; round++)
        {
            var email = NewEmail();

            var responses = await Task.WhenAll(
                Task.Run(() => PostAsync("register", new { email, password = Password, displayName = "Sam" })),
                Task.Run(() => PostAsync("register", new { email, password = Password, displayName = "Sam" })));

            Assert.Equal(new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }, responses.Select(r => r.StatusCode).Order());
        }
    }

    [Fact]
    public async Task LoggingIn_WithTheRightPassword_GivesTokens()
    {
        var email = NewEmail();
        await RegisterAsync(email);

        var response = await PostAsync("login", new { email, password = Password });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await GetMeAsync((await ReadAsync<TokenResponse>(response)).AccessToken)).StatusCode);
    }

    [Fact]
    public async Task AWrongPasswordAndAnUnknownEmail_GetTheSameAnswer()
    {
        var email = NewEmail();
        await RegisterAsync(email);

        var wrongPassword = await PostAsync("login", new { email, password = "not the password" });
        var unknownEmail = await PostAsync("login", new { email = NewEmail(), password = Password });

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownEmail.StatusCode);
        Assert.Equal((await ReadAsync<ApiErrorResponse>(wrongPassword)).Message, (await ReadAsync<ApiErrorResponse>(unknownEmail)).Message);
    }

    [Fact]
    public async Task FiveWrongPasswords_LockTheAccount()
    {
        var email = NewEmail();
        await RegisterAsync(email);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await PostAsync("login", new { email, password = "not the password" });
        }

        var rightPassword = await PostAsync("login", new { email, password = Password });

        Assert.Equal(HttpStatusCode.TooManyRequests, rightPassword.StatusCode);
    }

    [Fact]
    public async Task ARefresh_GivesNewTokens_AndTheOldRefreshTokenStopsWorking()
    {
        var tokens = await RegisterAsync(NewEmail());

        var refreshed = await PostAsync("refresh", new { refreshToken = tokens.RefreshToken });
        var again = await PostAsync("refresh", new { refreshToken = tokens.RefreshToken });

        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        Assert.NotEqual(tokens.RefreshToken, (await ReadAsync<TokenResponse>(refreshed)).RefreshToken);
        Assert.Equal(HttpStatusCode.Unauthorized, again.StatusCode);
    }

    [Fact]
    public async Task LoggingOut_StopsTheRefreshToken()
    {
        var tokens = await RegisterAsync(NewEmail());

        var logout = await PostAsync("logout", new { refreshToken = tokens.RefreshToken });
        var refresh = await PostAsync("refresh", new { refreshToken = tokens.RefreshToken });

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not.a.token")]
    public async Task Me_WithoutAGoodToken_Is401_InTheUsualShape(string? accessToken)
    {
        var response = await GetMeAsync(accessToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Please log in again.", (await ReadAsync<ApiErrorResponse>(response)).Message);
    }

    [Fact]
    public async Task Health_NeedsNoToken() =>
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/health")).StatusCode);

    [Fact]
    public async Task AnExpiredRefreshToken_IsRefused()
    {
        var time = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var scope = server.Factory.Services.CreateAsyncScope();
        var tokens = TokenService(scope.ServiceProvider, time);
        var user = await NewUserAsync(scope.ServiceProvider);

        var issued = await tokens.IssueTokensAsync(user);
        time.Advance(TimeSpan.FromDays(30) + TimeSpan.FromSeconds(1));

        Assert.Null(await tokens.RefreshTokensAsync(issued.RefreshToken));
    }

    [Fact]
    public async Task TwoRefreshesAtOnce_OnlyOneWins()
    {
        string refreshToken;
        await using (var scope = server.Factory.Services.CreateAsyncScope())
        {
            refreshToken = (await TokenService(scope.ServiceProvider, TimeProvider.System).IssueTokensAsync(await NewUserAsync(scope.ServiceProvider))).RefreshToken;
        }

        var results = await Task.WhenAll(Task.Run(RefreshAsync), Task.Run(RefreshAsync));

        Assert.Single(results, r => r is not null);

        async Task<TokenResponse?> RefreshAsync()
        {
            await using var scope = server.Factory.Services.CreateAsyncScope();
            return await TokenService(scope.ServiceProvider, TimeProvider.System).RefreshTokensAsync(refreshToken);
        }
    }

    private static JwtTokenService TokenService(IServiceProvider services, TimeProvider time) => new(
        services.GetRequiredService<JwtOptions>(),
        services.GetRequiredService<IRefreshTokenRepository>(),
        services.GetRequiredService<UserManager<PlannrUser>>(),
        time);

    private static async Task<PlannrUser> NewUserAsync(IServiceProvider services)
    {
        var email = NewEmail();
        var user = new PlannrUser { UserName = email, Email = email, DisplayName = "Sam" };
        Assert.True((await services.GetRequiredService<UserManager<PlannrUser>>().CreateAsync(user, Password)).Succeeded);
        return user;
    }
}
