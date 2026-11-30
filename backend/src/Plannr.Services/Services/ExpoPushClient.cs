using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Plannr.Services.APIs;
using Plannr.Services.Diagnostics;
using Plannr.Services.DTOs;
using Plannr.Services.Options;
using Refit;

namespace Plannr.Services.Services;

/// <summary>
/// Sends push notifications through Expo (R6.2), following its "Sending
/// notifications" page: batches of 100, a ticket per message in the same
/// order, back off and retry on 429, 5xx and network errors, never on other
/// 4xx; a "DeviceNotRegistered" ticket means stop using that token.
/// </summary>
public sealed class ExpoPushClient(IExpoPushApi expo, ExpoOptions options, TimeProvider time, ILogger<ExpoPushClient> logger)
{
    /// <summary>Expo's most messages per request.</summary>
    public const int BatchSize = 100;

    /// <summary>Expo's limit for one notification as Google and Apple get it: at most 4096 bytes.</summary>
    public const int MaxPayloadBytes = 4096;

    public const string DeviceNotRegistered = "DeviceNotRegistered";

    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(30);

    private readonly IExpoPushApi _expo = expo;
    private readonly ExpoOptions _options = options;
    private readonly TimeProvider _time = time;
    private readonly ILogger<ExpoPushClient> _logger = logger;

    /// <summary>Sends them all, a batch at a time. A batch that still fails after its retries is logged and skipped.</summary>
    /// <returns>The tokens Expo says no longer reach a phone, to be deleted.</returns>
    public async Task<IReadOnlyList<string>> SendAsync(IReadOnlyList<PushNotification> pushes, CancellationToken cancellationToken)
    {
        var dead = new List<string>();
        var sendable = pushes.Where(FitsExpo).ToList();
        foreach (var batch in sendable.Chunk(BatchSize))
        {
            var tickets = await SendBatchAsync(batch, cancellationToken);

            // Tickets come back in the order the messages went.
            for (var i = 0; i < Math.Min(tickets.Count, batch.Length); i++)
            {
                var ticket = tickets[i];
                if (ticket.Status == "error")
                {
                    if (ticket.Details?.Error == DeviceNotRegistered)
                    {
                        dead.Add(batch[i].Token);
                    }
                    else
                    {
                        _logger.LogWarning("Expo refused a push: {Error} {Message}", ticket.Details?.Error, ticket.Message);
                    }
                }
            }
        }

        return dead;
    }

    private async Task<List<ExpoPushTicket>> SendBatchAsync(PushNotification[] batch, CancellationToken cancellationToken)
    {
        var messages = batch.Select(p => new ExpoPushMessage { To = p.Token, Title = p.Title, Body = p.Body, Data = p.Data }).ToList();
        for (var attempt = 1; ; attempt++)
        {
            TimeSpan? retryAfter;
            try
            {
                return (await _expo.SendPushNotificationsAsync(messages, cancellationToken)).Data;
            }
            catch (ApiException exception) when (exception.StatusCode == HttpStatusCode.TooManyRequests || (int)exception.StatusCode >= 500)
            {
                if (attempt >= _options.MaxAttempts)
                {
                    LogGaveUp(exception, batch.Length);
                    return [];
                }

                retryAfter = RetryAfter(exception);
            }
            catch (ApiException exception)
            {
                // Expo's page: other failures won't resolve themselves.
                LogGaveUp(exception, batch.Length);
                return [];
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested && exception is HttpRequestException or TaskCanceledException)
            {
                // Expo unreachable, or too slow (the client's timeout).
                if (attempt >= _options.MaxAttempts)
                {
                    LogGaveUp(exception, batch.Length);
                    return [];
                }

                retryAfter = null;
            }

            // Exponential backoff: 1 s, 2 s, 4 s ..., or what Expo asked for; never more than 30 s.
            var wait = retryAfter ?? TimeSpan.FromSeconds(Math.Pow(2, attempt - 1));
            await Task.Delay(wait > LongestWait ? LongestWait : wait, _time, cancellationToken);
        }
    }

    private TimeSpan? RetryAfter(ApiException exception)
    {
        var header = exception.Headers?.RetryAfter;
        if (header?.Delta is { } delta)
        {
            return delta;
        }

        return header?.Date is { } date ? date - _time.GetUtcNow() : null;
    }

    private bool FitsExpo(PushNotification push)
    {
        var bytes = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(new { push.Title, push.Body, push.Data }));
        if (bytes <= MaxPayloadBytes)
        {
            return true;
        }

        _logger.LogWarning("[{Reference}] A push of {Bytes} bytes is over Expo's {Limit}-byte limit, so it wasn't sent.",
            ErrorReference.New(), bytes, MaxPayloadBytes);
        return false;
    }

    private void LogGaveUp(Exception exception, int count) =>
        _logger.LogWarning(exception, "[{Reference}] Couldn't send {Count} push notifications through Expo; they were dropped.",
            ErrorReference.New(), count);
}
