using System.Numerics;
using Content.Shared._WG.QuickSignals;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.QuickSignals;

/// <summary>Works out where the notices go, from the player's setting and where the rest of the HUD is.</summary>
public static class WGQuickSignalPlacement
{
    /// <summary>Pixels from the top of the screen, as announcements are.</summary>
    public const float TopMargin = 48f;

    /// <summary>Pixels between the notices and what they are beside.</summary>
    public const float Gap = 8f;

    /// <summary>A point on the screen and which ways the notices grow from it.</summary>
    public readonly record struct Spot(Vector2 Point, LayoutContainer.GrowDirection Horizontal, LayoutContainer.GrowDirection Vertical);

    /// <summary>
    /// The spot for notices of this size. The top of the screen stands in for a hands bar or chat that isn't there, or
    /// a chat with no room on either side.
    /// </summary>
    /// <param name="announcements">How far down from <see cref="TopMargin"/> announcements reach.</param>
    public static Spot Find(
        WGQuickSignalPlace place,
        Vector2 screen,
        Vector2 size,
        float announcements,
        UIBox2? hands,
        UIBox2? chat,
        UIBox2? alerts)
    {
        if (place == WGQuickSignalPlace.Hands && hands is { } bar)
        {
            var half = MathF.Min(size.X, screen.X) / 2f;
            var middle = Math.Clamp((bar.Left + bar.Right) / 2f, half, screen.X - half);
            return new Spot(new Vector2(middle, bar.Top - Gap), LayoutContainer.GrowDirection.Both, LayoutContainer.GrowDirection.Begin);
        }

        if (place == WGQuickSignalPlace.Chat && chat is { } box)
        {
            // The alert icons can be left of the chat too.
            var edge = box.Left;
            if (alerts is { } icons && icons.Left < edge && icons.Top < box.Top + size.Y && icons.Bottom > box.Top)
                edge = icons.Left;

            if (edge - Gap - size.X >= 0f)
                return new Spot(new Vector2(edge - Gap, box.Top), LayoutContainer.GrowDirection.Begin, LayoutContainer.GrowDirection.End);

            if (box.Right + Gap + size.X <= screen.X)
                return new Spot(new Vector2(box.Right + Gap, box.Top), LayoutContainer.GrowDirection.End, LayoutContainer.GrowDirection.End);
        }

        return new Spot(new Vector2(screen.X / 2f, TopMargin + announcements), LayoutContainer.GrowDirection.Both, LayoutContainer.GrowDirection.End);
    }
}
