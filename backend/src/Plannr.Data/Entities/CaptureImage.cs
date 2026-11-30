namespace Plannr.Data.Entities;

/// <summary>
/// The picture a screenshot capture is read from (R2.2). Kept only until its
/// card is made, or the capture fails or is removed: screenshots often show
/// other people's messages and names (D61). A table of its own, so listing
/// captures never loads pictures.
/// </summary>
public sealed class CaptureImage
{
    /// <summary>
    /// The largest picture accepted: the same 10 MB the worker's extraction
    /// checks (ExtractionOptions.MaxImageBytes). Sent to Groq as text it grows
    /// by a third, to about 13.4 MB, under the 20 MB its vision page allows
    /// per request (checked 30 Nov 2026).
    /// </summary>
    public const int MaxBytes = 10_000_000;

    /// <summary>The key, and the capture it belongs to: one picture per capture.</summary>
    public long CaptureId { get; set; }

    public Capture? Capture { get; set; }

    public required byte[] Bytes { get; set; }

    /// <summary>"image/png", "image/jpeg" or "image/webp", read from the bytes, never from what the phone said.</summary>
    public required string MediaType { get; set; }

    /// <summary>The picture's SHA-256: the same picture shared twice while the first is unfinished is one capture.</summary>
    public required byte[] Fingerprint { get; set; }
}
