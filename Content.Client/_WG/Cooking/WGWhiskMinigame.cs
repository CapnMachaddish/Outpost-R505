using System.Numerics;
using Robust.Client.Graphics;

namespace Content.Client._WG.Cooking;

/// <summary>
/// The whisking minigame: beat round the bowl at a steady pace, quick enough to mix and not so quick that it flies
/// out, until the batter is smooth.
/// </summary>
public sealed class WGWhiskMinigame : WGMinigame
{
    private static readonly Color BowlColor = Color.FromHex("#8A6A4A");
    private static readonly Color BowlRim = Color.FromHex("#A9855E");
    private static readonly Color BatterColor = Color.FromHex("#F0DFA8");
    private static readonly Color BatterDark = Color.FromHex("#D9C27E");
    private static readonly Color LumpColor = Color.FromHex("#FFF6DA");
    private static readonly Color WireColor = Color.FromHex("#D5D5E0");
    private static readonly Color SlowColor = Color.FromHex("#7FA6E8");
    private static readonly Color FastColor = Color.FromHex("#E0624A");

    /// <summary>Turns round the bowl that finish the whisking.</summary>
    private const float Turns = 8f;

    /// <summary>The pace to keep, in turns a second: slower mixes nothing, faster splashes.</summary>
    private const float PaceFrom = 0.8f;
    private const float PaceTo = 1.9f;
    private const float PaceTop = 3f;

    private float _total;
    private float _good;
    private float _pace;
    private float _angle;
    private float _swirl;
    private float _moved;
    private Vector2? _last;
    private int _way;

    protected override void Begin()
    {
        _total = _good = _pace = _moved = 0f;
        _last = null;
        _way = 0;
        Note = Loc.GetString("wg-whisk-game-start");
    }

    private Vector2 Centre => new(Size.X * 0.42f, Size.Y * 0.5f);
    private float Radius => Math.Min(Size.X * 0.36f, Size.Y * 0.44f);

    protected override void Pressed(Vector2 at)
    {
        Started = true;
        _last = at - Centre;
    }

    protected override void Released(Vector2 at)
    {
        _last = null;
    }

    protected override void Moved(Vector2 at, Vector2 by)
    {
        if (!Held || _last is not { } last || Demo)
            return;

        var now = at - Centre;
        var step = MathF.Atan2(now.Y, now.X) - MathF.Atan2(last.Y, last.X);
        if (step > MathF.PI)
            step -= MathF.Tau;
        else if (step < -MathF.PI)
            step += MathF.Tau;
        _last = now;
        _angle = MathF.Atan2(now.Y, now.X);
        if (MathF.Abs(step) < 0.001f)
            return;

        // Round one way only, the way it started; sawing back and forth mixes nothing.
        if (_way == 0)
            _way = Math.Sign(step);
        if (Math.Sign(step) == _way)
            _moved += MathF.Abs(step);
    }

    protected override void Tick(float dt)
    {
        if (Demo)
        {
            Started = true;
            _moved += dt * MathF.Tau * (1.35f + 0.9f * MathF.Sin(Clock * 0.9f));
            _angle += dt * MathF.Tau * 1.35f;
        }

        if (!Started)
            return;

        // The pace is what was turned this frame, smoothed so a single jerk doesn't swing it.
        var turned = _moved / MathF.Tau;
        _moved = 0f;
        _pace += (turned / Math.Max(dt, 0.001f) - _pace) * Math.Min(1f, dt * 6f);
        _swirl += turned * MathF.Tau;
        _total += turned;
        if (_pace >= PaceFrom && _pace <= PaceTo)
            _good += turned;

        Note = Loc.GetString(_pace < PaceFrom ? "wg-whisk-game-slow" : _pace > PaceTo ? "wg-whisk-game-fast" : "wg-whisk-game-right");
        if (_total >= Turns)
            End(_good / _total, "wg-whisk-game-done");
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var s = UIScale;
        var size = PixelSize;
        Board(handle, new UIBox2(0, 0, size.X, size.Y), s, false);

        var centre = Centre * s;
        var radius = Radius * s;
        var smooth = Math.Clamp(_good / Turns, 0f, 1f);

        // The bowl from above, the batter in it turning with the whisk.
        Disc(handle, centre + new Vector2(0, 6f * s), radius * 1.04f, Color.Black.WithAlpha(0.3f));
        Disc(handle, centre, radius, BowlRim);
        Disc(handle, centre, radius * 0.93f, BowlColor);
        Disc(handle, centre, radius * 0.86f, Mix(BatterDark, BatterColor, smooth));
        for (var arm = 0; arm < 3; arm++)
        {
            var from = _swirl + arm * MathF.Tau / 3f;
            for (var t = 0.15f; t < 0.95f; t += 0.1f)
            {
                var a = from + t * 2f;
                var b = from + (t + 0.1f) * 2f;
                Stroke(handle, centre + new Vector2(MathF.Cos(a), MathF.Sin(a)) * radius * 0.82f * t,
                    centre + new Vector2(MathF.Cos(b), MathF.Sin(b)) * radius * 0.82f * (t + 0.1f), 2f * s, Color.White.WithAlpha(0.14f));
            }
        }

        // Lumps of flour, fewer as it comes smooth.
        for (var i = 0; i < 26; i++)
        {
            if (Scatter(i * 7 + 2) < smooth)
                continue;
            var a = Scatter(i * 7) * MathF.Tau + _swirl * (0.4f + 0.4f * Scatter(i * 7 + 3));
            var r = radius * 0.78f * MathF.Sqrt(Scatter(i * 7 + 1));
            Disc(handle, centre + new Vector2(MathF.Cos(a), MathF.Sin(a)) * r, (2f + 3f * Scatter(i * 7 + 4)) * s, LumpColor);
        }

        // Batter flying out when it is beaten too fast.
        if (_pace > PaceTo)
        {
            for (var i = 0; i < 8; i++)
            {
                var life = (Clock * 2f + Scatter(i * 11)) % 1f;
                var a = Scatter(i * 11 + 1) * MathF.Tau;
                Disc(handle, centre + new Vector2(MathF.Cos(a), MathF.Sin(a)) * radius * (0.9f + 0.5f * life), 3f * s, BatterColor.WithAlpha(1f - life));
            }
        }

        // The whisk: a handle out to the hand, and its wires in the batter.
        var head = centre + new Vector2(MathF.Cos(_angle), MathF.Sin(_angle)) * radius * 0.5f;
        var grip = centre + new Vector2(MathF.Cos(_angle), MathF.Sin(_angle)) * radius * 1.25f;
        Stroke(handle, head, grip, 6f * s, WireColor);
        for (var i = -1; i <= 1; i++)
            Turned(handle, head, radius * 0.2f, radius * (0.05f + 0.05f * MathF.Abs(i)), _angle + i * 0.5f, WireColor.WithAlpha(0.75f));

        // The pace, on a gauge down the right: blue for too slow, gold to hold, red for too fast.
        var gauge = new UIBox2(size.X - 60f * s, 12f * s, size.X - 14f * s, size.Y - 34f * s);
        Plate(handle, gauge, 8f * s, PanelColor);
        float Y(float pace) => gauge.Bottom - 8f * s - (gauge.Height - 16f * s) * Math.Clamp(pace / PaceTop, 0f, 1f);
        var inner = new UIBox2(gauge.Left + 12f * s, Y(PaceTop), gauge.Right - 12f * s, Y(0f));
        handle.DrawRect(new UIBox2(inner.Left, Y(PaceFrom), inner.Right, inner.Bottom), SlowColor.WithAlpha(0.45f));
        handle.DrawRect(new UIBox2(inner.Left, Y(PaceTo), inner.Right, Y(PaceFrom)), GoldColor.WithAlpha(_pace >= PaceFrom && _pace <= PaceTo ? 0.9f : 0.5f));
        handle.DrawRect(new UIBox2(inner.Left, inner.Top, inner.Right, Y(PaceTo)), FastColor.WithAlpha(0.45f));
        var needle = Y(_pace);
        handle.DrawRect(new UIBox2(gauge.Left + 4f * s, needle - 2f * s, gauge.Right - 4f * s, needle + 2f * s), Color.White);

        // How far along the whisking is, across the bottom.
        var bar = new UIBox2(14f * s, size.Y - 20f * s, size.X - 14f * s, size.Y - 8f * s);
        Plate(handle, bar, 5f * s, PanelColor);
        var done = Math.Clamp(_total / Turns, 0f, 1f);
        if (done > 0.02f)
            Plate(handle, new UIBox2(bar.Left, bar.Top, bar.Left + bar.Width * done, bar.Bottom), 5f * s, Mix(BatterDark, GoldColor, smooth));
    }
}
