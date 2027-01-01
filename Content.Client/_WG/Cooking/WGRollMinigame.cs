using System.Linq;
using System.Numerics;
using Robust.Client.Graphics;

namespace Content.Client._WG.Cooking;

/// <summary>
/// The rolling minigame: roll the pin up and down over the dough until it is the same thickness from end to end,
/// neither lumpy nor rolled through.
/// </summary>
public sealed class WGRollMinigame : WGMinigame
{
    private static readonly Color DoughThick = Color.FromHex("#F3E6C4");
    private static readonly Color DoughThin = Color.FromHex("#D9C392");
    private static readonly Color DoughTorn = Color.FromHex("#B5533C");
    private static readonly Color PinColor = Color.FromHex("#A9754A");
    private static readonly Color PinEdge = Color.FromHex("#7B5231");
    private static readonly Color BarColor = Color.FromHex("#C9C9D4");

    /// <summary>Strips the dough is rolled in, side by side.</summary>
    private const int Strips = 10;

    /// <summary>Seconds a round lasts once the pin first rolls.</summary>
    private const float Duration = 10f;

    /// <summary>How thick a strip should end up, of 1 for a fresh lump; below <see cref="Torn"/> it is rolled through.</summary>
    private const float ThinFrom = 0.3f;
    private const float ThinTo = 0.5f;
    private const float Torn = 0.18f;

    /// <summary>
    /// How many strips the pin reaches to either side of its middle, pressing hardest in the middle and less toward
    /// its ends, and how much one pass the length of the board takes off under its middle.
    /// </summary>
    private const float Cover = 3.2f;
    private const float Bite = 0.2f;

    private readonly float[] _thick = new float[Strips];
    private float _time;
    private float _pinX = 0.5f;
    private float _pinY = 0.5f;
    private float _spin;
    private int _seed;

    protected override void Begin()
    {
        _seed++;
        for (var i = 0; i < Strips; i++)
            _thick[i] = 0.72f + 0.28f * Scatter(_seed * 31 + i);
        _time = 0f;
        Note = Loc.GetString("wg-roll-game-start");
    }

    /// <summary>How right a strip is: 1 inside the band, less the further off, nothing if rolled through.</summary>
    private static float Right(float thick)
    {
        if (thick < Torn)
            return 0f;
        if (thick < ThinFrom)
            return (thick - Torn) / (ThinFrom - Torn);
        return thick <= ThinTo ? 1f : Math.Max(0f, 1f - (thick - ThinTo) / 0.3f);
    }

    private float Score => _thick.Sum(Right) / Strips;

    protected override void Pressed(Vector2 at)
    {
        Started = true;
    }

    protected override void Moved(Vector2 at, Vector2 by)
    {
        if (Size.X <= 0f || Size.Y <= 0f || Demo)
            return;
        _pinX = Math.Clamp(at.X / Size.X, 0.06f, 0.94f);
        _pinY = Math.Clamp(at.Y / Size.Y, 0.12f, 0.72f);
        if (Held)
            Roll(Math.Abs(by.Y) / Size.Y);
    }

    /// <summary>Rolls the pin a way along the board, as a share of its length, over the strips under it.</summary>
    private void Roll(float distance)
    {
        _spin += distance * 14f;
        for (var i = 0; i < Strips; i++)
        {
            var press = Press(i);
            if (press > 0f)
                _thick[i] = Math.Max(0.08f, _thick[i] - Bite * distance * 2f * press);
        }
    }

    /// <summary>How hard the pin presses on a strip where it is now: 1 under its middle, falling away to nothing at its ends.</summary>
    private float Press(int strip)
    {
        var away = Math.Abs((strip + 0.5f) / Strips - _pinX) * Strips;
        return Math.Max(0f, 1f - away / (Cover / 2f));
    }

    protected override void Tick(float dt)
    {
        if (Demo)
        {
            // The preview works along the dough, a few passes on whichever strip is thickest, and lifts the pin off
            // anything already thin enough.
            Started = true;
            var thickest = 0;
            for (var i = 1; i < Strips; i++)
            {
                if (_thick[i] > _thick[thickest])
                    thickest = i;
            }

            _pinX += ((thickest + 0.5f) / Strips - _pinX) * Math.Min(1f, dt * 6f);
            _pinY = 0.42f + 0.25f * MathF.Sin(Clock * 6f);
            var safe = true;
            for (var i = 0; i < Strips; i++)
                safe &= Press(i) < 0.3f || _thick[i] > ThinFrom + 0.06f;
            if (safe && _thick[thickest] > ThinTo - 0.04f)
                Roll(dt * 0.9f);
        }

        if (!Started)
            return;

        _time += dt;
        Note = Loc.GetString(_thick.Any(t => t < Torn) ? "wg-roll-game-torn" : _thick.Any(t => t > ThinTo) ? "wg-roll-game-lumpy" : "wg-roll-game-even");
        // Done when the time is up, or as soon as it is even all the way along.
        if (_time >= Duration || _thick.All(t => t >= ThinFrom && t <= ThinTo))
            End(Score, "wg-roll-game-done");
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var s = UIScale;
        var size = PixelSize;
        var gauge = 54f * s;
        var board = new UIBox2(0, 0, size.X, size.Y - gauge - 6f * s);
        Board(handle, board, s, true);

        // The dough from above, one sheet: it spreads wider wherever it is rolled thinner, and tears where it is
        // rolled through.
        var left = board.Left + board.Width * 0.08f;
        var width = board.Width * 0.84f / Strips;
        var middle = board.Top + board.Height * 0.52f;
        float Half(int strip) => board.Height * (0.15f + 0.26f * (1f - _thick[strip]));
        float X(int strip) => left + width * (strip + 0.5f);
        for (var pass = 0; pass < 2; pass++)
        {
            // The shadow first, then the dough over it.
            var drop = pass == 0 ? 4f * s : 0f;
            var grow = pass == 0 ? 3f * s : 0f;
            Ellipse(handle, new Vector2(X(0), middle + drop), width * 0.7f, Half(0) + grow,
                pass == 0 ? Color.Black.WithAlpha(0.2f) : Mix(DoughThin, DoughThick, _thick[0]));
            Ellipse(handle, new Vector2(X(Strips - 1), middle + drop), width * 0.7f, Half(Strips - 1) + grow,
                pass == 0 ? Color.Black.WithAlpha(0.2f) : Mix(DoughThin, DoughThick, _thick[Strips - 1]));
            for (var i = 0; i < Strips - 1; i++)
            {
                var a = Half(i) + grow;
                var b = Half(i + 1) + grow;
                var color = pass == 0 ? Color.Black.WithAlpha(0.2f) : Mix(DoughThin, DoughThick, (_thick[i] + _thick[i + 1]) / 2f);
                Quad(handle, new Vector2(X(i), middle - a + drop), new Vector2(X(i + 1), middle - b + drop),
                    new Vector2(X(i + 1), middle + b + drop), new Vector2(X(i), middle + a + drop), color);
            }
        }

        for (var i = 0; i < Strips; i++)
        {
            if (_thick[i] >= Torn)
                continue;
            // A tear: the board showing through, ragged at the edge.
            Ellipse(handle, new Vector2(X(i), middle), width * 0.34f, Half(i) * 0.5f, DoughTorn.WithAlpha(0.55f));
            Ellipse(handle, new Vector2(X(i), middle), width * 0.26f, Half(i) * 0.4f, BoardColor);
        }

        // The pin, its grain turning as it rolls.
        var pin = new Vector2(board.Left + board.Width * _pinX, board.Top + board.Height * _pinY);
        var reach = width * Cover / 2f * 0.8f;
        var body = new UIBox2(pin.X - reach, pin.Y - 11f * s, pin.X + reach, pin.Y + 11f * s);
        Plate(handle, new UIBox2(body.Left - 26f * s, pin.Y - 4f * s, body.Right + 26f * s, pin.Y + 4f * s), 4f * s, PinEdge);
        Plate(handle, new UIBox2(body.Left, body.Top + 3f * s, body.Right, body.Bottom + 3f * s), 9f * s, Color.Black.WithAlpha(0.25f));
        Plate(handle, body, 9f * s, PinColor);
        for (var i = 0; i < 3; i++)
        {
            var line = body.Top + body.Height * (((_spin + i / 3f) % 1f + 1f) % 1f);
            handle.DrawRect(new UIBox2(body.Left + 8f * s, line, body.Right - 8f * s, line + 1.5f * s), PinEdge.WithAlpha(0.7f));
        }

        // The dough's thickness from the side, strip by strip, against the band to roll it into.
        var panel = new UIBox2(0, size.Y - gauge, size.X, size.Y);
        Plate(handle, panel, 6f * s, PanelColor);
        var floor = panel.Bottom - 6f * s;
        var tall = panel.Height - 12f * s;
        float Y(float thick) => floor - tall * Math.Clamp(thick, 0f, 1f);
        handle.DrawRect(new UIBox2(panel.Left + 6f * s, Y(ThinTo), panel.Right - 6f * s, Y(ThinFrom)), GoldColor.WithAlpha(0.35f));
        for (var i = 0; i < Strips; i++)
        {
            var x = left + width * i;
            var thick = _thick[i];
            var color = thick < Torn ? DoughTorn : thick >= ThinFrom && thick <= ThinTo ? GoldColor : BarColor;
            handle.DrawRect(new UIBox2(x + 2f * s, Y(thick), x + width - 2f * s, floor), color);
        }

        // The time left, along the top of the panel.
        handle.DrawRect(new UIBox2(panel.Left + 6f * s, panel.Top + 2f * s, panel.Left + 6f * s + (panel.Width - 12f * s) * Math.Clamp(1f - _time / Duration, 0f, 1f),
            panel.Top + 4f * s), Color.White.WithAlpha(0.6f));
    }
}
