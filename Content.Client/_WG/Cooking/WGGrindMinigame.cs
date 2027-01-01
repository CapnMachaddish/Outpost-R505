using System.Linq;
using System.Numerics;
using Robust.Client.Graphics;

namespace Content.Client._WG.Cooking;

/// <summary>
/// The grinding minigame: twist the mill one way and then the other, full twists at an even pace, while the pepper
/// falls on the dish below.
/// </summary>
public sealed class WGGrindMinigame : WGMinigame
{
    private static readonly Color WallColor = Color.FromHex("#3B3A44");
    private static readonly Color TableColor = Color.FromHex("#6A4C31");
    private static readonly Color PlateColor = Color.FromHex("#D9D9E2");
    private static readonly Color PlateShade = Color.FromHex("#B4B4C0");
    private static readonly Color WoodColor = Color.FromHex("#8B5A36");
    private static readonly Color WoodDark = Color.FromHex("#5E3A20");
    private static readonly Color CapColor = Color.FromHex("#C9C9D4");
    private static readonly Color PepperColor = Color.FromHex("#2A2420");

    /// <summary>Twists in a round.</summary>
    private const int Twists = 8;

    /// <summary>How far the hand must travel for a full twist, as a share of the width.</summary>
    private const float Travel = 0.16f;

    /// <summary>Seconds a twist may take and still be in step with the last.</summary>
    private const float PaceFrom = 0.2f;
    private const float PaceTo = 0.75f;

    /// <summary>The picture of the dish being seasoned; a plain plate of food if there is none.</summary>
    public Texture? Dish;

    private readonly List<float> _scores = new();
    private float _twist;
    private float _since;
    private float _cap;
    private float _fall;
    private int _way = 1;

    protected override void Begin()
    {
        _scores.Clear();
        _twist = _since = _cap = _fall = 0f;
        _way = 1;
        Note = Loc.GetString("wg-grind-game-start");
    }

    protected override void Pressed(Vector2 at)
    {
        Started = true;
    }

    protected override void Moved(Vector2 at, Vector2 by)
    {
        if (Held && !Demo && Size.X > 0f)
            Turn(by.X / Size.X);
    }

    /// <summary>Turns the mill's top by a share of the width; a full twist the wanted way counts, and the way then swaps.</summary>
    private void Turn(float by)
    {
        _cap += by * 9f;
        // Only travel the wanted way builds the twist; going back undoes nothing.
        if (Math.Sign(by) != _way)
            return;

        _twist += MathF.Abs(by);
        _fall = 1f;
        if (_twist < Travel)
            return;

        // In step with the last one, it grinds fine; rushed or dawdled, it grinds coarse.
        var even = _scores.Count == 0 || _since >= PaceFrom && _since <= PaceTo;
        _scores.Add(even ? 1f : 0.45f);
        Note = Loc.GetString(even ? "wg-grind-game-good" : _since < PaceFrom ? "wg-grind-game-fast" : "wg-grind-game-slow");
        _twist = 0f;
        _since = 0f;
        _way = -_way;
        if (_scores.Count >= Twists)
            End(_scores.Sum() / Twists, "wg-grind-game-done");
    }

    protected override void Tick(float dt)
    {
        _fall = Math.Max(0f, _fall - dt * 2f);
        if (Demo)
        {
            Started = true;
            Turn(_way * dt * Travel / 0.42f);
        }

        if (Started)
            _since += dt;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var s = UIScale;
        var size = PixelSize;
        handle.DrawRect(new UIBox2(0, 0, size.X, size.Y), WallColor);
        var table = size.Y * 0.72f;
        handle.DrawRect(new UIBox2(0, table, size.X, size.Y), TableColor);

        // The dish on its plate, more pepper on it with every twist.
        var plate = new Vector2(size.X * 0.5f, table + (size.Y - table) * 0.42f);
        var rx = size.X * 0.24f;
        Ellipse(handle, plate + new Vector2(0, 5f * s), rx * 1.02f, rx * 0.3f, Color.Black.WithAlpha(0.3f));
        Ellipse(handle, plate, rx, rx * 0.28f, PlateShade);
        Ellipse(handle, plate - new Vector2(0, 2f * s), rx * 0.92f, rx * 0.24f, PlateColor);
        var side = Math.Min(rx * 1.1f, size.Y * 0.3f);
        if (Dish != null)
            handle.DrawTextureRect(Dish, new UIBox2(plate.X - side / 2f, plate.Y - side * 0.8f, plate.X + side / 2f, plate.Y + side * 0.2f));
        else
            Ellipse(handle, plate - new Vector2(0, side * 0.2f), side * 0.42f, side * 0.24f, Color.FromHex("#C9925A"));
        var ground = _scores.Count * 5;
        for (var i = 0; i < ground; i++)
        {
            var at = plate + new Vector2((Scatter(i * 5 + 1) * 2f - 1f) * side * 0.4f, -side * 0.25f + (Scatter(i * 5 + 2) * 2f - 1f) * side * 0.16f);
            handle.DrawRect(UIBox2.FromDimensions(at, new Vector2(2f * s)), PepperColor);
        }

        // The mill above it: a turned wooden body, and a metal top that swings with the hand.
        var mill = new Vector2(size.X * 0.5f, size.Y * 0.3f);
        var w = size.X * 0.07f;
        var h = size.Y * 0.2f;
        Plate(handle, new UIBox2(mill.X - w, mill.Y - h, mill.X + w, mill.Y + h), w * 0.6f, WoodDark);
        Plate(handle, new UIBox2(mill.X - w * 0.82f, mill.Y - h, mill.X + w * 0.5f, mill.Y + h), w * 0.6f, WoodColor);
        Ellipse(handle, new Vector2(mill.X, mill.Y + h * 0.2f), w * 1.15f, h * 0.2f, WoodColor);
        var cap = new Vector2(mill.X + MathF.Sin(_cap) * w * 0.5f, mill.Y - h - 6f * s);
        Ellipse(handle, cap, w * 1.05f, h * 0.2f, CapColor);
        Stroke(handle, cap + new Vector2(MathF.Cos(_cap) * w * 0.9f, -2f * s), cap - new Vector2(MathF.Cos(_cap) * w * 0.9f, 2f * s), 3f * s, WoodDark);
        Disc(handle, cap - new Vector2(0, h * 0.16f), w * 0.35f, CapColor);

        // Pepper falling while it turns.
        if (_fall > 0f)
        {
            for (var i = 0; i < 9; i++)
            {
                var life = (Clock * 2.2f + Scatter(i * 3)) % 1f;
                var x = mill.X + (Scatter(i * 3 + 1) * 2f - 1f) * w * 0.8f;
                var y = mill.Y + h + life * (plate.Y - side * 0.3f - mill.Y - h);
                handle.DrawRect(UIBox2.FromDimensions(new Vector2(x, y), new Vector2(2f * s)), PepperColor.WithAlpha(_fall));
            }
        }

        // Which way to twist now: an arrow beside the mill, filling as the twist is made.
        if (!Over)
        {
            var from = mill + new Vector2(_way * w * 2f, -h * 0.7f);
            var to = from + new Vector2(_way * size.X * Travel, 0);
            Stroke(handle, from, to, 6f * s, GoldColor.WithAlpha(0.3f));
            Stroke(handle, from, from + (to - from) * Math.Clamp(_twist / Travel, 0f, 1f), 6f * s, GoldColor);
            Triangle(handle, to + new Vector2(_way * 14f * s, 0), to + new Vector2(0, -11f * s), to + new Vector2(0, 11f * s), GoldColor.WithAlpha(0.6f + 0.3f * MathF.Sin(Clock * 7f)));
        }

        Pips(handle, new Vector2(16f * s, 16f * s), s, Twists, _scores);
    }
}
