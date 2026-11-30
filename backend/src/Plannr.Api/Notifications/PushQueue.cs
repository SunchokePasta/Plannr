using System.Threading.Channels;

namespace Plannr.Api.Notifications;

/// <summary>One notification for some people: the same words for each of their phones.</summary>
public sealed record PushRequest(IReadOnlyList<string> UserIds, string Title, string Body, IReadOnlyDictionary<string, string> Data);

/// <summary>
/// Pushes waiting to be sent (R6.3). The notifier adds to it and returns at
/// once, so a slow or failing Expo never slows down or fails anyone's
/// request; <see cref="PushSender"/> empties it in the background. It's in
/// memory: pushes still waiting when the server stops are lost (the live
/// message was already sent, and the change itself is saved).
/// </summary>
public sealed class PushQueue
{
    /// <summary>Far more than ever waits at once; if Expo were down for long, the oldest go first.</summary>
    public const int Capacity = 10_000;

    private readonly Channel<PushRequest> _channel = Channel.CreateBounded<PushRequest>(
        new BoundedChannelOptions(Capacity) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });

    public void Add(PushRequest request)
    {
        if (request.UserIds.Count > 0)
        {
            _channel.Writer.TryWrite(request);
        }
    }

    public ChannelReader<PushRequest> Reader => _channel.Reader;
}
