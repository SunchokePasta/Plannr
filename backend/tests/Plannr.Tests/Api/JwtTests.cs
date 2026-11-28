using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Plannr.Api.Options;
using Plannr.Api.Services;

namespace Plannr.Tests.Api;

/// <summary>S4.2-S4.3 with no database: the token settings, the tokens themselves, and which endpoints are open.</summary>
public sealed class JwtTests
{
    private static JwtOptions Options(string? key = null) => new() { SigningKey = key ?? PlannrApiFactory.TestSigningKey };

    private static readonly DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("", "must be set")]
    [InlineData("not base64!", "must be base64")]
    [InlineData("AAECAwQFBgcICQoLDA0ODw==", "at least 32 bytes")]
    public void ABadSigningKey_StopsTheServer(string key, string expected)
    {
        var message = Assert.Throws<InvalidOperationException>(() => Options(key).Validate()).Message;

        Assert.Contains("Jwt:SigningKey", message);
        Assert.Contains(expected, message);
        if (key.Length > 0)
        {
            Assert.DoesNotContain(key, message);
        }
    }

    [Fact]
    public void AGoodSigningKey_Passes() => Options().Validate();

    [Fact]
    public async Task AnAccessToken_CarriesTheUser_AndLasts15Minutes()
    {
        var (token, expiresAt) = JwtTokenService.CreateAccessToken(Options(), "user-7", Now);

        var result = await Validate(token, Options().SigningKeyBytes);

        Assert.True(result.IsValid);
        Assert.Equal("user-7", result.Claims[JwtRegisteredClaimNames.Sub]);
        Assert.Equal(Now.AddMinutes(15), expiresAt);
        Assert.Equal(Now.AddMinutes(15).UtcDateTime, ((JsonWebToken)result.SecurityToken).ValidTo);
    }

    [Fact]
    public async Task AnAccessToken_FailsWithAnyOtherKey()
    {
        var (token, _) = JwtTokenService.CreateAccessToken(Options(), "user-7", Now);

        var result = await Validate(token, Enumerable.Repeat((byte)9, 48).ToArray());

        Assert.False(result.IsValid);
    }

    [Fact]
    public void RefreshTokens_AreRandom_AndOnlyTheirHashIsKept()
    {
        var first = JwtTokenService.CreateRefreshToken();
        var second = JwtTokenService.CreateRefreshToken();
        var hash = JwtTokenService.HashRefreshToken(first);

        Assert.NotEqual(first, second);
        Assert.Equal(43, first.Length);
        Assert.Equal(64, hash.Length);
        Assert.Equal(hash, JwtTokenService.HashRefreshToken(first));
        Assert.NotEqual(hash, JwtTokenService.HashRefreshToken(second));
    }

    [Fact]
    public void OnlyTheAuthAndHandOffControllers_AreOpenWithoutALogin()
    {
        var open = typeof(Program).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
            .Where(t => t.IsDefined(typeof(AllowAnonymousAttribute), inherit: true)
                || t.GetMethods().Any(m => m.IsDefined(typeof(AllowAnonymousAttribute), inherit: true)))
            .Select(t => t.Name)
            .Order();

        Assert.Equal(new[] { "AuthController", "HandOffsController" }, open);
    }

    private static Task<TokenValidationResult> Validate(string token, byte[] key) =>
        new JsonWebTokenHandler().ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuer = "plannr-api",
            ValidAudience = "plannr-app",
            IssuerSigningKey = new SymmetricSecurityKey(key),
            ValidateLifetime = false,
        });
}
