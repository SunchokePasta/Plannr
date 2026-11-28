using Plannr.Services.DTOs;

namespace Plannr.Data.Entities;

/// <summary>A stored <see cref="FieldFlag"/>: one field of a card the user should check.</summary>
public sealed class CardFieldFlag
{
    public long Id { get; set; }

    public long CardId { get; set; }

    public CardField Field { get; set; }

    public FlagReason Reason { get; set; }

    /// <summary>The model's confidence, when the flag came from a low one.</summary>
    public double? Confidence { get; set; }
}
