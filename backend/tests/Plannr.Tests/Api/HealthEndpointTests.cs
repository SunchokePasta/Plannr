using System.Net;
using Plannr.Services.Diagnostics;
using Plannr.Tests.Diagnostics;

namespace Plannr.Tests.Api;

/// <summary>
/// Starts the real Program.cs in memory (no port is opened), so this fails
/// if the pipeline itself is wired wrong -- Serilog, the middleware, the
/// health check. With no database to reach, /health must say so; with one,
/// see DatabaseHealthTests. In the ErrorReference collection because Program.cs calls
/// ErrorReference.Configure.
/// </summary>
[Collection(ErrorReferenceCollection.Name)]
public sealed class HealthEndpointTests : IDisposable
{
    private readonly PlannrApiFactory _factory = new();

    public void Dispose()
    {
        _factory.Dispose();
        ErrorReference.Reset();
    }

    [Fact]
    public async Task Health_IsUnhealthy_WhenTheDatabaseCantBeReached()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("Unhealthy", await response.Content.ReadAsStringAsync());
    }
}
