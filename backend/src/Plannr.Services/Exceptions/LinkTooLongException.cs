namespace Plannr.Services.Exceptions;

/// <summary>A link longer than a capture can hold (2,048 characters): very rare, and refused rather than cut, since a cut link is broken.</summary>
public sealed class LinkTooLongException(string message, Exception? innerException = null)
    : UnsupportedLinkException(
        message,
        "That link is too long to save.",
        innerException);
