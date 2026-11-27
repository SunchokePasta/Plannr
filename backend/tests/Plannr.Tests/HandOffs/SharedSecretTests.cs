using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Plannr.Api.HandOffs;
using Plannr.Api.Options;
using Plannr.Services.HandOffs;

namespace Plannr.Tests.HandOffs;

/// <summary>H2.</summary>
public sealed class SharedSecretTests
{
    private const string Secret = HandOffTestData.Secret;

    [Fact]
    public void TheRightSecret_Matches() => Assert.True(SharedSecret.Matches(Secret, Secret));

    [Theory]
    [InlineData("a-test-secret-that-is-long-enough-1235")]
    [InlineData("a-test-secret")]
    [InlineData("")]
    [InlineData(null)]
    public void AnythingElse_DoesNot(string? presented) => Assert.False(SharedSecret.Matches(presented, Secret));

    [Fact]
    public void AnEmptyExpectedSecret_NeverMatches() => Assert.False(SharedSecret.Matches("", ""));

    private static AuthorizationFilterContext Request(string? header)
    {
        var http = new DefaultHttpContext();
        if (header is not null)
        {
            http.Request.Headers[SharedSecret.HeaderName] = header;
        }

        return new AuthorizationFilterContext(new ActionContext(http, new RouteData(), new ActionDescriptor()), []);
    }

    private static SharedSecretFilter Filter() =>
        new(new HandOffOptions { Secret = Secret }, NullLogger<SharedSecretFilter>.Instance);

    [Fact]
    public void TheApiFilter_LetsTheRightSecretThrough()
    {
        var context = Request(Secret);

        Filter().OnAuthorization(context);

        Assert.Null(context.Result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("wrong")]
    public void TheApiFilter_RefusesAnythingElse(string? header)
    {
        var context = Request(header);

        Filter().OnAuthorization(context);

        Assert.IsType<UnauthorizedResult>(context.Result);
    }

    [Fact]
    public void TheAttribute_BuildsTheFilterFromTheProgramsServices()
    {
        var services = new ServiceCollection()
            .AddSingleton(new HandOffOptions { Secret = Secret })
            .AddSingleton<ILogger<SharedSecretFilter>>(NullLogger<SharedSecretFilter>.Instance)
            .BuildServiceProvider();

        var filter = new RequireSharedSecretAttribute().CreateInstance(services);

        var context = Request("wrong");
        Assert.IsType<SharedSecretFilter>(filter).OnAuthorization(context);
        Assert.IsType<UnauthorizedResult>(context.Result);
    }
}
