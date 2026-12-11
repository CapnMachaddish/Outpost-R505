using System.Linq;
using System.Numerics;
using Robust.Client.Graphics;

namespace Content.Client._WG.Cooking;

/// <summary>
/// The filleting minigame: draw the knife along each curved line down the fish in one stroke, staying on the line from
/// head to tail.
/// </summary>
public sealed class WGFilletMinigame : WGMinigame
{
    private static readonly Color FishColor = Color.FromHex("#8FA7B8");
    private static readonly Color FishBelly = Color.FromHex("#D8E0E6");
    private static readonly Color GuideColor = Color.FromHex("#FFFFFFB0");
    private static readonly Color CutColor = Color.FromHex("#6FCF6F");
    private static readonly Color MissColor = Color.FromHex("#E05A4F");
    private static readonly Color StrokeColor = Color.FromHex("#F0E0B0");

    /// <summary>Points along a cut that the knife has to pass, and how far off the line still counts in full.</summary>
    private const int Marks = 20;
    private const float Close = 0.035f;
    private const float Far = 0.11f;

    /// <summary>The fish's picture; a plain fish shape if there is none.</summary>
    public Texture? Fish;

    /// <summary>Cuts in a round, each a curve of its own.</summary>
    private const int Cuts = 2;

    private readonly List<float> _scores = new();
    private readonly List<List<Vector2>> _done = new();
    private readonly List<Vector2> _stroke = new();
    private readonly float[] _near = new float[Marks];
    private float _demo;

    protected override void Begin()
    {
        _scores.Clear();
        _done.Clear();
        _stroke.Clear();
        Array.Fill(_near, float.MaxValue);
        _demo = 0f;
        Note = Loc.GetString("wg-fillet-game-start");
    }

    /// <summary>
    /// Where a cut runs, in shares of the control. A fish's picture lies head up and to the left with its tail down and
    /// to the right, so the cuts run down that slant: along the back first, then the belly.
    /// </summary>
    private Vector2 Along(int cut, float t)
    {
        var side = Math.Min(Size.X * 0.8f, Size.Y * 0.56f * 1.6f);
        if (Size.X <= 0f || Size.Y <= 0f || side <= 0f)
            return new Vector2(0.5f, 0.5f);

        // Along the fish's length, bowed out to one side of its spine.
        var along = Vector2.Normalize(new Vector2(1f, 0.9f));
        var across = new Vector2(along.Y, -along.X);
        var bow = (0.03f + 0.09f * MathF.Sin(t * MathF.PI)) * (cut == 0 ? 1f : -1f);
        var at = Size / 2f + new Vector2(0, -Size.Y * 0.02f) + along * side * (t - 0.5f) * 0.92f + across * side * bow;
        return at / Size;
    }

    private int Cut => Math.Min(_scores.Count, Cuts - 1);

    protected override void Pressed(Vector2 at)
    {
        Started = true;
        _stroke.Clear();
        Array.Fill(_near, float.MaxValue);
        Trace(at);
    }

    protected override void Moved(Vector2 at, Vector2 by)
    {
        if (Held && !Demo)
            Trace(at);
    }

    protected override void Released(Vector2 at)
    {
        Judge();
    }

    /// <summary>Takes the knife on to a point, noting how near it has come to each mark of the cut.</summary>
    private void Trace(Vector2 at)
    {
        if (Size.X <= 0f || Size.Y <= 0f)
            return;
        _stroke.Add(at);
        var share = at / Size;
        for (var i = 0; i < Marks; i++)
            _near[i] = Math.Min(_near[i], (share - Along(Cut, i / (Marks - 1f))).Length());
    }

    /// <summary>Scores the stroke just made against its cut: every mark by how near the knife came to it.</summary>
    private void Judge()
    {
        if (_stroke.Count < 3)
        {
            _stroke.Clear();
            return;
        }

        var score = _near.Sum(d => d <= Close ? 1f : Math.Clamp(1f - (d - Close) / (Far - Close), 0f, 1f)) / Marks;
        _scores.Add(score);
        _done.Add(_stroke.ToList());
        _stroke.Clear();
        Array.Fill(_near, float.MaxValue);
        Note = Loc.GetString(score >= 0.75f ? "wg-fillet-game-good" : score >= 0.4f ? "wg-fillet-game-fair" : "wg-fillet-game-poor");
        if (_scores.Count >= Cuts)
            End(_scores.Sum() / Cuts, "wg-fillet-game-done");
    }

    protected override void Tick(float dt)
    {
        if (!Demo)
            return;

        // The preview draws each cut itself, with a little wander.
        Started = true;
        _demo += dt;
        var t = _demo / 1.6f;
        if (t <= 1f)
            Trace((Along(Cut, t) + new Vector2(0, 0.012f * MathF.Sin(t * 19f))) * Size);
        else if (_stroke.Count > 0)
            Judge();
        if (_demo > 2.1f)
            _demo = 0f;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var s = UIScale;
        var size = PixelSize;
        Board(handle, new UIBox2(0, 0, size.X, size.Y), s, false);

        // The fish, head to the left: its picture if there is one, else a plain shape.
        var side = Math.Min(size.X * 0.8f, size.Y * 0.56f * 1.6f);
        var middle = size / 2f + new Vector2(0, -size.Y * 0.02f);
        if (Fish != null)
        {
            handle.DrawTextureRect(Fish, new UIBox2(middle.X - side / 2f, middle.Y - side / 2f, middle.X + side / 2f, middle.Y + side / 2f));
        }
        else
        {
            var slant = MathF.Atan2(0.9f, 1f);
            var along = new Vector2(MathF.Cos(slant), MathF.Sin(slant));
            Turned(handle, middle + new Vector2(0, 5f * s), side * 0.42f, side * 0.17f, slant, Color.Black.WithAlpha(0.25f));
            Turned(handle, middle + along * side * 0.4f, side * 0.1f, side * 0.16f, slant, FishColor);
            Turned(handle, middle, side * 0.4f, side * 0.15f, slant, FishColor);
            Turned(handle, middle + new Vector2(-along.Y, along.X) * side * 0.04f, side * 0.34f, side * 0.07f, slant, FishBelly.WithAlpha(0.8f));
            Disc(handle, middle - along * side * 0.3f, 4f * s, Color.Black);
        }

        // The cuts already made, each in the colour of how it went.
        for (var i = 0; i < _done.Count; i++)
            Line(handle, _done[i], s, (_scores[i] >= 0.5f ? CutColor : MissColor).WithAlpha(0.9f), 3f);

        // The line to cut along now, dashed, with a mark where it starts.
        if (!Over)
        {
            for (var i = 0; i < 40; i += 2)
                Stroke(handle, Along(Cut, i / 40f) * size, Along(Cut, (i + 1) / 40f) * size, 2.5f * s, GuideColor);
            Disc(handle, Along(Cut, 0f) * size, (6f + 2f * MathF.Sin(Clock * 6f)) * s, GoldColor);
        }

        Line(handle, _stroke, s, StrokeColor, 3f);
        Pips(handle, new Vector2(16f * s, 16f * s), s, Cuts, _scores);
    }

    private void Line(DrawingHandleScreen handle, List<Vector2> points, float s, Color color, float width)
    {
        for (var i = 1; i < points.Count; i++)
            Stroke(handle, points[i - 1] * s, points[i] * s, width * s, color);
    }
}
