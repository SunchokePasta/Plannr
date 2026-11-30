namespace Plannr.Services.Exceptions;

/// <summary>
/// A TikTok whose page gave nothing to read: TikTok refused the visit, sent
/// the page without its data, or the post has no caption and no place. The
/// screenshot route reads what's on the screen instead, so the user is
/// pointed at it.
/// </summary>
public sealed class TikTokUnreadableException(string message, Exception? innerException = null)
    : CaptureException(
        message,
        "We couldn't read that TikTok. Share a screenshot of it instead.",
        innerException);
