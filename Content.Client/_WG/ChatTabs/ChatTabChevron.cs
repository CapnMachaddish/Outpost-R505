using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;

namespace Content.Client._WG.ChatTabs;

/// <summary>Which way a <see cref="ChatTabChevron"/> points.</summary>
public enum ChatTabChevronDirection : byte
{
    Up,
    Down,
    Left,
    Right,
}

/// <summary>A small triangle drawn in code, so it stays crisp at any UI scale. Its colour comes from the stylesheet.</summary>
public sealed class ChatTabChevron : Control
{
    /// <summary>The style property for the triangle's colour, and for the shade behind the tab row's overflow cue.</summary>
    public const string StylePropertyColor = "color";
    public const string StylePropertyShade = "shade";

    /// <summary>Half the triangle's width, in UI pixels.</summary>
    public const float HalfWidth = 5;

    public ChatTabChevronDirection Direction { get; set; }

    public ChatTabChevron()
    {
        MinSize = new Vector2(12, 12);
        MouseFilter = MouseFilterMode.Ignore;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var color = TryGetStyleProperty<Color>(StylePropertyColor, out var styled) ? styled : Color.White;
        DrawTriangle(handle, (Vector2) PixelSize / 2, HalfWidth * UIScale, Direction, color);
    }

    /// <summary>Draws a triangle centred on <paramref name="center"/>, pointing <paramref name="direction"/>, a little more than half as deep as it is wide.</summary>
    public static void DrawTriangle(DrawingHandleScreen handle, Vector2 center, float halfWidth, ChatTabChevronDirection direction, Color color)
    {
        var halfDepth = halfWidth * 0.6f;
        var (a, b, tip) = direction switch
        {
            ChatTabChevronDirection.Up => (center + new Vector2(-halfWidth, halfDepth), center + new Vector2(halfWidth, halfDepth), center + new Vector2(0, -halfDepth)),
            ChatTabChevronDirection.Down => (center + new Vector2(-halfWidth, -halfDepth), center + new Vector2(halfWidth, -halfDepth), center + new Vector2(0, halfDepth)),
            ChatTabChevronDirection.Left => (center + new Vector2(halfDepth, -halfWidth), center + new Vector2(halfDepth, halfWidth), center + new Vector2(-halfDepth, 0)),
            _ => (center + new Vector2(-halfDepth, -halfWidth), center + new Vector2(-halfDepth, halfWidth), center + new Vector2(halfDepth, 0)),
        };

        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, new[] { a, b, tip }, color);
    }
}
