using System.Net;
using System.Net.Http.Headers;
using Plannr.Services.APIs;
using Plannr.Services.DTOs;
using Refit;

namespace Plannr.Tests.Api;

/// <summary>
/// A stand-in for Expo's push service (D40): records every batch, answers
/// "ok" by default, says DeviceNotRegistered for the tokens in
/// <see cref="DeadTokens"/>, and fails the next sends with the status codes in
/// <see cref="FailNext"/>. Every test server uses one, so no test reaches Expo.
/// </summary>
public sealed class FakeExpoPushApi : IExpoPushApi
{
    private readonly Lock _lock = new();
    private readonly List<IReadOnlyList<ExpoPushMessage>> _batches = [];
    private readonly SemaphoreSlim _sent = new(0);

    public HashSet<string> DeadTokens { get; } = [];

    /// <summary>Status codes the next sends fail with, in order (with a Retry-After of <see cref="RetryAfter"/> if set).</summary>
    public Queue<HttpStatusCode> FailNext { get; } = new();

    public TimeSpan? RetryAfter { get; set; }

    public int Calls { get; private set; }

    public List<IReadOnlyList<ExpoPushMessage>> Batches
    {
        get
        {
            lock (_lock)
            {
                return [.. _batches];
            }
        }
    }

    /// <summary>Every message sent so far.</summary>
    public List<ExpoPushMessage> Messages => Batches.SelectMany(b => b).ToList();

    public async Task<ExpoPushResponse> SendPushNotificationsAsync(IReadOnlyList<ExpoPushMessage> messages, CancellationToken cancellationToken = default)
    {
        HttpStatusCode? fail;
        lock (_lock)
        {
            Calls++;
            fail = FailNext.Count > 0 ? FailNext.Dequeue() : null;
            if (fail is null)
            {
                _batches.Add(messages);
            }
        }

        if (fail is { } status)
        {
            using var response = new HttpResponseMessage(status);
            if (RetryAfter is { } wait)
            {
                response.Headers.RetryAfter = new RetryConditionHeaderValue(wait);
            }

            throw await ApiException.Create(new HttpRequestMessage(HttpMethod.Post, "https://exp.host/--/api/v2/push/send"), HttpMethod.Post, response, new RefitSettings());
        }

        _sent.Release();
        return new ExpoPushResponse
        {
            Data = messages.Select(m => DeadTokens.Contains(m.To)
                ? new ExpoPushTicket { Status = "error", Message = "not registered", Details = new ExpoPushTicketDetails { Error = "DeviceNotRegistered" } }
                : new ExpoPushTicket { Status = "ok", Id = Guid.NewGuid().ToString() }).ToList(),
        };
    }

    /// <summary>Waits until a message to <paramref name="token"/> has been sent; its body.</summary>
    public async Task<ExpoPushMessage> WaitForAsync(string token, Func<ExpoPushMessage, bool>? match = null)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (true)
        {
            var found = Messages.FirstOrDefault(m => m.To == token && (match is null || match(m)));
            if (found is not null)
            {
                return found;
            }

            var left = deadline - DateTime.UtcNow;
            if (left <= TimeSpan.Zero || !await _sent.WaitAsync(left))
            {
                throw new TimeoutException($"No push reached {token}. Sent: {string.Join(", ", Messages.Select(m => $"{m.To} '{m.Body}'"))}.");
            }
        }
    }
}
