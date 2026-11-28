using System.ComponentModel.DataAnnotations;
using Plannr.Api.Contracts;
using Plannr.Services.DTOs;

namespace Plannr.Tests.Api;

/// <summary>S5.1: an edit's checks that need more than one field, and how its text is tidied.</summary>
public sealed class CardRequestTests
{
    private static readonly DateTimeOffset Seven = new(2026, 7, 18, 19, 0, 0, TimeSpan.FromHours(1));

    private static UpdateCardRequest Edit(
        DateTimeOffset? startsAt = null, DateTimeOffset? endsAt = null,
        int? priceMin = null, int? priceMax = null, string? category = null,
        string? title = "Thrift Market", IReadOnlyList<CardField>? checkedFields = null) =>
        new(title, null, startsAt, true, endsAt, true, null, null, priceMin, priceMax, null, category, checkedFields);

    private static List<string?> Problems(UpdateCardRequest request) =>
        request.Validate(new ValidationContext(request)).Select(r => r.ErrorMessage).ToList();

    [Fact]
    public void AGoodEdit_HasNoProblems() =>
        Assert.Empty(Problems(Edit(Seven, Seven.AddHours(2), 500, 1000, "markets")));

    [Fact]
    public void AnEndBeforeTheStart_IsRefused() =>
        Assert.Equal(["The end can't be before the start."], Problems(Edit(Seven, Seven.AddHours(-1))));

    [Fact]
    public void AHighestPriceBelowTheLowest_IsRefused() =>
        Assert.Equal(["The highest price can't be below the lowest."], Problems(Edit(priceMin: 1000, priceMax: 500)));

    [Fact]
    public void AnUnknownCategory_IsRefused() =>
        Assert.Equal(["That isn't one of Plannr's categories."], Problems(Edit(category: "raves")));

    [Fact]
    public void BlankText_CountsAsCleared_AndTextIsTrimmed()
    {
        var edit = Edit(title: "  Thrift Market  ").ToCardEdit();
        var cleared = Edit(title: "   ").ToCardEdit();

        Assert.Equal("Thrift Market", edit.Title);
        Assert.Null(cleared.Title);
        Assert.Empty(edit.CheckedFields);
    }
}
