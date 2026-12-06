using Content.Shared._WG.ChatInput;
using NUnit.Framework;

namespace Content.Tests._WG.ChatInput;

[TestFixture]
[TestOf(typeof(WGChatRemaining))]
public sealed class WGChatRemainingTest
{
    [TestCase(5000, 5000, false)]
    [TestCase(1000, 5000, false, Description = "Exactly a fifth left is not low yet")]
    [TestCase(999, 5000, true)]
    [TestCase(0, 5000, true)]
    [TestCase(-5, 5000, true)]
    public void IsLow(int left, int limit, bool low)
    {
        Assert.That(WGChatRemaining.IsLow(left, limit), Is.EqualTo(low));
    }

    [TestCase(WGChatRemainingMode.BelowFifth, 4000, false)]
    [TestCase(WGChatRemainingMode.BelowFifth, 999, true)]
    [TestCase(WGChatRemainingMode.BelowFifth, -1, true)]
    [TestCase(WGChatRemainingMode.Always, 4000, true)]
    [TestCase(WGChatRemainingMode.Never, -1, false, Description = "Never keeps the name even past the limit")]
    public void ShowsCount(WGChatRemainingMode mode, int left, bool shows)
    {
        Assert.That(WGChatRemaining.ShowsCount(mode, left, 5000), Is.EqualTo(shows));
    }

    [TestCase(5000, 5000, 1f)]
    [TestCase(2500, 5000, 0.5f)]
    [TestCase(-10, 5000, 0f)]
    [TestCase(10, 0, 0f, Description = "A limit of nothing draws an empty bar")]
    public void BarFill(int left, int limit, float fill)
    {
        Assert.That(WGChatRemaining.BarFill(left, limit), Is.EqualTo(fill).Within(0.001f));
    }
}
