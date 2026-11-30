using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plannr.Data;
using Plannr.Data.DependencyInjection;

namespace Plannr.Tests.Data;

/// <summary>
/// The tests' own MySQL database, plannr_test (S1.3). Its address is the
/// server's Database:ConnectionString (user-secrets here, an environment
/// variable in CI) with the database name swapped, so these tests never
/// touch plannr itself. Tests that use it carry
/// <c>[Trait("Category", TestDatabase.Category)]</c>, which the unit-test run skips,
/// and those that write rows are in <c>[Collection(TestDatabase.Collection)]</c>,
/// so they run one at a time: a claim test empties the Captures table.
/// </summary>
internal static class TestDatabase
{
    public const string Category = "Database";

    public const string Collection = "Database";

    public const string Name = "plannr_test";

    /// <summary>For starting the server without a database: nothing listens on port 1, so connecting fails at once.</summary>
    public const string Unreachable = "Server=127.0.0.1;Port=1;Database=plannr_test;User=nobody;Password=none;Connection Timeout=2";

    // Made fresh once per test run, however many tests ask for it.
    private static readonly Lazy<Task<string>> Ready = new(CreateAsync);

    /// <summary>plannr_test's connection string, once it's been emptied and recreated for this run.</summary>
    public static Task<string> ConnectionStringAsync() => Ready.Value;

    /// <summary>AddPlannrData pointed at plannr_test, the way the server sets itself up.</summary>
    /// <param name="settings">Other settings to use, e.g. ("Groups:MaxMembers", "2").</param>
    public static async Task<ServiceProvider> ServicesAsync(params (string Key, string Value)[] settings) =>
        new ServiceCollection().AddLogging().AddPlannrData(Configuration(await ConnectionStringAsync(), settings)).BuildServiceProvider();

    private static IConfiguration Configuration(string connectionString, (string Key, string Value)[] settings) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection([new("Database:ConnectionString", connectionString), .. settings.Select(s => new KeyValuePair<string, string?>(s.Key, s.Value))])
            .Build();

    private static async Task<string> CreateAsync()
    {
        var configured = new ConfigurationBuilder()
            .AddUserSecrets<Program>(optional: true)
            .AddEnvironmentVariables()
            .Build()["Database:ConnectionString"];

        if (string.IsNullOrWhiteSpace(configured))
        {
            throw new InvalidOperationException(
                "Database tests need Database:ConnectionString: Plannr.Api's user-secrets here (docs/guides/server.md), "
                + "the Database__ConnectionString environment variable in CI.");
        }

        var connectionString = new MySqlConnectionStringBuilder(configured) { Database = Name }.ConnectionString;

        await using var services = new ServiceCollection().AddLogging().AddPlannrData(Configuration(connectionString, [])).BuildServiceProvider();
        await using var scope = services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<PlannrDbContext>().Database;

        // From the migrations, as real databases are built, so a broken migration fails the tests.
        await database.EnsureDeletedAsync();
        await database.MigrateAsync();
        return connectionString;
    }
}

[CollectionDefinition(TestDatabase.Collection)]
public sealed class DatabaseCollection;
