namespace Plannr.Services.DTOs;

/// <summary>
/// What was shared: a link, or a screenshot (R2). Stored on the capture and
/// sent in the claim, so the worker knows whether to read a page or fetch a
/// picture, and the app can show "Reading your screenshot…".
/// </summary>
public enum CaptureKind
{
    Link,
    Image
}
