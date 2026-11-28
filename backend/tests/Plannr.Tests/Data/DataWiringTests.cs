using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plannr.Data;
using Plannr.Data.Configurations;
using Plannr.Data.DependencyInjection;
using Plannr.Data.Entities;
using Plannr.Data.Repositories;

namespace Plannr.Tests.Data;

/// <summary>S1.1-S1.2: AddPlannrData's set-up, with no database needed.</summary>
public sealed class DataWiringTests
{
    private static readonly ServiceProviderOptions Strict = new() { ValidateOnBuild = true, ValidateScopes = true };

    private static IConfiguration Config(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value)))
            .Build();

    private static ServiceProvider Services() =>
        new ServiceCollection()
            .AddLogging()
            .AddPlannrData(Config(("Database:ConnectionString", TestDatabase.Unreachable)))
            .BuildServiceProvider(Strict);

    [Fact]
    public async Task EachScope_GetsItsOwnDatabaseContext()
    {
        await using var provider = Services();
        await using var first = provider.CreateAsyncScope();
        await using var second = provider.CreateAsyncScope();

        var context = first.ServiceProvider.GetRequiredService<PlannrDbContext>();

        Assert.Same(context, first.ServiceProvider.GetRequiredService<PlannrDbContext>());
        Assert.NotSame(context, second.ServiceProvider.GetRequiredService<PlannrDbContext>());
    }

    [Fact]
    public async Task TheRepositories_AreRegistered_OnePerScope()
    {
        await using var provider = Services();
        await using var scope = provider.CreateAsyncScope();

        Assert.IsType<CardRepository>(scope.ServiceProvider.GetRequiredService<ICardRepository>());
        Assert.IsType<CaptureRepository>(scope.ServiceProvider.GetRequiredService<ICaptureRepository>());
        Assert.Same(scope.ServiceProvider.GetRequiredService<ICardRepository>(), scope.ServiceProvider.GetRequiredService<ICardRepository>());
    }

    [Fact]
    public async Task TheModel_HasIdentitysUsersTable_WithADisplayName()
    {
        await using var provider = Services();
        await using var scope = provider.CreateAsyncScope();

        var users = scope.ServiceProvider.GetRequiredService<PlannrDbContext>().Model.FindEntityType(typeof(PlannrUser));

        Assert.NotNull(users);
        Assert.Equal("AspNetUsers", users.GetTableName());
        Assert.Equal(PlannrUserConfiguration.DisplayNameMaxLength, users.FindProperty(nameof(PlannrUser.DisplayName))?.GetMaxLength());
    }

    [Fact]
    public void WithoutAConnectionString_TheServerDoesntStart() =>
        Assert.Contains("Database:ConnectionString", Assert.Throws<InvalidOperationException>(() =>
            new ServiceCollection().AddPlannrData(Config())).Message);

    [Fact]
    public void WithABadMySqlVersion_TheServerDoesntStart() =>
        Assert.Contains("Database:MySqlVersion", Assert.Throws<InvalidOperationException>(() =>
            new ServiceCollection().AddPlannrData(Config(
                ("Database:ConnectionString", TestDatabase.Unreachable),
                ("Database:MySqlVersion", "eight")))).Message);
}
