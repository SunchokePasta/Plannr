using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Plannr.Tests.Data;

namespace Plannr.Tests.Api;

/// <summary>
/// The real server, started in memory, with its database address supplied:
/// by default one nothing answers at, so tests that don't need MySQL can
/// still start it.
/// </summary>
internal sealed class PlannrApiFactory(string connectionString = TestDatabase.Unreachable) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.UseSetting("Database:ConnectionString", connectionString);
}
