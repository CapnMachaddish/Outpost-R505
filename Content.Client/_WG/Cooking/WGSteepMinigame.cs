using System.Linq;
using System.Numerics;
using Robust.Client.Graphics;

namespace Content.Client._WG.Cooking;

/// <summary>
/// The steeping minigame: dunk the leaves in time, pressing as each closing ring meets the rim, and watch the water
/// take its colour.
/// </summary>
public sealed class WGSteepMinigame : WGMinigame
{
    private static readonly Color WallColor = Color.FromHex("#3B3A44");
    private static readonly Color TableColor = Color.FromHex("#6A4C31");
    private static readonly Color KettleColor = Color.FromHex("#4A4E5A");
    private static readonly Color KettleLight = Color.FromHex("#7C8291");
    private static readonly Color WaterColor = Color.FromHex("#BFD9E8");
    private static readonly Color ChainColor = Color.FromHex("#C9C9D4");
    private static readonly Color BallColor = Color.FromHex("#8E8E9C");
    private static readonly Color RingColor = Color.FromHex("#FFFFFF");

    /// <summary>Dunks in a round, and the seconds between them.</summary>
    private const int Dunks = 6;
    private const float Beat = 1.05f;

    /// <summary>How far off the beat a dunk still counts, in seconds; dead on is a full dunk.</summary>
    private new const float Window = 0.3f;

    /// <summary>The colour the brew comes to when steeped well.</summary>
    public Color Brew = Color.FromHex("#8A4A1E");

    private readonly List<float> _scores = new();
    private float _time;
    private float _dunk;
    private bool _pressed;

    protected override void Begin()
    {
        _scores.Clear();
        _time = -0.6f;
        _dunk = 0f;
        _pressed = false;
        Note = Loc.GetString("wg-steep-game-start");
    }

    /// <summary>Seconds until the beat now coming, negative once it has gone by.</summary>
    private float ToBeat => Beat - _time;

    protected override void Pressed(Vector2 at)
    {
        if (!Started)
        {
            Started = true;
            Note = Loc.GetString("wg-steep-game-wait");
            return;
        }

        Dunk();
    }

    private void Dunk()
    {
        // One dunk to a beat; a second press before the next ring is ignored.
        if (_pressed || _scores.Count >= Dunks)
            return;
        _pressed = true;
        _dunk = 1f;
        var off = MathF.Abs(ToBeat);
        var score = Math.Clamp(1f - off / Window, 0f, 1f);
        _scores.Add(score);
        Note = Loc.GetString(score >= 0.75f ? "wg-steep-game-good" : score >= 0.4f ? "wg-steep-game-fair" : "wg-steep-game-poor");
    }

    protected override void Tick(float dt)
    {
        _dunk = Math.Max(0f, _dunk - dt * 2.2f);
        if (Demo)
        {
            Started = true;
            if (!_pressed && ToBeat <= 0.03f)
                Dunk();
        }

        if (!Started)
            return;

        _time += dt;
        if (_time < Beat + Window)
            return;

        // The beat has gone by: a ring nobody dunked on is a miss, and the next one starts.
        if (!_pressed)
        {
            _scores.Add(0f);
            Note = Loc.GetString("wg-steep-game-missed");
        }

        _pressed = false;
        _time -= Beat;
        if (_scores.Count >= Dunks)
            End(_scores.Sum() / Dunks, "wg-steep-game-done");
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var s = UIScale;
        var size = PixelSize;
        handle.DrawRect(new UIBox2(0, 0, size.X, size.Y), WallColor);
        var table = size.Y * 0.8f;
        handle.DrawRect(new UIBox2(0, table, size.X, size.Y), TableColor);

        // The kettle, cut away to show the water, darker with every dunk that landed.
        var centre = new Vector2(size.X * 0.5f, size.Y * 0.56f);
        var rx = Math.Min(size.X * 0.24f, size.Y * 0.34f);
        var ry = rx * 0.8f;
        var steeped = Math.Clamp(_scores.Sum() / Dunks, 0f, 1f);
        Ellipse(handle, new Vector2(centre.X, table + 4f * s), rx * 0.9f, 8f * s, Color.Black.WithAlpha(0.3f));
        Stroke(handle, centre + new Vector2(rx * 0.85f, -ry * 0.1f), centre + new Vector2(rx * 1.5f, -ry * 0.75f), 14f * s, KettleColor);
        Ellipse(handle, centre, rx, ry, KettleColor);
        Ellipse(handle, centre + new Vector2(0, ry * 0.08f), rx * 0.88f, ry * 0.82f, Mix(WaterColor, Brew, steeped));
        Ellipse(handle, centre + new Vector2(-rx * 0.35f, -ry * 0.3f), rx * 0.3f, ry * 0.2f, Color.White.WithAlpha(0.12f));
        handle.DrawRect(new UIBox2(centre.X - rx * 0.5f, centre.Y - ry - 6f * s, centre.X + rx * 0.5f, centre.Y - ry * 0.72f), KettleLight);

        // Colour bleeding out of the leaves as they go under.
        if (_dunk > 0f)
        {
            for (var i = 0; i < 5; i++)
            {
                var a = i * MathF.Tau / 5f + Clock;
                Disc(handle, centre + new Vector2(MathF.Cos(a), MathF.Sin(a) * 0.6f) * rx * 0.35f * (1f - _dunk * 0.5f), rx * 0.14f, Brew.WithAlpha(0.35f * _dunk));
            }
        }

        // The leaves in their ball on a chain: up out of the water, and down into it on a dunk.
        var top = new Vector2(centre.X, centre.Y - ry - 40f * s);
        var ball = new Vector2(centre.X, centre.Y - ry * 0.55f + ry * 0.75f * Smooth(_dunk));
        Stroke(handle, top, ball, 2f * s, ChainColor);
        Disc(handle, ball, rx * 0.13f, BallColor);
        Disc(handle, ball, rx * 0.08f, Mix(BallColor, Brew, 0.6f));

        // The ring closing on the rim: press as the two meet.
        var rim = rx * 1.12f;
        Ring(handle, centre, rim, 3f * s, GoldColor.WithAlpha(0.9f));
        if (Started && !Over && !_pressed && ToBeat > -Window)
        {
            var wide = rim * (1f + 1.1f * Math.Clamp(ToBeat / Beat, 0f, 1f));
            Ring(handle, centre, wide, 2.5f * s, RingColor.WithAlpha(0.35f + 0.6f * (1f - Math.Clamp(ToBeat / Beat, 0f, 1f))));
        }

        Pips(handle, new Vector2(16f * s, 16f * s), s, Dunks, _scores);
    }

    /// <summary>A ring, as a run of short strokes round a circle.</summary>
    private void Ring(DrawingHandleScreen handle, Vector2 centre, float radius, float width, Color color)
    {
        const int steps = 40;
        for (var i = 0; i < steps; i++)
        {
            var a = i * MathF.Tau / steps;
            var b = (i + 1) * MathF.Tau / steps;
            Stroke(handle, centre + new Vector2(MathF.Cos(a), MathF.Sin(a) * 0.82f) * radius, centre + new Vector2(MathF.Cos(b), MathF.Sin(b) * 0.82f) * radius, width, color);
        }
    }
}
