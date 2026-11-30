using Plannr.Data.Repositories;
using Plannr.Services.Diagnostics;
using Plannr.Services.DTOs;
using Plannr.Services.Services;

namespace Plannr.Api.Notifications;

/// <summary>
/// Sends the queued pushes (R6.3): takes everything waiting, looks up each
/// person's phones, sends through Expo in batches, and deletes any token Expo
/// says no longer reaches a phone. A failed round is logged and the loop
/// carries on with the next.
/// </summary>
public sealed class PushSender(PushQueue queue, IServiceScopeFactory scopes, ILogger<PushSender> logger) : BackgroundService
{
    /// <summary>The most requests taken in one round, so one round stays a sensible size.</summary>
    private const int MaxRequestsPerRound = 500;

    private readonly PushQueue _queue = queue;
    private readonly IServiceScopeFactory _scopes = scopes;
    private readonly ILogger<PushSender> _logger = logger;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (await _queue.Reader.WaitToReadAsync(stoppingToken))
        {
            var requests = new List<PushRequest>();
            while (requests.Count < MaxRequestsPerRound && _queue.Reader.TryRead(out var request))
            {
                requests.Add(request);
            }

            try
            {
                await SendRoundAsync(requests, stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogError(exception, "[{Reference}] Sending {Count} push requests failed; they were dropped.", ErrorReference.New(), requests.Count);
            }
        }
    }

    /// <summary>One round: every phone of everyone in these requests, sent and tidied.</summary>
    internal async Task SendRoundAsync(IReadOnlyList<PushRequest> requests, CancellationToken cancellationToken)
    {
        // A scope per round: the repository is short-lived, this service lives for the whole program.
        using var scope = _scopes.CreateScope();
        var tokens = scope.ServiceProvider.GetRequiredService<IDeviceTokenRepository>();
        var expo = scope.ServiceProvider.GetRequiredService<ExpoPushClient>();

        var people = requests.SelectMany(r => r.UserIds).ToHashSet();
        var phones = (await tokens.GetUsersDeviceTokensAsync(people, cancellationToken)).ToLookup(t => t.UserId, t => t.Token);

        var pushes = requests
            .SelectMany(r => r.UserIds.Distinct().SelectMany(userId => phones[userId]).Select(token => new PushNotification(token, r.Title, r.Body, r.Data)))
            .ToList();
        if (pushes.Count == 0)
        {
            return;
        }

        var dead = await expo.SendAsync(pushes, cancellationToken);
        if (dead.Count > 0)
        {
            await tokens.DeleteDeviceTokensAsync(dead, cancellationToken);
            _logger.LogInformation("Removed {Count} push addresses Expo says no longer reach a phone.", dead.Count);
        }
    }
}
