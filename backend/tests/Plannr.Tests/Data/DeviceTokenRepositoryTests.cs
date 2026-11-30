using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Plannr.Data;
using Plannr.Data.Entities;
using Plannr.Data.Repositories;

namespace Plannr.Tests.Data;

/// <summary>R6.1: phones' push addresses against real MySQL (plannr_test).</summary>
[Trait("Category", TestDatabase.Category)]
[Collection(TestDatabase.Collection)]
public sealed class DeviceTokenRepositoryTests : IAsyncLifetime
{
    private ServiceProvider _services = null!;

    public async Task InitializeAsync() => _services = await TestDatabase.ServicesAsync(("Push:MaxDevicesPerUser", "3"));

    public async Task DisposeAsync() => await _services.DisposeAsync();

    private async Task<T> WithAsync<TService, T>(Func<TService, Task<T>> work)
        where TService : notnull
    {
        await using var scope = _services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<TService>());
    }

    private Task SaveAsync(string userId, string token) =>
        WithAsync<IDeviceTokenRepository, bool>(async tokens =>
        {
            await tokens.SaveDeviceTokenAsync(userId, token);
            return true;
        });

    private Task<List<(string UserId, string Token)>> GetRowsAsync(params string[] userIds) =>
        WithAsync<PlannrDbContext, List<(string, string)>>(async db =>
            (await db.DeviceTokens.Where(t => userIds.Contains(t.UserId)).OrderBy(t => t.Token).ToListAsync()).Select(t => (t.UserId, t.Token)).ToList());

    private Task<string> NewUserAsync() => WithAsync<PlannrDbContext, string>(async db =>
    {
        var id = Guid.NewGuid().ToString();
        db.Users.Add(new PlannrUser { Id = id, UserName = $"{id}@example.test", Email = $"{id}@example.test", DisplayName = "Sam" });
        await db.SaveChangesAsync();
        return id;
    });

    private static string NewToken() => $"ExponentPushToken[{Guid.NewGuid():N}]";

    [Fact]
    public async Task APhone_IsRegistered_AndRegisteringAgainKeepsOneRow()
    {
        var you = await NewUserAsync();
        var token = NewToken();

        await SaveAsync(you, token);
        await SaveAsync(you, token);

        Assert.Equal([(you, token)], await GetRowsAsync(you));
    }

    [Fact]
    public async Task APhone_MovesToWhoeverRegistersItLast()
    {
        var before = await NewUserAsync();
        var after = await NewUserAsync();
        var token = NewToken();

        await SaveAsync(before, token);
        await SaveAsync(after, token);

        Assert.Equal([(after, token)], await GetRowsAsync(before, after));
    }

    [Fact]
    public async Task OneMorePhoneThanAllowed_DropsTheOneRegisteredLongestAgo()
    {
        var you = await NewUserAsync();
        var tokens = Enumerable.Range(0, 4).Select(_ => NewToken()).ToList();
        foreach (var token in tokens)
        {
            await SaveAsync(you, token);
            await Task.Delay(5);
        }

        Assert.Equal(tokens.Skip(1).Order(StringComparer.Ordinal), (await GetRowsAsync(you)).Select(r => r.Token).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task RegisteringTheSameTokenTwiceAtOnce_KeepsOneRow()
    {
        var you = await NewUserAsync();
        var token = NewToken();

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => SaveAsync(you, token)));

        Assert.Single(await GetRowsAsync(you));
    }

    [Fact]
    public async Task Tokens_AreReadForSeveralPeopleAtOnce_AndDeadOnesDeleted()
    {
        var yas = await NewUserAsync();
        var noa = await NewUserAsync();
        var (yasPhone, noaPhone, noaTablet) = (NewToken(), NewToken(), NewToken());
        await SaveAsync(yas, yasPhone);
        await SaveAsync(noa, noaPhone);
        await SaveAsync(noa, noaTablet);

        var read = await WithAsync<IDeviceTokenRepository, IReadOnlyList<(string UserId, string Token)>>(t => t.GetUsersDeviceTokensAsync([yas, noa]));
        await WithAsync<IDeviceTokenRepository, bool>(async t =>
        {
            await t.DeleteDeviceTokensAsync([noaTablet]);
            return true;
        });

        Assert.Equal(3, read.Count);
        Assert.Equal([(noa, noaPhone)], await GetRowsAsync(noa));
    }

    [Fact]
    public async Task LoggingOut_RemovesOnlyThatPhone_AndOnlyIfItsYours()
    {
        var you = await NewUserAsync();
        var someoneElse = await NewUserAsync();
        var (phone, tablet) = (NewToken(), NewToken());
        await SaveAsync(you, phone);
        await SaveAsync(you, tablet);

        await WithAsync<IDeviceTokenRepository, bool>(async t =>
        {
            await t.DeleteUserDeviceTokenAsync(someoneElse, tablet);
            await t.DeleteUserDeviceTokenAsync(you, phone);
            return true;
        });

        Assert.Equal([(you, tablet)], await GetRowsAsync(you));
    }
}
