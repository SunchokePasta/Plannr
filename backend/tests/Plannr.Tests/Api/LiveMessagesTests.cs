using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Plannr.Api.Notifications;

namespace Plannr.Tests.Api;

/// <summary>R5: a live message that can't be sent is logged, never thrown at the request that saved the change.</summary>
public sealed class LiveMessagesTests
{
    [Fact]
    public async Task AFailedMessage_IsLoggedWithAReference_AndNotThrown()
    {
        var logger = new FakeLogger<LiveMessagesTests>();

        await LiveMessages.SendSafelyAsync(logger, "plan 7 created", () => Task.FromException(new InvalidOperationException("down")));

        Assert.Equal(LogLevel.Warning, logger.Collector.LatestRecord.Level);
        Assert.Contains("plan 7 created", logger.Collector.LatestRecord.Message);
        Assert.Matches(@"^\[[0-9a-f]{8}:", logger.Collector.LatestRecord.Message);
    }

    [Fact]
    public async Task ACancelledRequest_StillStops() =>
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            LiveMessages.SendSafelyAsync(new FakeLogger<LiveMessagesTests>(), "anything", () => Task.FromCanceled(new CancellationToken(canceled: true))));
}
