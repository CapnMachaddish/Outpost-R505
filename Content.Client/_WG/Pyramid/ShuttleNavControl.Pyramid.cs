using System.Numerics;
using Robust.Client.Graphics;
using Robust.Shared.Timing;

namespace Content.Client.Shuttles.UI;

/// <summary>
/// The Pyramid on a scope. The scanner can't settle on what it is: an eye in a triangle that stutters and turns over,
/// broken rings that never close, echoes of it where it isn't, and static along the line the sweep last read it on.
/// </summary>
public partial class ShuttleNavControl
{
    [Dependency] private IGameTiming _wgPyramidTiming = default!;

    private static readonly Color WgPyramidPale = Color.FromHex("#9fd3ff");
    private static readonly Color WgPyramidVoid = Color.FromHex("#c58cff");
    private readonly Vector2[] _wgPyramidGlyph = new Vector2[4];
    private readonly Vector2[] _wgPyramidArc = new Vector2[10];

    /// <summary>A number from 0 to 1 that holds for one step of time and then jumps.</summary>
    private static float WgPyramidNoise(int step, int salt)
    {
        var n = unchecked((uint) (step * 374761393 + salt * 668265263));
        n = (n ^ (n >> 13)) * 1274126177u;
        return ((n ^ (n >> 16)) & 0xffff) / 65535f;
    }

    private void WgDrawPyramidBlip(DrawingHandleScreen handle, Vector2 position, Box2Rotated bounds, Color color)
    {
        var time = (float) _wgPyramidTiming.RealTime.TotalSeconds;
        var size = MathF.Max(6f, (bounds.Box.Width + bounds.Box.Height) * 0.25f);
        // The reading changes eleven times a second, in jumps, like a display losing a number.
        var step = (int) (time * 11f);

        // Rings that never close: three broken arcs turning against each other, breathing out and in.
        for (var ring = 0; ring < 3; ring++)
        {
            var radius = size * (1.9f + ring * 1.15f) * (1f + 0.12f * MathF.Sin(time * (1.3f + ring * 0.7f)));
            var turn = time * (0.9f - ring * 0.65f) * (ring % 2 == 0 ? 1f : -1f);
            var gaps = 3 + ring;
            for (var arc = 0; arc < gaps; arc++)
            {
                if (WgPyramidNoise(step / 3, ring * 17 + arc) < 0.22f)
                    continue;

                var start = turn + arc * MathF.Tau / gaps;
                var sweep = MathF.Tau / gaps * 0.62f;
                for (var i = 0; i < _wgPyramidArc.Length; i++)
                {
                    var angle = start + sweep * i / (_wgPyramidArc.Length - 1);
                    _wgPyramidArc[i] = position + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius;
                }

                handle.DrawPrimitives(DrawPrimitiveTopology.LineStrip, _wgPyramidArc,
                    (ring == 1 ? WgPyramidPale : color).WithAlpha(0.5f - ring * 0.12f));
            }
        }

        // Echoes: the same contact, read where it isn't, for a few frames at a time.
        for (var echo = 0; echo < 3; echo++)
        {
            var slot = step / 2 + echo * 5;
            if (WgPyramidNoise(slot, 40 + echo) > 0.38f)
                continue;

            var bearing = WgPyramidNoise(slot, 50 + echo) * MathF.Tau;
            var far = size * (3f + 7f * WgPyramidNoise(slot, 60 + echo));
            WgDrawPyramidGlyph(handle, position + new Vector2(MathF.Cos(bearing), MathF.Sin(bearing)) * far, size * 0.8f,
                WgPyramidVoid.WithAlpha(0.3f), false, 0f);
        }

        // Static: a short run of blocks along one row through it, as if a line of the display had slipped.
        var row = position.Y + (WgPyramidNoise(step, 3) - 0.5f) * size * 2.4f;
        var blocks = 3 + (int) (WgPyramidNoise(step, 4) * 5f);
        for (var i = 0; i < blocks; i++)
        {
            var x = position.X + (WgPyramidNoise(step, 70 + i) - 0.5f) * size * 9f;
            var width = 2f + WgPyramidNoise(step, 80 + i) * size;
            handle.DrawRect(new UIBox2(x, row - 1f, x + width, row + 1f),
                (i % 2 == 0 ? WgPyramidPale : color).WithAlpha(0.55f));
        }

        // The thing itself: a hollow triangle that jumps a pixel or two, now and then read upside down, with an eye
        // that is sometimes not there.
        var jitter = new Vector2(WgPyramidNoise(step, 1) - 0.5f, WgPyramidNoise(step, 2) - 0.5f) * size * 0.45f;
        var flipped = WgPyramidNoise(step / 4, 9) < 0.14f;
        WgDrawPyramidGlyph(handle, position + jitter, size, color.WithAlpha(0.95f), true, flipped ? MathF.PI : 0f);
        if (WgPyramidNoise(step, 11) > 0.2f)
        {
            var eye = position + jitter + new Vector2(0f, flipped ? size * 0.15f : -size * 0.15f);
            handle.DrawCircle(eye, size * 0.3f, WgPyramidPale.WithAlpha(0.95f), false);
            handle.DrawCircle(eye, MathF.Max(1f, size * 0.12f), color, true);
        }
    }

    /// <summary>A triangle outline, with a second one a hair off it when it is the real contact.</summary>
    private void WgDrawPyramidGlyph(DrawingHandleScreen handle, Vector2 at, float size, Color color, bool doubled, float turn)
    {
        for (var pass = 0; pass < (doubled ? 2 : 1); pass++)
        {
            var scale = size * (pass == 0 ? 1f : 1.28f);
            for (var i = 0; i < 4; i++)
            {
                // Screen space: y grows downward, so the apex is at -y.
                var angle = turn - MathF.PI / 2f + i * MathF.Tau / 3f;
                _wgPyramidGlyph[i] = at + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * scale;
            }

            handle.DrawPrimitives(DrawPrimitiveTopology.LineStrip, _wgPyramidGlyph, pass == 0 ? color : color.WithAlpha(color.A * 0.4f));
        }
    }
}
