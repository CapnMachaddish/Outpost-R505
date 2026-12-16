using System.Numerics;
using Content.Client._WG.QuickSignals;
using Content.Shared._WG.QuickSignals;
using NUnit.Framework;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;

namespace Content.Tests._WG.QuickSignals;

/// <summary>Notices go where the player sets them, clear of the HUD, and to the top where that can't be.</summary>
[TestFixture]
public sealed class WGQuickSignalPlacementTest
{
    private static readonly Vector2 Screen = new(1280f, 720f);
    private static readonly Vector2 Size = new(240f, 60f);
    private static readonly UIBox2 Hands = new(580f, 640f, 700f, 704f);
    private static readonly UIBox2 Chat = new(800f, 10f, 1270f, 300f);

    private static WGQuickSignalPlacement.Spot Find(WGQuickSignalPlace place, UIBox2? hands, UIBox2? chat, UIBox2? alerts = null, float announcements = 0f)
    {
        return WGQuickSignalPlacement.Find(place, Screen, Size, announcements, hands, chat, alerts);
    }

    [Test]
    public void TopIsUnderAnnouncements()
    {
        Assert.That(Find(WGQuickSignalPlace.Top, Hands, Chat).Point, Is.EqualTo(new Vector2(640f, WGQuickSignalPlacement.TopMargin)));
        Assert.That(Find(WGQuickSignalPlace.Top, Hands, Chat, announcements: 50f).Point.Y, Is.EqualTo(WGQuickSignalPlacement.TopMargin + 50f));
    }

    [Test]
    public void HandsIsAboveTheBar()
    {
        var spot = Find(WGQuickSignalPlace.Hands, Hands, Chat);
        Assert.That(spot.Point, Is.EqualTo(new Vector2(640f, Hands.Top - WGQuickSignalPlacement.Gap)));
        Assert.That(spot.Vertical, Is.EqualTo(LayoutContainer.GrowDirection.Begin), "The notices should grow up from the bar.");
    }

    [Test]
    public void ChatIsBesideItAndPastTheAlerts()
    {
        var spot = Find(WGQuickSignalPlace.Chat, Hands, Chat);
        Assert.That(spot.Point, Is.EqualTo(new Vector2(Chat.Left - WGQuickSignalPlacement.Gap, Chat.Top)));
        Assert.That(spot.Horizontal, Is.EqualTo(LayoutContainer.GrowDirection.Begin), "The notices should grow left from the chat.");

        var alerts = new UIBox2(730f, 10f, 790f, 300f);
        Assert.That(Find(WGQuickSignalPlace.Chat, Hands, Chat, alerts).Point.X, Is.EqualTo(alerts.Left - WGQuickSignalPlacement.Gap));

        // A chat on the left of the screen has its room on the right.
        var left = new UIBox2(10f, 10f, 400f, 300f);
        Assert.That(Find(WGQuickSignalPlace.Chat, Hands, left).Point.X, Is.EqualTo(left.Right + WGQuickSignalPlacement.Gap));
    }

    [Test]
    public void TopStandsIn()
    {
        var top = Find(WGQuickSignalPlace.Top, null, null);
        Assert.That(Find(WGQuickSignalPlace.Hands, null, Chat), Is.EqualTo(top));
        Assert.That(Find(WGQuickSignalPlace.Chat, Hands, null), Is.EqualTo(top));
        Assert.That(Find(WGQuickSignalPlace.Chat, Hands, new UIBox2(50f, 10f, 1270f, 300f)), Is.EqualTo(top), "A chat as wide as the screen leaves no side.");
    }
}
