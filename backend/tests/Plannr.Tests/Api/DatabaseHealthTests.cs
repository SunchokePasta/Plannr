using System.Net;
using Plannr.Services.Diagnostics;
using Plannr.Tests.Data;
using Plannr.Tests.Diagnostics;

namespace Plannr.Tests.Api;

/// <summary>
/// /health with MySQL up (S1.2). In the ErrorReference collection because
/// Program.cs calls ErrorReference.Configure.
/// </summary>
[Collection(ErrorReferenceCollection.Name)]
[Trait("Category", TestDatabase.Category)]
public sealed class DatabaseHealthTests : IDisposable
{
    public void Dispose() => ErrorReference.Reset();

    [Fact]
    public async Task Health_IsHealthy_WithTheDatabaseUp()
    {
        using var factory = new PlannrApiFactory(await TestDatabase.ConnectionStringAsync());
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }
}
