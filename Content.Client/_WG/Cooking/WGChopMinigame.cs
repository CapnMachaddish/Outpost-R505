using System.Linq;
using System.Numerics;
using Robust.Client.Graphics;

namespace Content.Client._WG.Cooking;

/// <summary>
/// The chopping minigame, after Casualties Unknown: draw the knife down each dashed line across the ingredient, and
/// the pieces slide apart as they are cut.
/// </summary>
public sealed class WGChopMinigame : WGMinigame
{
    private static readonly Color GuideColor = Color.FromHex("#FFFFFFB0");
    private static readonly Color CutColor = Color.FromHex("#6FCF6F");
    private static readonly Color MissColor = Color.FromHex("#E05A4F");
    private static readonly Color StrokeColor = Color.FromHex("#F0E0B0");
    private static readonly Color PlainColor = Color.FromHex("#C9925A");

    /// <summary>How far off a line a cut may stray and still count, as a share of the ingredient's width.</summary>
    private const float Tolerance = 0.12f;

    /// <summary>How much of the ingredient's height a stroke must run to be a cut.</summary>
    private const float Reach = 0.7f;

    /// <summary>How long a cut takes to slide its pieces apart, and how far, in UI units.</summary>
    private const float SlideTime = 0.25f;
    private const float SlideGap = 10f;
    private const float FlashTime = 0.35f;

    private Texture? _texture;

    /// <summary>The ingredient's visible pixels in its texture, as fractions (left, top, right, bottom).</summary>
    private UIBox2 _bounds = new(0.2f, 0.2f, 0.8f, 0.8f);

    private readonly List<float> _guides = new();
    private readonly List<float> _scores = new();
    private readonly List<float> _pips = new();
    private readonly Dictionary<int, float> _cutAt = new();
    private readonly List<(Vector2 A, Vector2 B)> _misses = new();
    private readonly List<Vector2> _stroke = new();
    private int _cuts = 2;
    private int _strokesLeft;
    private float _demo;
    private bool _drawFailed;

    /// <summary>
    /// Sets what is chopped: its picture, the part of the picture it fills, and how many cuts it takes. Call before
    /// <see cref="WGMinigame.Start"/>.
    /// </summary>
    public void Setup(Texture? texture, UIBox2? bounds, int cuts)
    {
        _texture = texture;
        _bounds = bounds ?? new UIBox2(0.2f, 0.2f, 0.8f, 0.8f);
        _cuts = Math.Clamp(cuts, 1, 4);
    }

    protected override void Begin()
    {
        _guides.Clear();
        _scores.Clear();
        _pips.Clear();
        _cutAt.Clear();
        _misses.Clear();
        _stroke.Clear();
        _demo = 0f;
        for (var i = 1; i <= _cuts; i++)
            _guides.Add(i / (_cuts + 1f));
        // Two strokes to spare over the cuts there are to make.
        _strokesLeft = _cuts + 2;
        Note = Loc.GetString("wg-chop-game-start");
    }

    /// <summary>
    /// The square the texture is drawn in, in UI units: sized so the part of the picture the ingredient fills takes up
    /// most of the board, with that part in the middle. A small thing in a big frame is cut at a size worth cutting.
    /// </summary>
    private UIBox2 Square()
    {
        var fills = Math.Max(0.2f, Math.Max(_bounds.Width, _bounds.Height));
        var side = Math.Min(Size.X, Size.Y) * 0.62f / fills;
        var middle = new Vector2((_bounds.Left + _bounds.Right) / 2f, (_bounds.Top + _bounds.Bottom) / 2f);
        return UIBox2.FromDimensions(Size / 2f - middle * side, new Vector2(side, side));
    }

    /// <summary>The ingredient's visible shape on screen, in UI units.</summary>
    private UIBox2 Ingredient()
    {
        var square = Square();
        return new UIBox2(square.Left + _bounds.Left * square.Width, square.Top + _bounds.Top * square.Height,
            square.Left + _bounds.Right * square.Width, square.Top + _bounds.Bottom * square.Height);
    }

    /// <summary>A guide line's x on screen, in UI units.</summary>
    private float GuideX(int i)
    {
        var box = Ingredient();
        return box.Left + _guides[i] * box.Width;
    }

    protected override void Pressed(Vector2 at)
    {
        Started = true;
        _stroke.Clear();
        _stroke.Add(at);
    }

    protected override void Moved(Vector2 at, Vector2 by)
    {
        if (Held && !Demo)
            _stroke.Add(at);
    }

    protected override void Released(Vector2 at)
    {
        Judge();
    }

    /// <summary>Scores the stroke just made against the nearest uncut line.</summary>
    private void Judge()
    {
        if (_stroke.Count < 2)
        {
            _stroke.Clear();
            return;
        }

        var box = Ingredient();
        var width = Math.Max(1f, box.Width);
        var height = Math.Max(1f, box.Height);
        var meanX = _stroke.Average(p => p.X);
        var top = Math.Max(box.Top, _stroke.Min(p => p.Y));
        var bottom = Math.Min(box.Bottom, _stroke.Max(p => p.Y));
        _strokesLeft--;

        var nearest = -1;
        var best = float.MaxValue;
        for (var i = 0; i < _guides.Count; i++)
        {
            if (_cutAt.ContainsKey(i))
                continue;
            var d = Math.Abs(meanX - GuideX(i)) / width;
            if (d < best)
            {
                best = d;
                nearest = i;
            }
        }

        var wander = _stroke.Average(p => Math.Abs(p.X - meanX)) / width;
        var reached = (bottom - top) / height >= Reach;
        if (nearest >= 0 && reached && best <= Tolerance)
        {
            var score = Math.Clamp(1f - best / Tolerance * 0.6f - wander / Tolerance * 0.6f, 0.2f, 1f);
            _cutAt[nearest] = Clock;
            _scores.Add(score);
            _pips.Add(score);
            Note = Loc.GetString(score >= 0.85f ? "wg-chop-clean" : "wg-chop-ok");
        }
        else
        {
            _misses.Add((_stroke[0], _stroke[^1]));
            Note = Loc.GetString(reached ? "wg-chop-off-line" : "wg-chop-too-short");
        }

        _stroke.Clear();
        if (_cutAt.Count == _guides.Count || _strokesLeft <= 0)
            End(_guides.Count == 0 ? 1f : _scores.Sum() / _guides.Count, "wg-chop-game-done");
    }

    protected override void Tick(float dt)
    {
        if (!Demo)
            return;

        // The preview makes each cut itself, a little off the line, once the board has its size.
        if (Size.X <= 0f || Size.Y <= 0f)
            return;
        Started = true;
        _demo += dt;
        var next = Enumerable.Range(0, _guides.Count).FirstOrDefault(i => !_cutAt.ContainsKey(i), -1);
        if (next < 0)
            return;
        var box = Ingredient();
        var x = GuideX(next) + box.Width * 0.02f;
        var t = Math.Clamp(_demo / 0.7f, 0f, 1f);
        if (_stroke.Count == 0)
            _stroke.Add(new Vector2(x, box.Top));
        _stroke.Add(new Vector2(x + MathF.Sin(t * 9f) * box.Width * 0.01f, box.Top + box.Height * t));
        if (_demo < 0.9f)
            return;
        Judge();
        _demo = 0f;
    }

    /// <summary>How far a cut has slid the pieces right of it, 0 to 1, easing out.</summary>
    private float Slide(int guide)
    {
        if (!_cutAt.TryGetValue(guide, out var at))
            return 0f;
        var t = Math.Clamp((Clock - at) / SlideTime, 0f, 1f);
        return 1f - (1f - t) * (1f - t);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        if (_drawFailed)
            return;

        // A drawing fault here must never take the whole client down; it just stops drawing the minigame.
        try
        {
            DrawBoard(handle);
        }
        catch (Exception e)
        {
            _drawFailed = true;
            Logger.GetSawmill("wg.cooking").Error($"Chopping minigame failed to draw: {e}");
        }
    }

    private void DrawBoard(DrawingHandleScreen handle)
    {
        var s = UIScale;
        var size = PixelSize;
        Board(handle, new UIBox2(0, 0, size.X, size.Y), s, false);

        var square = Square();
        var box = Ingredient();

        // The ingredient, drawn in pieces between its cut lines; each piece is pushed right by every cut left of it.
        var edges = new List<(float Frac, int Guide)> { (0f, -1) };
        for (var i = 0; i < _guides.Count; i++)
        {
            if (_cutAt.ContainsKey(i))
                edges.Add(((box.Left + _guides[i] * box.Width - square.Left) / square.Width, i));
        }

        edges.Add((1f, -1));
        edges.Sort((a, b) => a.Frac.CompareTo(b.Frac));

        var shift = 0f;
        for (var k = 0; k < edges.Count - 1; k++)
        {
            if (edges[k].Guide >= 0)
                shift += Slide(edges[k].Guide) * SlideGap;
            var from = edges[k].Frac;
            var to = edges[k + 1].Frac;
            if (to <= from)
                continue;

            var dest = new UIBox2(
                (square.Left + from * square.Width + shift) * s, square.Top * s,
                (square.Left + to * square.Width + shift) * s, square.Bottom * s);
            if (_texture != null)
            {
                var region = UIBox2.FromDimensions(new Vector2(from * _texture.Width, 0), new Vector2((to - from) * _texture.Width, _texture.Height));
                handle.DrawTextureRectRegion(_texture, dest, region);
                continue;
            }

            // With no picture to cut, a plain slab the shape the picture would have filled.
            var slab = new UIBox2(Math.Max(dest.Left, (box.Left + shift) * s), box.Top * s, Math.Min(dest.Right, (box.Right + shift) * s), box.Bottom * s);
            if (slab.Right > slab.Left)
                handle.DrawRect(slab, PlainColor);
        }

        // Guide lines over the ingredient only: dashed until cut, a flash of green as the cut is made.
        for (var i = 0; i < _guides.Count; i++)
        {
            var x = GuideX(i) * s;
            if (_cutAt.TryGetValue(i, out var at))
            {
                var before = 0f;
                for (var j = 0; j < _guides.Count; j++)
                {
                    if (j != i && _guides[j] < _guides[i])
                        before += Slide(j) * SlideGap;
                }

                var age = Clock - at;
                var flash = Math.Clamp(1f - age / FlashTime, 0f, 1f);
                var fade = Math.Clamp(1f - (age - FlashTime) / 0.4f, 0f, 1f);
                if (fade <= 0f)
                    continue;
                var lineX = x + (before + Slide(i) * SlideGap / 2f) * s;
                Stroke(handle, new Vector2(lineX, box.Top * s), new Vector2(lineX, box.Bottom * s), 2.5f * s, Mix(CutColor, Color.White, flash).WithAlpha(fade));
                continue;
            }

            for (var y = box.Top * s; y < box.Bottom * s; y += 12f * s)
                Stroke(handle, new Vector2(x, y), new Vector2(x, Math.Min(box.Bottom * s, y + 7f * s)), 2.5f * s, GuideColor);
            if (!Over)
                Disc(handle, new Vector2(x, box.Top * s - 8f * s), (4f + 1.5f * MathF.Sin(Clock * 6f + i)) * s, GoldColor);
        }

        foreach (var (a, b) in _misses)
            Stroke(handle, a * s, b * s, 2.5f * s, MissColor.WithAlpha(0.8f));

        for (var i = 1; i < _stroke.Count; i++)
            Stroke(handle, _stroke[i - 1] * s, _stroke[i] * s, 3f * s, StrokeColor);

        Pips(handle, new Vector2(16f * s, 16f * s), s, _guides.Count, _pips);
    }
}
