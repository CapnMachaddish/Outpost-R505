using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;

namespace Content.Client._WG.QuickSignals;

/// <summary>A small arrowhead pointing along <see cref="Heading"/> on screen.</summary>
public sealed class WGQuickSignalArrow : Control
{
    private readonly Vector2[] _points = new Vector2[3];

    /// <summary>A unit vector in screen space: x to the right, y down.</summary>
    public Vector2 Heading = new(0f, -1f);

    public Color Color = Color.White;

    protected override void Draw(DrawingHandleScreen handle)
    {
        var size = (Vector2) PixelSize;
        var centre = size / 2f;
        var radius = MathF.Min(size.X, size.Y) / 2f;
        var side = new Vector2(-Heading.Y, Heading.X);

        _points[0] = centre + Heading * radius;
        _points[1] = centre - Heading * radius * 0.7f + side * radius * 0.7f;
        _points[2] = centre - Heading * radius * 0.7f - side * radius * 0.7f;
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _points, Color);
    }
}
