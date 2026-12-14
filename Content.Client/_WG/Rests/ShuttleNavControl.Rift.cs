using System.Numerics;
using Robust.Client.Graphics;

namespace Content.Client.Shuttles.UI;

/// <summary>
/// A rift on a scope: a shadow the scanner reads nothing in, a ring of light held round it, a tilted disc with a knot of
/// light going round, and space falling in. Steady where the Pyramid's signature stutters.
/// </summary>
public partial class ShuttleNavControl
{
    /// <summary>How far the disc leans on the scope, in radians.</summary>
    private const float WgRiftTilt = -0.38f;

    private readonly Vector2[] _wgRiftArc = new Vector2[21];

    private void WgDrawRiftBlip(DrawingHandleScreen handle, Vector2 position, Box2Rotated bounds, Color color)
    {
        // The control's one clock is the Pyramid signature's (ShuttleNavControl.Pyramid.cs).
        var time = (float) _wgPyramidTiming.RealTime.TotalSeconds;
        var core = MathF.Max(5f, (bounds.Box.Width + bounds.Box.Height) * 0.16f);

        // Space falling in: rings that start wide and faint and close on it one after another, quicker at the end.
        const int rings = 3;
        const float fall = 4.5f;
        for (var ring = 0; ring < rings; ring++)
        {
            var t = (time / fall + ring / (float) rings) % 1f;
            handle.DrawCircle(position, core * (1.5f + 5f * (1f - t * t)), color.WithAlpha(0.08f + 0.42f * t), false);
        }

        // The far side of the disc first: the shadow hides the middle of it.
        WgDrawRiftDisc(handle, position, core, color, time, false);
        handle.DrawCircle(position, core, Color.Black.WithAlpha(0.92f), true);
        handle.DrawCircle(position, core * 1.12f, Color.White.WithAlpha(0.9f), false);
        handle.DrawCircle(position, core * 1.32f, color.WithAlpha(0.6f), false);
        WgDrawRiftDisc(handle, position, core, color, time, true);
    }

    /// <summary>One half of the disc, the near or the far, and the knot of light if it is on that half.</summary>
    private void WgDrawRiftDisc(DrawingHandleScreen handle, Vector2 position, float core, Color color, float time, bool near)
    {
        // Screen space: y grows downward, so the near half is the lower one.
        var start = near ? 0f : MathF.PI;
        for (var i = 0; i < _wgRiftArc.Length; i++)
        {
            _wgRiftArc[i] = WgRiftDiscPoint(position, core, start + MathF.PI * i / (_wgRiftArc.Length - 1));
        }

        handle.DrawPrimitives(DrawPrimitiveTopology.LineStrip, _wgRiftArc, color.WithAlpha(near ? 0.95f : 0.45f));

        var knot = time * 0.8f % MathF.Tau;
        if (knot < MathF.PI == near)
            handle.DrawCircle(WgRiftDiscPoint(position, core, knot), MathF.Max(1.5f, core * 0.22f), Color.White.WithAlpha(near ? 0.95f : 0.5f), true);
    }

    private static Vector2 WgRiftDiscPoint(Vector2 position, float core, float angle)
    {
        var flat = new Vector2(MathF.Cos(angle) * core * 3.1f, MathF.Sin(angle) * core * 0.75f);
        var (sin, cos) = MathF.SinCos(WgRiftTilt);
        return position + new Vector2(flat.X * cos - flat.Y * sin, flat.X * sin + flat.Y * cos);
    }
}
