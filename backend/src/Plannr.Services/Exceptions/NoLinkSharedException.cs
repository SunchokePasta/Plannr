namespace Plannr.Services.Exceptions;

/// <summary>What was shared had no http(s) link in it (C3): the app sends the share sheet's text as it is.</summary>
public sealed class NoLinkSharedException(string message, Exception? innerException = null)
    : UnsupportedLinkException(
        message,
        "That doesn't contain a link. Share the page itself, or a screenshot of it.",
        innerException);
