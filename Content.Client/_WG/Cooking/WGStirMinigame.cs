using System.Numerics;
using Robust.Client.Graphics;

namespace Content.Client._WG.Cooking;

/// <summary>The stirring minigame: three turns round the pot, one way, with the spoon kept inside its ring.</summary>
public sealed class WGStirMinigame : WGMinigame
{
    private static readonly Color StoveColor = Color.FromHex("#1E1E23");
    private static readonly Color StoveEdge = Color.FromHex("#2C2C33");
    private static readonly Color PotColor = Color.FromHex("#2E2E34");
    private static readonly Color RimColor = Color.FromHex("#5B5B66");
    private static readonly Color RimLight = Color.FromHex("#80808E");
    private static readonly Color SpoonColor = Color.FromHex("#C8A070");
    private static readonly Color SpoonDark = Color.FromHex("#8B6A45");
    private static readonly Color DoneColor = Color.FromHex("#6FCF6F");

    /// <summary>Turns that finish the stir.</summary>
    private const float Turns = 3f;

    /// <summary>The ring the spoon should stay in, as shares of the pot's radius.</summary>
    private const float Inner = 0.35f;
    private const float Outer = 0.85f;

    /// <summary>The soup's colour, tinting the pot's surface.</summary>
    public Color Soup = Color.FromHex("#A07040");

    private float _good;
    private float _total;
    private float _swirl;
    private float _demo;
    private bool _inside;
    private Vector2? _last;
    private Vector2 _spoon;

    /// <summary>The way round the stir goes, set by its first stroke: 1 or -1, 0 before it starts.</summary>
    private int _way;

    protected override void Begin()
    {
        _good = _total = _demo = 0f;
        _last = null;
        _way = 0;
        _inside = true;
        _spoon = Centre + new Vector2(Radius * 0.6f, 0);
        Note = Loc.GetString("wg-stir-game-start");
    }

    /// <summary>The share of the three turns done so far, 0 to 1.</summary>
    public float Progress => Math.Clamp(_total / (Turns * MathF.Tau), 0f, 1f);

    private Vector2 Centre => Size / 2f;
    private float Radius => Math.Min(Size.X, Size.Y) * 0.4f;

    protected override void Pressed(Vector2 at)
    {
        Started = true;
        _last = at - Centre;
        _spoon = at;
    }

    protected override void Released(Vector2 at)
    {
        _last = null;
    }

    protected override void Moved(Vector2 at, Vector2 by)
    {
        if (Demo)
            return;
        _spoon = at;
        if (Held && _last != null)
            Turn(at - Centre);
    }

    /// <summary>Takes the spoon on to a point, counting how far round it has gone and how much of that was inside the ring.</summary>
    private void Turn(Vector2 now)
    {
        if (_last is not { } last)
        {
            _last = now;
            return;
        }

        var step = MathF.Atan2(now.Y, now.X) - MathF.Atan2(last.Y, last.X);
        if (step > MathF.PI)
            step -= MathF.Tau;
        else if (step < -MathF.PI)
            step += MathF.Tau;

        // Only turning one way round counts, the way the stir started; wiggling the spoon back and forth does nothing.
        _last = now;
        if (Math.Abs(step) < 0.001f)
            return;
        if (_way == 0)
            _way = Math.Sign(step);
        if (Math.Sign(step) != _way)
            return;

        var turn = Math.Abs(step);
        var reach = now.Length() / Math.Max(1f, Radius);
        _inside = reach >= Inner && reach <= Outer;
        _total += turn;
        if (_inside)
            _good += turn;
        _swirl += step;
        Note = Loc.GetString(_inside ? "wg-stir-game-right" : reach < Inner ? "wg-stir-game-in" : "wg-stir-game-out");

        if (_total >= Turns * MathF.Tau)
            End(_good / _total, "wg-stir-game-done");
    }

    protected override void Tick(float dt)
    {
        // The soup keeps turning a little after each stroke.
        _swirl += dt * (0.4f + 2f * Progress) * (_way == 0 ? 1 : _way);
        if (!Demo)
            return;

        // The preview stirs itself, drifting out of the ring now and then.
        Started = true;
        _demo += dt * 3.2f;
        var reach = 0.6f + 0.32f * MathF.Sin(_demo * 0.7f);
        var now = new Vector2(MathF.Cos(_demo), MathF.Sin(_demo)) * Radius * reach;
        _spoon = Centre + now;
        Turn(now);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var s = UIScale;
        var size = PixelSize;
        var centre = Centre * s;
        var radius = Radius * s;

        // The stove's top, and the pot on it seen from above.
        handle.DrawRect(new UIBox2(0, 0, size.X, size.Y), StoveColor);
        for (var x = 40f * s; x < size.X; x += 80f * s)
            handle.DrawRect(new UIBox2(x, 0, x + 1.5f * s, size.Y), StoveEdge);
        Disc(handle, centre + new Vector2(0, 7f * s), radius * 1.14f, Color.Black.WithAlpha(0.35f));
        Plate(handle, new UIBox2(centre.X - radius * 1.45f, centre.Y - 9f * s, centre.X + radius * 1.45f, centre.Y + 9f * s), 8f * s, RimColor);
        Disc(handle, centre, radius * 1.1f, RimColor);
        Disc(handle, centre, radius * 1.04f, RimLight);
        Disc(handle, centre, radius, PotColor);
        Disc(handle, centre, radius * 0.95f, Soup);
        Disc(handle, centre, radius * 0.95f, Color.Black.WithAlpha(0.12f));
        Disc(handle, centre, radius * 0.8f, Soup);

        // Swirls on the soup, turning with the spoon.
        for (var arm = 0; arm < 4; arm++)
        {
            var start = _swirl + arm * MathF.PI / 2f;
            for (var t = 0f; t < 0.92f; t += 0.08f)
            {
                var a = start + t * 2.2f;
                var b = start + (t + 0.08f) * 2.2f;
                Stroke(handle, centre + new Vector2(MathF.Cos(a), MathF.Sin(a)) * radius * (0.15f + 0.75f * t),
                    centre + new Vector2(MathF.Cos(b), MathF.Sin(b)) * radius * (0.15f + 0.75f * (t + 0.08f)), 2f * s, Color.White.WithAlpha(0.2f));
            }
        }

        // The ring to stir in: gold while the spoon is in it.
        var ring = (_inside ? GoldColor : Color.White).WithAlpha(_inside ? 0.75f : 0.4f);
        Ring(handle, centre, radius * Outer, 2.5f * s, ring, 0f, MathF.Tau);
        Ring(handle, centre, radius * Inner, 2.5f * s, ring, 0f, MathF.Tau);

        // How far round it has gone, on the rim.
        Ring(handle, centre, radius * 1.07f, 5f * s, DoneColor, -MathF.PI / 2f, Progress * MathF.Tau);

        // The spoon: its bowl in the soup, its handle out toward the cook.
        var spoon = _spoon * s;
        var out_ = spoon - centre;
        var away = out_.LengthSquared() > 1f ? Vector2.Normalize(out_) : new Vector2(1f, 0f);
        Stroke(handle, spoon, spoon + away * radius * 0.75f + new Vector2(0, radius * 0.25f), 7f * s, SpoonDark);
        Stroke(handle, spoon, spoon + away * radius * 0.75f + new Vector2(0, radius * 0.25f), 4f * s, SpoonColor);
        Disc(handle, spoon, 11f * s, SpoonDark);
        Disc(handle, spoon, 8.5f * s, SpoonColor);
    }

    /// <summary>An arc of a ring, as a run of short strokes.</summary>
    private void Ring(DrawingHandleScreen handle, Vector2 centre, float radius, float width, Color color, float from, float sweep)
    {
        var steps = Math.Max(1, (int) (48 * sweep / MathF.Tau));
        for (var i = 0; i < steps; i++)
        {
            var a = from + sweep * i / steps;
            var b = from + sweep * (i + 1) / steps;
            Stroke(handle, centre + new Vector2(MathF.Cos(a), MathF.Sin(a)) * radius, centre + new Vector2(MathF.Cos(b), MathF.Sin(b)) * radius, width, color);
        }
    }
}
