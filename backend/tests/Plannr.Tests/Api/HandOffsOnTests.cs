using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Plannr.Api.HandOffs;
using Plannr.Api.Notifications;
using Plannr.Api.Services;
using Plannr.Services.Diagnostics;
using Plannr.Tests.Diagnostics;

namespace Plannr.Tests.Api;

/// <summary>
/// C2: the real server starts with the hand-offs on. Starting it at all is
/// the main check: in Development, .NET checks every registration at start-up
/// (anything missing, or a short-lived service held by a long-lived one, fails it).
/// </summary>
[Collection(ErrorReferenceCollection.Name)]
public sealed class HandOffsOnTests : IDisposable
{
    public void Dispose() => ErrorReference.Reset();

    [Fact]
    public async Task TheRealServer_StartsWithTheHandOffsOn()
    {
        await using var factory = new PlannrApiFactory();
        var services = factory.Services;

        Assert.True(factory.AnnouncerWasRegistered);
        Assert.IsType<SignalRNotificationService>(services.GetRequiredService<INotificationService>());
        Assert.IsType<WorkerNudger>(services.GetRequiredService<IWorkerNudger>());
        await using var scope = services.CreateAsyncScope();
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<CaptureService>());
    }

    [Fact]
    public async Task TheTestServers_LeaveTheAnnouncerOut()
    {
        await using var factory = new PlannrApiFactory();

        Assert.DoesNotContain(factory.Services.GetServices<IHostedService>(), s => s is ResultAnnouncer);
    }

    [Fact]
    public async Task WithoutAHandOffSecret_TheServerDoesntStart()
    {
        await using var factory = new PlannrApiFactory();
        var withoutSecret = factory.WithWebHostBuilder(builder => builder.UseSetting("HandOffs:Secret", ""));

        var failure = Assert.ThrowsAny<Exception>(() => withoutSecret.Services);

        Assert.Contains("HandOffs:Secret", failure.ToString());
    }
}
