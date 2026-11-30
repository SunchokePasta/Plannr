using System.Text.Json.Serialization;

namespace Plannr.Services.DTOs;

// Expo's push service, as its "Sending notifications" page describes it
// (checked 30 Nov 2026, page updated 16 Nov 2026): POST an array of up to 100
// messages; the answer has one ticket per message, in the same order.

/// <summary>One notification for one phone, as Plannr builds it: what the person reads, and what the app needs when it's tapped.</summary>
public sealed record PushNotification(string Token, string Title, string Body, IReadOnlyDictionary<string, string> Data);

/// <summary>One message to Expo. Only "to" is required; the rest are what the phone shows and what the app gets when it's tapped.</summary>
public sealed class ExpoPushMessage
{
    [JsonPropertyName("to")]
    public string To { get; set; } = string.Empty;

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("body")]
    public string Body { get; set; } = string.Empty;

    /// <summary>Up to about 4 KiB, with the title and body (Expo's limit for the whole notification).</summary>
    [JsonPropertyName("data")]
    public IReadOnlyDictionary<string, string> Data { get; set; } = new Dictionary<string, string>();
}

/// <summary>Expo's answer: one ticket per message, in order.</summary>
public sealed class ExpoPushResponse
{
    [JsonPropertyName("data")]
    public List<ExpoPushTicket> Data { get; set; } = [];
}

/// <summary>"ok" means Expo accepted it, not that it reached the phone; "error" says why in Details.</summary>
public sealed class ExpoPushTicket
{
    [JsonPropertyName("status")]
    public string Status { get; set; } = string.Empty;

    [JsonPropertyName("id")]
    public string? Id { get; set; }

    [JsonPropertyName("message")]
    public string? Message { get; set; }

    [JsonPropertyName("details")]
    public ExpoPushTicketDetails? Details { get; set; }
}

public sealed class ExpoPushTicketDetails
{
    /// <summary>E.g. "DeviceNotRegistered": stop sending to that token.</summary>
    [JsonPropertyName("error")]
    public string? Error { get; set; }
}
