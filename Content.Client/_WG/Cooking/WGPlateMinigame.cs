using System.Linq;
using System.Numerics;
using Robust.Client.Graphics;

namespace Content.Client._WG.Cooking;

/// <summary>
/// The plating minigame: the dish, then a garnish, then a drizzle of sauce each sway over the platter; let each go as
/// it passes over its mark.
/// </summary>
public sealed class WGPlateMinigame : WGMinigame
{
    private static readonly Color ClothColor = Color.FromHex("#5A2D33");
    private static readonly Color ClothLine = Color.FromHex("#6B3840");
    private static readonly Color PlatterColor = Color.FromHex("#C9925A");
    private static readonly Color PlatterRim = Color.FromHex("#9A6B3D");
    private static readonly Color PlatterLight = Color.FromHex("#DDAE7C");
    private static readonly Color LeafColor = Color.FromHex("#5FA052");
    private static readonly Color LeafDark = Color.FromHex("#3F7A3A");
    private static readonly Color SauceColor = Color.FromHex("#B03A2E");
    private static readonly Color FoodColor = Color.FromHex("#C9925A");

    /// <summary>Things laid on the platter in a round: the dish, a garnish, a sauce.</summary>
    private const int Pieces = 3;

    /// <summary>How far off its mark a piece may land and still count for something, as a share of the width.</summary>
    private const float Reach = 0.14f;

    /// <summary>Seconds a piece takes to fall once let go.</summary>
    private const float Drop = 0.35f;

    /// <summary>The dish's picture; a plain helping of food if there is none.</summary>
    public Texture? Dish;

    /// <summary>Where each piece belongs, across the width.</summary>
    private static readonly float[] Marks = { 0.5f, 0.33f, 0.66f };

    private readonly List<float> _scores = new();
    private readonly List<float> _landed = new();
    private float _sway;
    private float _falling = -1f;
    private float _from;

    protected override void Begin()
    {
        _scores.Clear();
        _landed.Clear();
        _sway = 0f;
        _falling = -1f;
        Note = Loc.GetString("wg-plate-game-start");
    }

    private int Piece => Math.Min(_landed.Count, Pieces - 1);

    /// <summary>Where the piece in hand hangs now, across the width; each sways a little faster than the last.</summary>
    private float Hang => 0.5f + 0.36f * MathF.Sin(_sway * (1.7f + 0.5f * Piece));

    protected override void Pressed(Vector2 at)
    {
        if (!Started)
        {
            Started = true;
            return;
        }

        Let();
    }

    private void Let()
    {
        if (_falling >= 0f || _landed.Count >= Pieces)
            return;
        _falling = 0f;
        _from = Hang;
    }

    protected override void Tick(float dt)
    {
        if (Demo)
        {
            Started = true;
            if (_falling < 0f && MathF.Abs(Hang - Marks[Piece]) < 0.02f && _sway > 0.5f)
                Let();
        }

        if (!Started)
            return;

        if (_falling < 0f)
        {
            _sway += dt;
            Note = Loc.GetString(Piece == 0 ? "wg-plate-game-dish" : Piece == 1 ? "wg-plate-game-garnish" : "wg-plate-game-sauce");
            return;
        }

        _falling += dt / Drop;
        if (_falling < 1f)
            return;

        // Down: scored by how near its mark it came to rest.
        var score = Math.Clamp(1f - MathF.Abs(_from - Marks[_landed.Count]) / Reach, 0f, 1f);
        _scores.Add(score);
        _landed.Add(_from);
        _falling = -1f;
        _sway = 0f;
        Note = Loc.GetString(score >= 0.75f ? "wg-plate-game-good" : score >= 0.4f ? "wg-plate-game-fair" : "wg-plate-game-poor");
        if (_landed.Count >= Pieces)
            End(_scores.Sum() / Pieces, "wg-plate-game-done");
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var s = UIScale;
        var size = PixelSize;

        // A tablecloth, and the platter on it.
        handle.DrawRect(new UIBox2(0, 0, size.X, size.Y), ClothColor);
        for (var x = 24f * s; x < size.X; x += 48f * s)
            handle.DrawRect(new UIBox2(x, 0, x + 2f * s, size.Y), ClothLine);
        for (var y = 24f * s; y < size.Y; y += 48f * s)
            handle.DrawRect(new UIBox2(0, y, size.X, y + 2f * s), ClothLine);

        var platter = new Vector2(size.X * 0.5f, size.Y * 0.72f);
        var rx = size.X * 0.4f;
        var ry = size.Y * 0.17f;
        Ellipse(handle, platter + new Vector2(0, 7f * s), rx * 1.02f, ry * 1.05f, Color.Black.WithAlpha(0.3f));
        Ellipse(handle, platter, rx, ry, PlatterRim);
        Ellipse(handle, platter - new Vector2(0, 2f * s), rx * 0.93f, ry * 0.86f, PlatterColor);
        Ellipse(handle, platter - new Vector2(rx * 0.3f, ry * 0.3f), rx * 0.3f, ry * 0.2f, PlatterLight.WithAlpha(0.5f));

        // The mark for the piece in hand.
        if (!Over)
        {
            var mark = new Vector2(size.X * Marks[Piece], platter.Y - ry * 0.1f);
            var pulse = 0.5f + 0.5f * MathF.Sin(Clock * 6f);
            Ellipse(handle, mark, (20f + 4f * pulse) * s, (8f + 2f * pulse) * s, GoldColor.WithAlpha(0.35f + 0.3f * pulse));
        }

        // What has been laid down already, where it landed.
        for (var i = 0; i < _landed.Count; i++)
            Piece_(handle, i, new Vector2(size.X * _landed[i], platter.Y - ry * 0.1f), size, s);

        // The piece in hand, swaying overhead or on its way down.
        if (_landed.Count < Pieces)
        {
            var high = size.Y * 0.2f;
            var low = platter.Y - ry * 0.1f;
            var x = size.X * (_falling >= 0f ? _from : Hang);
            var y = _falling >= 0f ? high + (low - high) * _falling * _falling : high;
            Stroke(handle, new Vector2(x, 0), new Vector2(x, y - 18f * s), 1.5f * s, Color.White.WithAlpha(0.25f));
            Piece_(handle, _landed.Count, new Vector2(x, y), size, s);
        }

        Pips(handle, new Vector2(16f * s, 16f * s), s, Pieces, _scores);
    }

    /// <summary>Draws one of the three pieces at a point: the dish, the garnish, or the sauce.</summary>
    private void Piece_(DrawingHandleScreen handle, int piece, Vector2 at, Vector2 size, float s)
    {
        switch (piece)
        {
            case 0:
                var side = Math.Min(size.X * 0.26f, size.Y * 0.36f);
                if (Dish != null)
                    handle.DrawTextureRect(Dish, new UIBox2(at.X - side / 2f, at.Y - side * 0.8f, at.X + side / 2f, at.Y + side * 0.2f));
                else
                    Ellipse(handle, at - new Vector2(0, side * 0.2f), side * 0.42f, side * 0.24f, FoodColor);
                break;
            case 1:
                Turned(handle, at + new Vector2(-6f * s, -4f * s), 12f * s, 5f * s, -0.6f, LeafColor);
                Turned(handle, at + new Vector2(6f * s, -4f * s), 12f * s, 5f * s, 0.6f, LeafDark);
                Turned(handle, at + new Vector2(0, -9f * s), 11f * s, 4.5f * s, MathF.PI / 2f, LeafColor);
                break;
            default:
                for (var i = 0; i < 7; i++)
                    Disc(handle, at + new Vector2((i - 3) * 9f * s, MathF.Sin(i * 1.4f) * 5f * s - 2f * s), (7f - MathF.Abs(i - 3) * 1.4f) * s, SauceColor);
                break;
        }
    }
}
