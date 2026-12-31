using FmManagerRp.Adapter.Interop;
using Xunit;

namespace FmManagerRp.Tests.Adapter.Interop;

/// <summary>
/// FM hands text over with links to records woven in: 0x01, base64 data, 0x02, the visible text,
/// 0x01. The samples are values FM sent in the live run of 2026-12-31.
/// </summary>
public sealed class EmbeddedTextTests
{
    private const string NorwayLink =
        "AwAAACAxMTEBIgMgMDExHAAAAGRpdUfh54AAZmVyZKAAAApZY09PAQMBdG5paAEaFAAAAENsaWNrIHRvIHZpZXcgTm9yd2F5";

    private const string BodoLink =
        "AwAAACAxMTEBIgMgMDExHAAAAGRpdUfh54AAZmVyZG0DAANZY09PAQMBdG5paAEaHAAAAENsaWNrIHRvIHZpZXcgRksgQm9kw7gvR2xpbXQ=";

    [Theory]
    [InlineData("")]
    [InlineData("Mauricio Pochettino")]
    [InlineData("Fútbol Ñandú 日本")]
    public void TextWithoutALink_IsLeftAsItIs(string text) => Assert.Equal(text, EmbeddedText.Plain(text));

    [Fact]
    public void ALink_IsReplacedByItsVisibleText()
    {
        Assert.Equal("Norway", EmbeddedText.Plain("\u0001" + NorwayLink + "\u0002Norway\u0001"));
        Assert.Equal("Bodø/Glimt", EmbeddedText.Plain("\u0001" + BodoLink + "\u0002Bodø/Glimt\u0001"));
    }

    [Fact]
    public void TextAroundAndBetweenLinks_IsKept()
    {
        var text = "Born in \u0001" + NorwayLink + "\u0002Norway\u0001, plays for \u0001" + BodoLink + "\u0002Bodø/Glimt\u0001.";

        Assert.Equal("Born in Norway, plays for Bodø/Glimt.", EmbeddedText.Plain(text));
    }

    [Fact]
    public void ALinkWithNoVisibleText_LeavesNothing() =>
        Assert.Equal("ab", EmbeddedText.Plain("a\u0001" + NorwayLink + "\u0002\u0001b"));

    [Theory]
    [InlineData("\u0001" + NorwayLink)]
    [InlineData("\u0001" + NorwayLink + "\u0002Norway")]
    [InlineData("Norway\u0001")]
    [InlineData("a\u0002b")]
    public void WhatIsNoCompleteLink_IsLeftAsItIs(string text) => Assert.Equal(text, EmbeddedText.Plain(text));

    [Fact]
    public void AnEdgeThatOpensNoLink_IsKept_AndTheLinkAfterItIsStillRead()
    {
        var text = "a\u0001b \u0001" + NorwayLink + "\u0002Norway\u0001";

        Assert.Equal("a\u0001b Norway", EmbeddedText.Plain(text));
    }

    [Fact]
    public void NoText_IsNoText() => Assert.Equal(string.Empty, EmbeddedText.Plain(null));
}
