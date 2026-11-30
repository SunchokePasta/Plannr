using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Plannr.Api.HandOffs;
using Plannr.Services.APIs;
using Plannr.Tests.Data;
using Plannr.Tests.HandOffs;

namespace Plannr.Tests.Api;

/// <summary>
/// The real server, started in memory, with its settings supplied: a database
/// address (by default one nothing answers at, so tests that don't need MySQL
/// can still start it), a signing key and a hand-off secret.
///
/// The announcer's loop is left out unless asked for: it starts by itself with
/// the server, and would otherwise log a failed round every few seconds with
/// no database, or mark captures as told that another test is checking.
/// </summary>
public sealed class PlannrApiFactory(string connectionString = TestDatabase.Unreachable, bool runAnnouncer = false) : WebApplicationFactory<Program>
{
    /// <summary>The bytes 1 to 48: obviously not a secret, and only ever used by tests.</summary>
    public static readonly string TestSigningKey = Convert.ToBase64String(Enumerable.Range(1, 48).Select(i => (byte)i).ToArray());

    /// <summary>Expo's stand-in: every push this server sends lands here, never at Expo (R6).</summary>
    public FakeExpoPushApi Expo { get; } = new();

    /// <summary>Whether the server's own start-up registered the announcer (before a test took it out).</summary>
    public bool AnnouncerWasRegistered { get; private set; }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Database:ConnectionString", connectionString);
        builder.UseSetting("Jwt:SigningKey", TestSigningKey);
        builder.UseSetting("HandOffs:Secret", HandOffTestData.Secret);

        // Runs after Program.cs has registered everything.
        builder.ConfigureTestServices(services =>
        {
            var announcer = services.SingleOrDefault(s => s.ServiceType == typeof(IHostedService) && s.ImplementationType == typeof(ResultAnnouncer));
            AnnouncerWasRegistered = announcer is not null;
            if (announcer is not null && !runAnnouncer)
            {
                services.Remove(announcer);
            }

            services.AddSingleton<IExpoPushApi>(Expo);
        });
    }
}
