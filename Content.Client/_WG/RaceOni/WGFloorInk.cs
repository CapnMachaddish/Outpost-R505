using System.Numerics;
using Robust.Client.Graphics;

namespace Content.Client._WG.RaceOni;

/// <summary>Draws thick lines on the floor for an Oni's signs.</summary>
public static class WGFloorInk
{
    /// <summary>A line of some width through the points, back to the first one if it is closed.</summary>
    public static void Ribbon(DrawingHandleWorld handle, IReadOnlyList<Vector2> path, float width, Color color, bool closed)
    {
        var count = path.Count;
        if (count < 2)
            return;

        var ends = closed ? count + 1 : count;
        var strip = new Vector2[ends * 2];
        for (var i = 0; i < ends; i++)
        {
            var at = path[i % count];
            var before = closed ? path[(i + count - 1) % count] : path[Math.Max(i - 1, 0)];
            var after = closed ? path[(i + 1) % count] : path[Math.Min(i + 1, count - 1)];
            var way = after - before;
            var side = way.LengthSquared() < 1e-6f ? Vector2.Zero : Vector2.Normalize(new Vector2(-way.Y, way.X)) * width / 2f;
            strip[i * 2] = at + side;
            strip[i * 2 + 1] = at - side;
        }

        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, strip, color);
    }

    /// <summary>A closed line around a spot, its distance from the middle given by the angle.</summary>
    public static void Ring(DrawingHandleWorld handle, Vector2 middle, Func<float, float> radius, float width, Color color, float turn, int points = 48)
    {
        var path = new Vector2[points];
        for (var i = 0; i < points; i++)
        {
            var angle = i * MathF.Tau / points;
            path[i] = middle + new Vector2(MathF.Cos(angle + turn), MathF.Sin(angle + turn)) * radius(angle);
        }

        Ribbon(handle, path, width, color, true);
    }
}
