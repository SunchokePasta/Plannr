namespace Plannr.Services.Exceptions;

/// <summary>
/// A TikTok link that isn't a video or a photo post: a profile, a hashtag, a
/// live. Only a post describes an activity Plannr can read. Found once a
/// short link has been followed, so it's the worker that says so, not the
/// share itself.
/// </summary>
public sealed class TikTokPageNotSupportedException(string message, Exception? innerException = null)
    : UnsupportedLinkException(
        message,
        "Plannr can read TikTok videos, not profiles or other TikTok pages.",
        innerException);
