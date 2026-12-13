using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Input;
using Robust.Shared.Timing;

namespace Content.Client._WG.Cooking;

/// <summary>
/// The pan-flipping minigame: wait for the underside to turn golden, toss the food, and slide the pan under it to
/// catch it, a few times over.
/// </summary>
public sealed class WGFlipMinigame : WGMinigame
{
    private static readonly Color WallColor = Color.FromHex("#434956");
    private static readonly Color WallLine = Color.FromHex("#393E4A");
    private static readonly Color HoodColor = Color.FromHex("#2B2E36");
    private static readonly Color HoodEdge = Color.FromHex("#565B68");
    private static readonly Color RailColor = Color.FromHex("#7A7F8C");
    private static readonly Color UtensilColor = Color.FromHex("#23262D");
    private static readonly Color StoveColor = Color.FromHex("#1E1E23");
    private static readonly Color StoveEdge = Color.FromHex("#34343C");
    private static readonly Color BurnerColor = Color.FromHex("#101014");
    private static readonly Color GasColor = Color.FromHex("#4F8DF7");
    private static readonly Color GasTip = Color.FromHex("#F9A03F");
    private static readonly Color PanRim = Color.FromHex("#6C6C78");
    private static readonly Color PanBody = Color.FromHex("#2A2A31");
    private static readonly Color PanSheen = Color.FromHex("#8E8E9C");
    private static readonly Color HandleColor = Color.FromHex("#3B2A1E");
    private static readonly Color RawTint = Color.FromHex("#BDB4A4");
    private static readonly Color BurnTint = Color.FromHex("#3A2A1F");
    private static readonly Color PattyRaw = Color.FromHex("#E9D9B0");
    private static readonly Color PattyGold = Color.FromHex("#D29A3A");
    private static readonly Color TrackColor = Color.FromHex("#15151A");
    private static readonly Color BurnColor = Color.FromHex("#D9483A");
    private static readonly Color GoodPip = Color.FromHex("#E8B84A");
    private static readonly Color FairPip = Color.FromHex("#A8A8B4");
    private static readonly Color PoorPip = Color.FromHex("#D9483A");

    /// <summary>Tosses in a round.</summary>
    private const int Flips = 4;

    /// <summary>Seconds on the heat for the underside to reach the middle of the gold.</summary>
    private const float SearTime = 2.3f;

    /// <summary>The underside is golden between these, and scorched past <see cref="Scorched"/>.</summary>
    private const float GoldFrom = 0.8f;
    private const float GoldTo = 1.15f;
    private const float Scorched = 1.55f;

    /// <summary>Seconds a toss stays in the air.</summary>
    private const float Flight = 0.95f;

    /// <summary>How far to either side of the pan's middle a falling piece is still caught, as a share of the width.</summary>
    private const float Reach = 0.12f;

    /// <summary>What a fumbled catch keeps of its toss's score.</summary>
    private const float Fumble = 0.35f;

    private const float Linger = 0.9f;

    /// <summary>The icon of what is frying; a plain patty if there is none.</summary>
    public Texture? Dish;

    private readonly List<float> _scores = new();
    private readonly float[] _tone = new float[2];
    private float _pan = 0.5f;
    private float _mouse = 0.5f;
    private float _sear;
    private float _air = -1f;
    private float _from;
    private float _to;
    private float _timing;
    private float _clock;
    private float _flash;
    private float _after;
    private int _down;
    private bool _started;
    private bool _done;
    private int _seed;

    public override bool Running => _started && !_done;

    public override void Start()
    {
        _scores.Clear();
        _tone[0] = _tone[1] = 0f;
        _pan = _mouse = 0.5f;
        _sear = _flash = _after = 0f;
        _air = -1f;
        _down = 0;
        _started = _done = false;
        Note = Loc.GetString("wg-flip-game-start");
    }

    /// <summary>How well a toss is timed for how golden the underside is: 1 in the gold, less the further outside it.</summary>
    private static float Timing(float sear)
    {
        if (sear < GoldFrom)
            return Math.Max(0f, 1f - (GoldFrom - sear) / 0.5f);
        return sear <= GoldTo ? 1f : Math.Max(0f, 1f - (sear - GoldTo) / (Scorched - GoldTo));
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        if (Size.X > 0f)
            _mouse = Math.Clamp(args.RelativePosition.X / Size.X, 0.12f, 0.88f);
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (_done || args.Function != EngineKeyFunctions.UIClick)
            return;
        args.Handle();
        Toss();
    }

    private void Toss()
    {
        if (_done || _air >= 0f)
            return;

        // The first click only wakes the pan: the food has had no time on the heat yet.
        if (!_started)
        {
            _started = true;
            Note = Loc.GetString("wg-flip-game-wait");
            return;
        }

        _timing = Timing(_sear);
        _tone[_down] = Math.Min(1.6f, _tone[_down] + _sear * 0.55f);
        _air = 0f;
        _from = _pan;
        // It never comes straight back down: the pan has to go and meet it.
        _seed++;
        var drift = (0.12f + 0.16f * Scatter(_seed * 7 + 3)) * (Scatter(_seed * 13 + 1) < 0.5f ? -1f : 1f);
        _to = Math.Clamp(_pan + drift, 0.16f, 0.84f);
        if (Math.Abs(_to - _pan) < 0.1f)
            _to = Math.Clamp(_pan - drift, 0.16f, 0.84f);
        Note = Loc.GetString(_sear < GoldFrom ? "wg-flip-game-early" : _sear > GoldTo ? "wg-flip-game-late" : "wg-flip-game-catch");
    }

    private void Land()
    {
        var caught = Math.Abs(_pan - _to) <= Reach;
        _scores.Add(_timing * (caught ? 1f : Fumble));
        _air = -1f;
        _sear = 0f;
        _down = 1 - _down;
        _flash = 0.45f;
        Note = Loc.GetString(caught ? "wg-flip-game-caught" : "wg-flip-game-fumbled");
        if (_scores.Count < Flips)
            return;

        _done = true;
        _after = Linger;
        var score = Score;
        Note = Loc.GetString(score >= 0.75f ? "wg-flip-game-done-good" : score >= 0.4f ? "wg-flip-game-done-fair" : "wg-flip-game-done-poor");
    }

    private float Score
    {
        get
        {
            var total = 0f;
            foreach (var score in _scores)
                total += score;
            return _scores.Count == 0 ? 0f : total / Flips;
        }
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        var dt = Math.Min(args.DeltaSeconds, 0.1f);
        _clock += dt;
        _flash = Math.Max(0f, _flash - dt);

        if (_done)
        {
            if (_after <= 0f)
                return;
            _after -= dt;
            if (_after <= 0f)
                Finish(Score);
            return;
        }

        if (Demo)
        {
            _started = true;
            _mouse = _air >= 0f ? _to : 0.5f;
            if (_air < 0f && _sear >= 0.95f)
                Toss();
        }

        // The pan follows the hand, quickly but not at once.
        _pan += (_mouse - _pan) * Math.Min(1f, dt * 14f);
        if (!_started)
            return;

        if (_air >= 0f)
        {
            _air += dt / Flight;
            if (_air >= 1f)
                Land();
            return;
        }

        _sear += dt / SearTime;
        if (_sear >= GoldFrom && _sear <= GoldTo && _flash <= 0f)
            Note = Loc.GetString("wg-flip-game-now");
        else if (_sear > GoldTo)
            Note = Loc.GetString("wg-flip-game-burning");

        // Left to scorch, it sticks and has to be scraped over: a toss that scores nothing.
        if (_sear < Scorched)
            return;
        _timing = 0f;
        _tone[_down] = 1.6f;
        _to = _pan;
        Land();
        Note = Loc.GetString("wg-flip-game-scorched");
    }

    /// <summary>The colour a face of the food shows for how long it has spent on the heat.</summary>
    private static Color Tone(float tone, Color raw, Color done, Color burned)
    {
        return tone <= 1f ? Mix(raw, done, tone) : Mix(done, burned, (tone - 1f) / 0.6f);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var size = PixelSize;
        var s = UIScale;
        var gauge = 26f * s;
        var play = new UIBox2(0, 0, size.X, size.Y - gauge - 6f * s);

        // Tiled wall behind, the stove's top across the bottom.
        handle.DrawRect(play, WallColor);
        var tile = 34f * s;
        for (var x = play.Left + tile; x < play.Right; x += tile)
            handle.DrawRect(new UIBox2(x, play.Top, x + 1f * s, play.Bottom), WallLine);
        for (var y = play.Top + tile; y < play.Bottom; y += tile)
            handle.DrawRect(new UIBox2(play.Left, y, play.Right, y + 1f * s), WallLine);

        // An extractor hood overhead, and a rail of utensils along the wall.
        var middle = play.Left + play.Width / 2f;
        Quad(handle, new Vector2(middle - play.Width * 0.2f, play.Top), new Vector2(middle + play.Width * 0.2f, play.Top),
            new Vector2(middle + play.Width * 0.3f, play.Top + 26f * s), new Vector2(middle - play.Width * 0.3f, play.Top + 26f * s), HoodColor);
        handle.DrawRect(new UIBox2(middle - play.Width * 0.3f, play.Top + 26f * s, middle + play.Width * 0.3f, play.Top + 31f * s), HoodEdge);
        var rail = play.Top + play.Height * 0.3f;
        foreach (var side in new[] { -1f, 1f })
        {
            var from = middle + side * play.Width * 0.34f;
            var to = middle + side * play.Width * 0.48f;
            handle.DrawRect(new UIBox2(Math.Min(from, to), rail, Math.Max(from, to), rail + 2f * s), RailColor);
            for (var i = 0; i < 2; i++)
            {
                // A ladle and a spatula, hanging by their handles.
                var x = from + (to - from) * (0.3f + 0.4f * i);
                handle.DrawRect(new UIBox2(x - 1.5f * s, rail + 2f * s, x + 1.5f * s, rail + 30f * s), UtensilColor);
                if ((i == 0) == (side < 0f))
                    Disc(handle, new Vector2(x, rail + 34f * s), 7f * s, UtensilColor);
                else
                    handle.DrawRect(new UIBox2(x - 6f * s, rail + 28f * s, x + 6f * s, rail + 44f * s), UtensilColor);
            }
        }

        var stoveTop = play.Top + play.Height * 0.74f;
        handle.DrawRect(new UIBox2(play.Left, stoveTop, play.Right, play.Bottom), StoveColor);
        handle.DrawRect(new UIBox2(play.Left, stoveTop, play.Right, stoveTop + 3f * s), StoveEdge);

        var rx = play.Width * 0.17f;
        var ry = rx * 0.34f;
        var panY = stoveTop - ry * 0.55f;
        var burner = new Vector2(play.Left + play.Width / 2f, stoveTop + (play.Bottom - stoveTop) * 0.42f);

        // The burner: a ring of gas flames with a glow over it.
        Ellipse(handle, burner, rx * 1.15f, ry * 1.05f, BurnerColor);
        Ellipse(handle, burner, rx * 0.95f, ry * 0.8f, GasColor.WithAlpha(0.12f + 0.04f * MathF.Sin(_clock * 9f)));
        for (var i = 0; i < 18; i++)
        {
            var a = i * MathF.Tau / 18f;
            var foot = burner + new Vector2(MathF.Cos(a) * rx * 0.85f, MathF.Sin(a) * ry * 0.62f);
            var height = (15f + 6f * MathF.Sin(_clock * 11f + i * 1.7f)) * s;
            Triangle(handle, foot + new Vector2(-5f * s, 0), foot + new Vector2(5f * s, 0), foot + new Vector2(0, -height), GasColor.WithAlpha(0.9f));
            Triangle(handle, foot + new Vector2(-2.5f * s, 0), foot + new Vector2(2.5f * s, 0), foot + new Vector2(0, -height * 0.6f), GasTip);
        }

        var panX = play.Left + play.Width * _pan;
        var pan = new Vector2(panX, panY);
        var flying = _air >= 0f;
        var lift = flying ? MathF.Sin(_air * MathF.PI) : 0f;
        var foodX = flying ? play.Left + play.Width * (_from + (_to - _from) * _air) : panX;

        // Where it will come down, while it is up.
        if (flying)
        {
            var mark = play.Left + play.Width * _to;
            Ellipse(handle, new Vector2(mark, stoveTop + 2f * s), rx * (0.75f - 0.3f * lift), ry * 0.5f * (0.75f - 0.3f * lift), Color.Black.WithAlpha(0.35f));
            Triangle(handle, new Vector2(mark - 7f * s, play.Top + 10f * s), new Vector2(mark + 7f * s, play.Top + 10f * s),
                new Vector2(mark, play.Top + 20f * s), GoldColor.WithAlpha(0.5f + 0.5f * MathF.Sin(_clock * 12f)));
        }

        // The pan: a handle off to the right, its wall below the rim, the rim, and the dark of the pan inside it.
        Stroke(handle, pan + new Vector2(rx * 0.9f, 0), pan + new Vector2(rx * 1.95f, -ry * 0.55f), 10f * s, HandleColor);
        Ellipse(handle, pan + new Vector2(0, ry * 0.45f), rx * 0.9f, ry * 0.85f, PanBody);
        Ellipse(handle, pan, rx, ry, PanRim);
        Ellipse(handle, pan + new Vector2(0, 2f * s), rx * 0.92f, ry * 0.84f, PanBody);
        Stroke(handle, pan + new Vector2(-rx * 0.86f, -ry * 0.18f), pan + new Vector2(-rx * 0.55f, -ry * 0.62f), 2f * s, PanSheen.WithAlpha(0.7f));
        if (_flash > 0f)
            Ellipse(handle, pan, rx * (1f + 0.25f * (0.45f - _flash)), ry * (1f + 0.25f * (0.45f - _flash)), GoldColor.WithAlpha(_flash));

        // Steam off the pan while it sears: white wisps in the gold, dark smoke past it.
        if (!flying && _started && !_done)
        {
            var smoke = _sear > GoldTo ? Color.FromHex("#3A3A3A") : Color.White;
            var strength = _sear < GoldFrom ? 0.15f + 0.25f * (_sear / GoldFrom) : 0.75f;
            for (var i = 0; i < 6; i++)
            {
                var life = _clock * (0.6f + Scatter(i * 9) * 0.5f) + Scatter(i * 9 + 1);
                life -= MathF.Floor(life);
                var wx = panX + (Scatter(i * 9 + 2) * 2f - 1f) * rx * 0.5f + MathF.Sin(life * 5f + i) * 5f * s;
                Disc(handle, new Vector2(wx, panY - ry * 0.6f - life * 46f * s), (2f + 4f * life) * s, smoke.WithAlpha((1f - life) * 0.35f * strength));
            }
        }

        // The food: lying in the pan, or turning over in the air. The face that shows carries what it has had of the heat.
        var turn = flying ? MathF.Cos(_air * MathF.PI) : 1f;
        var showing = turn >= 0f ? 1 - _down : _down;
        var width = rx * 1.35f;
        var thickness = Math.Max(0.08f, MathF.Abs(turn)) * width * 0.42f;
        var centre = new Vector2(foodX, panY - 4f * s - lift * play.Height * 0.5f);
        var box = new UIBox2(centre.X - width / 2f, centre.Y - thickness, centre.X + width / 2f, centre.Y + thickness);
        if (!flying)
            Ellipse(handle, pan + new Vector2(0, 3f * s), width * 0.46f, thickness * 0.75f, Color.Black.WithAlpha(0.35f));
        if (Dish != null)
        {
            handle.DrawTextureRect(Dish, box, Tone(_tone[showing], RawTint, Color.White, BurnTint));
        }
        else
        {
            Ellipse(handle, centre, width / 2f, thickness, Tone(_tone[showing], PattyRaw, PattyGold, BurnTint));
            Ellipse(handle, centre + new Vector2(-width * 0.1f, -thickness * 0.3f), width * 0.22f, thickness * 0.3f, Color.White.WithAlpha(0.12f));
        }

        // A pip for each toss, coloured for how it went.
        for (var i = 0; i < Flips; i++)
        {
            var at = new Vector2(play.Left + (16f + i * 20f) * s, play.Top + 16f * s);
            Disc(handle, at, 7f * s, TrackColor);
            if (i < _scores.Count)
                Disc(handle, at, 5f * s, _scores[i] >= 0.75f ? GoodPip : _scores[i] >= 0.4f ? FairPip : PoorPip);
        }

        DrawSear(handle, new UIBox2(0, size.Y - gauge, size.X, size.Y), s);
    }

    /// <summary>The underside's colour along a bar: pale, then the gold to toss in, then scorched.</summary>
    private void DrawSear(DrawingHandleScreen handle, UIBox2 bar, float s)
    {
        Plate(handle, bar, 5f * s, TrackColor);
        float X(float sear) => bar.Left + bar.Width * Math.Clamp(sear / Scorched, 0f, 1f);

        var inner = new UIBox2(bar.Left + 3f * s, bar.Top + 4f * s, bar.Right - 3f * s, bar.Bottom - 4f * s);
        handle.DrawRect(new UIBox2(inner.Left, inner.Top, X(GoldFrom), inner.Bottom), PattyRaw.WithAlpha(0.25f));
        var hot = _air < 0f && _sear >= GoldFrom && _sear <= GoldTo;
        handle.DrawRect(new UIBox2(X(GoldFrom), inner.Top, X(GoldTo), inner.Bottom),
            GoldColor.WithAlpha(hot ? 0.75f + 0.25f * MathF.Sin(_clock * 12f) : 0.6f));
        handle.DrawRect(new UIBox2(X(GoldTo), inner.Top, inner.Right, inner.Bottom), BurnColor.WithAlpha(0.45f));

        var at = Math.Clamp(X(_sear), inner.Left, inner.Right);
        handle.DrawRect(new UIBox2(at - 2f * s, bar.Top, at + 2f * s, bar.Bottom), Color.White);
    }
}
