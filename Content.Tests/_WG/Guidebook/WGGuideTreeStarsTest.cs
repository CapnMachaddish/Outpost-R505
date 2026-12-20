using Content.Client._WG.FontAwesome;
using Content.Client._WG.Guidebook.UI;
using NUnit.Framework;

namespace Content.Tests._WG.Guidebook;

[TestFixture]
[TestOf(typeof(WGGuideTreeStars))]
public sealed class WGGuideTreeStarsTest
{
    [TestCase(false, false, false, WGGuideStarState.Hidden)]
    [TestCase(false, true, true, WGGuideStarState.Hidden)]
    [TestCase(true, false, false, WGGuideStarState.Hidden)]
    [TestCase(true, false, true, WGGuideStarState.Hollow)]
    [TestCase(true, true, false, WGGuideStarState.Filled)]
    [TestCase(true, true, true, WGGuideStarState.Filled)]
    public void StateFollowsFavoriteAndHover(bool loaded, bool favorite, bool hovered, WGGuideStarState expected)
    {
        Assert.That(WGGuideTreeStars.StateFor(loaded, favorite, hovered), Is.EqualTo(expected));
    }

    [Test]
    public void FilledIsSolidAndHollowIsOutline()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGGuideTreeStars.StyleFor(WGGuideStarState.Filled), Is.EqualTo(WGFontAwesomeStyle.Solid));
            Assert.That(WGGuideTreeStars.StyleFor(WGGuideStarState.Hollow), Is.EqualTo(WGFontAwesomeStyle.Regular));
        });
    }

    [Test]
    public void TooltipSaysWhatAClickDoes()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGGuideTreeStars.TooltipKey(false), Is.EqualTo("wg-guide-account-star-add"));
            Assert.That(WGGuideTreeStars.TooltipKey(true), Is.EqualTo("wg-guide-account-star-remove"));
        });
    }
}
