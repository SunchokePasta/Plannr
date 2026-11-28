using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Plannr.Tests.Data;

namespace Plannr.Tests.Api;

/// <summary>
/// The real server, started in memory, with its two settings supplied: a
/// database address (by default one nothing answers at, so tests that don't
/// need MySQL can still start it) and a signing key.
/// </summary>
public sealed class PlannrApiFactory(string connectionString = TestDatabase.Unreachable) : WebApplicationFactory<Program>
{
    /// <summary>The bytes 1 to 48: obviously not a secret, and only ever used by tests.</summary>
    public static readonly string TestSigningKey = Convert.ToBase64String(Enumerable.Range(1, 48).Select(i => (byte)i).ToArray());

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Database:ConnectionString", connectionString);
        builder.UseSetting("Jwt:SigningKey", TestSigningKey);
    }
}
