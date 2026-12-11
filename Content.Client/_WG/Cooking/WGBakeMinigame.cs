using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Input;
using Robust.Shared.Timing;

namespace Content.Client._WG.Cooking;

/// <summary>
/// The oven-tending minigame: feed the fire and ease it off to hold the heat in the gold band, while what is in the
/// oven colours on its rack.
/// </summary>
public sealed class WGBakeMinigame : WGMinigame
{
    private static readonly Color BrickColor = Color.FromHex("#6A4233");
    private static readonly Color BrickShade = Color.FromHex("#57352A");
    private static readonly Color MortarColor = Color.FromHex("#3B241C");
    private static readonly Color IronColor = Color.FromHex("#3A3A42");
    private static readonly Color IronEdge = Color.FromHex("#5C5C68");
    private static readonly Color MouthColor = Color.FromHex("#150D0A");
    private static readonly Color RackColor = Color.FromHex("#9A9AA4");
    private static readonly Color LogColor = Color.FromHex("#3A2418");
    private static readonly Color LogEnd = Color.FromHex("#6B4A32");
    private static readonly Color EmberColor = Color.FromHex("#8C1D0A");
    private static readonly Color FlameColor = Color.FromHex("#F97316");
    private static readonly Color FlameCoreColor = Color.FromHex("#FDE68A");
    private static readonly Color PaleTint = Color.FromHex("#B9AE9A");
    private static readonly Color ScorchTint = Color.FromHex("#4A3222");
    private static readonly Color DoughColor = Color.FromHex("#EAD7AE");
    private static readonly Color GoldenColor = Color.FromHex("#D9A441");
    private static readonly Color TubeColor = Color.FromHex("#0E0E12");
    private static readonly Color TickColor = Color.FromHex("#6E6E7A");
    private static readonly Color CoolColor = Color.FromHex("#5B8DEF");
    private static readonly Color HotColor = Color.FromHex("#EF4E3A");
    private static readonly Color BandColor = Color.FromHex("#E8B84A");
    private static readonly Color NeedleColor = Color.FromHex("#FFFFFF");
    private static readonly Color TimeColor = Color.FromHex("#8A8A96");

    /// <summary>Seconds a tending lasts once the fire is first fed.</summary>
    private const float Duration = 8f;

    /// <summary>Seconds the finished oven stays on show before the score is sent.</summary>
    private const float Linger = 0.9f;

    /// <summary>Half the gold band's height, as a share of the gauge.</summary>
    private const float Half = 0.13f;

    /// <summary>How hard feeding the fire pushes the heat up, how hard it falls when let go, and how fast either settles.</summary>
    private const float Push = 1.7f;
    private const float Fall = 1.15f;
    private const float Drag = 2.5f;

    /// <summary>The icons of what is baking, drawn on the rack; plain loaves if there are none.</summary>
    public readonly List<Texture> Dishes = new();

    private float _heat;
    private float _speed;
    private float _time;
    private float _good;
    private float _scorch;
    private float _clock;
    private float _blow;
    private float _after;
    private bool _held;
    private bool _started;
    private bool _done;

    public override bool Running => _started && !_done;

    /// <summary>The share of the tending done so far, 0 to 1.</summary>
    public float Progress => Math.Clamp(_time / Duration, 0f, 1f);

    public override void Start()
    {
        _heat = 0.3f;
        _speed = _time = _good = _scorch = _after = 0f;
        _held = _started = _done = false;
        Note = Loc.GetString("wg-oven-game-start");
    }

    /// <summary>Where the gold band's middle sits on the gauge now; it wanders as the fire settles.</summary>
    private float Band => 0.56f + 0.16f * MathF.Sin(_time * 1.1f) + 0.06f * MathF.Sin(_time * 2.7f + 1f);

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (_done || args.Function != EngineKeyFunctions.UIClick)
            return;
        _held = true;
        _started = true;
        args.Handle();
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);
        if (args.Function == EngineKeyFunctions.UIClick)
            _held = false;
    }

    public override bool Settle()
    {
        if (!_done || _after <= 0f)
            return false;

        _after = 0f;
        Finish(_good / Duration);
        return true;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        var dt = Math.Min(args.DeltaSeconds, 0.1f);
        _clock += dt;
        _blow += ((_held ? 1f : 0f) - _blow) * Math.Min(1f, dt * 8f);

        if (_done)
        {
            // The finished bake stays on show a moment, then the score goes in.
            if (_after <= 0f)
                return;
            _after -= dt;
            if (_after <= 0f)
                Finish(_good / Duration);
            return;
        }

        if (Demo)
        {
            _started = true;
            _held = _heat < Band - 0.03f;
        }

        if (!_started)
            return;

        _speed += (_held ? Push : -Fall) * dt;
        _speed -= _speed * Math.Min(1f, Drag * dt);
        _heat += _speed * dt;
        if (_heat <= 0f || _heat >= 1f)
        {
            _heat = Math.Clamp(_heat, 0f, 1f);
            _speed = 0f;
        }

        var off = _heat - Band;
        if (Math.Abs(off) <= Half)
            _good += dt;
        else if (off > 0f)
            _scorch += dt;

        Note = Loc.GetString(Math.Abs(off) <= Half ? "wg-oven-game-right" : off > 0f ? "wg-oven-game-hot" : "wg-oven-game-cool");
        _time += dt;
        if (_time < Duration)
            return;

        _done = true;
        _held = false;
        _after = Linger;
        var score = _good / Duration;
        Note = Loc.GetString(score >= 0.75f ? "wg-oven-game-done-good" : score >= 0.4f ? "wg-oven-game-done-fair" : "wg-oven-game-done-poor");
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var size = PixelSize;
        var s = UIScale;

        var gaugeWidth = 78f * s;
        var strip = 22f * s;
        var front = new UIBox2(0, 0, size.X - gaugeWidth - 8f * s, size.Y - strip - 6f * s);
        DrawWall(handle, front, s);
        DrawOven(handle, front, s);
        DrawGauge(handle, new UIBox2(size.X - gaugeWidth, 0, size.X, size.Y - strip - 6f * s), s);
        DrawProgress(handle, new UIBox2(0, size.Y - strip, size.X, size.Y), s);
    }

    private void DrawWall(DrawingHandleScreen handle, UIBox2 wall, float s)
    {
        handle.DrawRect(wall, MortarColor);
        var brickH = 16f * s;
        var brickW = 38f * s;
        var gap = 2f * s;
        var row = 0;
        for (var y = wall.Top; y < wall.Bottom; y += brickH, row++)
        {
            var offset = row % 2 == 0 ? 0f : -brickW / 2f;
            var col = 0;
            for (var x = wall.Left + offset; x < wall.Right; x += brickW, col++)
            {
                var box = new UIBox2(Math.Max(wall.Left, x + gap / 2f), y + gap / 2f,
                    Math.Min(wall.Right, x + brickW - gap / 2f), Math.Min(wall.Bottom, y + brickH - gap / 2f));
                if (box.Right <= box.Left || box.Bottom <= box.Top)
                    continue;
                handle.DrawRect(box, Mix(BrickColor, BrickShade, Scatter(row * 31 + col * 7)));
            }
        }
    }

    private void DrawOven(DrawingHandleScreen handle, UIBox2 front, float s)
    {
        // The mouth: an arch as wide as the wall allows, ringed in iron.
        var centre = (front.Left + front.Right) / 2f;
        var half = Math.Min(front.Width * 0.43f, front.Height * 0.72f);
        var floor = front.Bottom - 12f * s;
        var top = front.Top + 14f * s;
        var arch = Math.Min(half, (floor - top) * 0.55f);
        var shoulder = top + arch;

        var rim = 7f * s;
        Dome(handle, new Vector2(centre, shoulder), half + rim, arch + rim, IronEdge);
        handle.DrawRect(new UIBox2(centre - half - rim, shoulder, centre + half + rim, floor + rim), IronEdge);
        Dome(handle, new Vector2(centre, shoulder), half + rim - 2f * s, arch + rim - 2f * s, IronColor);
        handle.DrawRect(new UIBox2(centre - half - rim + 2f * s, shoulder, centre + half + rim - 2f * s, floor + rim - 2f * s), IronColor);
        Dome(handle, new Vector2(centre, shoulder), half, arch, MouthColor);
        handle.DrawRect(new UIBox2(centre - half, shoulder, centre + half, floor), MouthColor);

        var height = floor - top;
        var rack = top + height * 0.56f;

        // The fire's glow: banked up from the floor of the firebox, and a wash across the vault with the heat. Both
        // stay inside the mouth.
        var glow = Mix(EmberColor, FlameColor, _heat);
        const int bands = 9;
        for (var band = 0; band < bands; band++)
        {
            var bandTop = floor - (floor - shoulder) * (band + 1f) / bands;
            handle.DrawRect(new UIBox2(centre - half, bandTop, centre + half, floor), glow.WithAlpha(0.035f + 0.05f * _heat));
        }

        for (var ring = 0; ring < 3; ring++)
        {
            var spread = 1f - ring * 0.22f;
            Dome(handle, new Vector2(centre, shoulder), half * spread, arch * spread, glow.WithAlpha(0.03f + 0.07f * _heat));
        }

        // Logs on the floor of the firebox.
        var logHeight = height * 0.07f;
        for (var i = 0; i < 3; i++)
        {
            var lx = centre + (i - 1) * half * 0.5f;
            var box = new UIBox2(lx - half * 0.3f, floor - logHeight - i % 2 * logHeight * 0.5f, lx + half * 0.3f, floor - i % 2 * logHeight * 0.5f);
            Plate(handle, box, logHeight / 2f, LogColor);
            Disc(handle, new Vector2(box.Right - logHeight / 2f, (box.Top + box.Bottom) / 2f), logHeight * 0.36f, LogEnd);
        }

        // Embers, pulsing each to its own time.
        for (var i = 0; i < 16; i++)
        {
            var ex = centre + (Scatter(i * 3) * 2f - 1f) * half * 0.85f;
            var ey = floor - Scatter(i * 3 + 1) * logHeight * 1.4f;
            var pulse = 0.5f + 0.5f * MathF.Sin(_clock * (2f + Scatter(i * 3 + 2) * 3f) + i);
            Disc(handle, new Vector2(ex, ey), (1.5f + 1.5f * pulse) * s, Mix(EmberColor, FlameCoreColor, _heat * pulse).WithAlpha(0.5f + 0.5f * _heat));
        }

        // Flames: each tongue is three leaning tiers, taller with the heat and fuller while the fire is fed.
        const int tongues = 9;
        var step = half * 1.8f / tongues;
        for (var i = 0; i < tongues; i++)
        {
            var x = centre - half * 0.9f + step * (i + 0.5f);
            var sway = MathF.Sin(_clock * (5f + i * 0.7f) + i * 1.9f);
            var reach = height * (0.07f + 0.36f * _heat + 0.05f * _blow) * (0.75f + 0.25f * MathF.Sin(_clock * (7f + i) + i * 0.6f));
            Flame(handle, x, floor - logHeight * 0.4f, step * (0.52f + 0.1f * _blow), reach, sway * step * 0.35f,
                Mix(EmberColor, FlameColor, 0.35f + 0.65f * _heat).WithAlpha(0.9f));
            Flame(handle, x, floor - logHeight * 0.4f, step * 0.27f, reach * 0.58f, sway * step * 0.2f,
                Mix(FlameColor, FlameCoreColor, _heat));
        }

        // Sparks riding up on the draught.
        for (var i = 0; i < 12; i++)
        {
            var life = _clock * (0.35f + Scatter(i * 5) * 0.5f) + Scatter(i * 5 + 1);
            life -= MathF.Floor(life);
            var sx = centre + (Scatter(i * 5 + 2) * 2f - 1f) * half * 0.7f + MathF.Sin(life * 6f + i) * 4f * s;
            var sy = floor - life * height * (0.25f + 0.5f * _heat);
            if (sy < rack + 4f * s)
                continue;
            Disc(handle, new Vector2(sx, sy), 1.3f * s, FlameCoreColor.WithAlpha((1f - life) * (0.25f + 0.75f * _heat)));
        }

        // The rack, and what bakes on it.
        handle.DrawRect(new UIBox2(centre - half, rack, centre + half, rack + 2f * s), RackColor);
        handle.DrawRect(new UIBox2(centre - half, rack + 5f * s, centre + half, rack + 6f * s), RackColor.WithAlpha(0.55f));
        for (var i = 0; i < 7; i++)
        {
            var bx = centre - half + half * 2f * (i + 0.5f) / 7f;
            handle.DrawRect(new UIBox2(bx - 0.5f * s, rack, bx + 0.5f * s, rack + 6f * s), RackColor.WithAlpha(0.55f));
        }

        // Paler than life while raw, its own colours once the heat has been kept, darker for every moment too hot.
        var baked = Math.Clamp(_good / (Duration * 0.7f), 0f, 1f);
        var scorched = Math.Clamp(_scorch / (Duration * 0.45f), 0f, 1f);
        var count = Math.Clamp(Dishes.Count, 0, 4);
        var slots = count == 0 ? 3 : count;
        var room = Math.Min(half * 2f / slots, (rack - top) * 0.92f);
        var side = Math.Min(room * 0.92f, 96f * s);
        for (var i = 0; i < slots; i++)
        {
            var x = centre - half + half * 2f * (i + 0.5f) / slots;
            Ellipse(handle, new Vector2(x, rack), side * 0.36f, 3f * s, Color.Black.WithAlpha(0.45f));
            if (count > 0)
            {
                var tint = Mix(Mix(PaleTint, Color.White, baked), ScorchTint, scorched);
                handle.DrawTextureRect(Dishes[i], new UIBox2(x - side / 2f, rack - side * 0.9f, x + side / 2f, rack + side * 0.1f), tint);
                continue;
            }

            var crust = Mix(Mix(DoughColor, GoldenColor, baked), ScorchTint, scorched);
            Ellipse(handle, new Vector2(x, rack - side * 0.2f), side * 0.4f, side * 0.22f, crust);
            Ellipse(handle, new Vector2(x - side * 0.08f, rack - side * 0.26f), side * 0.2f, side * 0.08f, Mix(crust, Color.White, 0.18f));
        }
    }

    private void Flame(DrawingHandleScreen handle, float x, float floor, float halfWidth, float height, float lean, Color color)
    {
        // Three tiers, each narrower and leaning further, so the tongue curls.
        var a = new Vector2(x - halfWidth, floor);
        var b = new Vector2(x + halfWidth, floor);
        var c = new Vector2(x + halfWidth * 0.55f + lean * 0.4f, floor - height * 0.45f);
        var d = new Vector2(x - halfWidth * 0.55f + lean * 0.4f, floor - height * 0.45f);
        Quad(handle, a, b, c, d, color);
        var e = new Vector2(x + halfWidth * 0.2f + lean * 0.8f, floor - height * 0.78f);
        var f = new Vector2(x - halfWidth * 0.2f + lean * 0.8f, floor - height * 0.78f);
        Quad(handle, d, c, e, f, color);
        Triangle(handle, f, e, new Vector2(x + lean * 1.2f, floor - height), color);
    }

    private void DrawGauge(DrawingHandleScreen handle, UIBox2 panel, float s)
    {
        Plate(handle, panel, 8f * s, PanelColor);

        var tubeHalf = 10f * s;
        var x = (panel.Left + panel.Right) / 2f - 4f * s;
        var top = panel.Top + 20f * s;
        var bottom = panel.Bottom - 34f * s;
        var bulb = new Vector2(x, panel.Bottom - 20f * s);

        float Y(float heat) => bottom - (bottom - top) * Math.Clamp(heat, 0f, 1f);

        // Ticks up the side, longer at the quarters.
        for (var i = 0; i <= 10; i++)
        {
            var ty = Y(i / 10f);
            var length = i % 5 == 0 ? 9f * s : 5f * s;
            handle.DrawRect(new UIBox2(x - tubeHalf - 4f * s - length, ty - 0.5f * s, x - tubeHalf - 4f * s, ty + 0.5f * s), TickColor);
        }

        // The band to hold the heat in, brighter while it is held there.
        var band = Band;
        var inside = Math.Abs(_heat - band) <= Half;
        var pulse = 0.5f + 0.5f * MathF.Sin(_clock * 9f);
        var bandBox = new UIBox2(panel.Left + 6f * s, Y(band + Half), panel.Right - 6f * s, Y(band - Half));
        Plate(handle, bandBox, 5f * s, BandColor.WithAlpha(inside ? 0.5f + 0.25f * pulse : 0.28f));

        // The tube and its column, blue when cool and red when hot.
        Plate(handle, new UIBox2(x - tubeHalf, top - tubeHalf, x + tubeHalf, bottom + tubeHalf), tubeHalf, TubeColor);
        Disc(handle, bulb, 13f * s, TubeColor);
        var column = _heat < 0.5f ? Mix(CoolColor, BandColor, _heat * 2f) : Mix(BandColor, HotColor, (_heat - 0.5f) * 2f);
        Disc(handle, bulb, 10f * s, column);
        handle.DrawRect(new UIBox2(x - tubeHalf * 0.55f, Y(_heat), x + tubeHalf * 0.55f, bulb.Y), column);
        Disc(handle, new Vector2(x, Y(_heat)), tubeHalf * 0.55f, column);

        // The needle beside it.
        var needle = Y(_heat);
        var tip = x + tubeHalf + 4f * s;
        Triangle(handle, new Vector2(tip, needle), new Vector2(tip + 11f * s, needle - 7f * s), new Vector2(tip + 11f * s, needle + 7f * s),
            inside ? BandColor : NeedleColor);

        // A flame at the hot end and a cool dot at the other, so the gauge reads without words.
        Triangle(handle, new Vector2(x - 6f * s, top - tubeHalf - 2f * s), new Vector2(x + 6f * s, top - tubeHalf - 2f * s),
            new Vector2(x, top - tubeHalf - 13f * s), HotColor);
    }

    private void DrawProgress(DrawingHandleScreen handle, UIBox2 strip, float s)
    {
        // How evenly it has baked so far, over the time still to go.
        var even = new UIBox2(strip.Left, strip.Top, strip.Right, strip.Top + strip.Height * 0.6f);
        Plate(handle, even, 4f * s, PanelColor);
        var kept = Math.Clamp(_good / Duration, 0f, 1f);
        if (kept > 0.01f)
            Plate(handle, new UIBox2(even.Left, even.Top, even.Left + even.Width * kept, even.Bottom), 4f * s, BandColor);

        // The mark a well-kept oven has to pass.
        var mark = even.Left + even.Width * 0.75f;
        handle.DrawRect(new UIBox2(mark - 1f * s, even.Top, mark + 1f * s, even.Bottom), NeedleColor.WithAlpha(0.8f));

        var time = new UIBox2(strip.Left, strip.Bottom - strip.Height * 0.22f, strip.Right, strip.Bottom);
        handle.DrawRect(time, PanelColor);
        handle.DrawRect(new UIBox2(time.Left, time.Top, time.Left + time.Width * Progress, time.Bottom), TimeColor);
    }
}
