using Plannr.Data.Repositories;

namespace Plannr.Tests.Data;

/// <summary>S3.1: cutting text and links to fit their columns.</summary>
public sealed class TextFitTests
{
    [Fact]
    public void TextThatFits_IsLeftAlone()
    {
        Assert.Equal("Thrift Market", TextFit.CutToFit("Thrift Market", 20));
        Assert.Null(TextFit.CutToFit(null, 20));
    }

    [Fact]
    public void LongText_IsCutAtAWord_WithAnEllipsis()
    {
        var cut = TextFit.CutToFit("Saturday vintage clothes and records market", 20);

        Assert.Equal("Saturday vintage…", cut);
        Assert.True(cut!.Length <= 20);
    }

    [Fact]
    public void TextWithNoSpaces_IsCutAtTheLimit()
    {
        var cut = TextFit.CutToFit(new string('a', 30), 20);

        Assert.Equal(new string('a', 19) + "…", cut);
    }

    [Fact]
    public void AnEmoji_IsNeverSplit()
    {
        // "🎉" is two C# characters; a cut between them would leave half an emoji.
        var text = new string('a', 18) + "🎉" + "bbbb";

        var cut = TextFit.CutToFit(text, 20);

        Assert.Equal(new string('a', 18) + "…", cut);
        Assert.DoesNotContain(cut!, char.IsSurrogate);
    }

    [Fact]
    public void ALinkThatDoesntFit_IsDropped_NotCut()
    {
        var link = new Uri("https://example.test/" + new string('a', 50));

        Assert.Null(TextFit.LinkIfItFits(link, 30));
        Assert.Equal(link, TextFit.LinkIfItFits(link, 100));
    }
}
