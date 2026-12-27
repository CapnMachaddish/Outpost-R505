using System.Linq;
using System.Numerics;
using Robust.Client.Graphics;

namespace Content.Client._WG.Cooking;

/// <summary>The kneading minigame: press into the dough and push it the way the arrow points, turn after turn.</summary>
public sealed class WGKneadMinigame : WGMinigame
{
    private static readonly Color DoughColor = Color.FromHex("#EBD9B2");
    private static readonly Color DoughShade = Color.FromHex("#CDB98E");
    private static readonly Color DoughLight = Color.FromHex("#F7ECD2");

    /// <summary>Pushes in a round.</summary>
    private const int Pushes = 6;

    /// <summary>How far a push must travel to count in full, as a share of the smaller side of the board.</summary>
    private const float Travel = 0.26f;

    private readonly List<float> _scores = new();
    private Vector2 _from;
    private Vector2 _push;
    private float _want;
    private float _turn;
    private float _spring;
    private float _demo;

    protected override void Begin()
    {
        _scores.Clear();
        _push = Vector2.Zero;
        _turn = _spring = _demo = 0f;
        _want = Want(0);
        Note = Loc.GetString("wg-knead-game-start");
    }

    /// <summary>The way each push should go: away from the cook, a little to one side and then the other.</summary>
    private static float Want(int push)
    {
        return (push % 3) switch
        {
            0 => -MathF.PI / 2f,
            1 => -MathF.PI / 4f,
            _ => -MathF.PI * 3f / 4f,
        };
    }

    private Vector2 Centre => Size / 2f + new Vector2(0, Size.Y * 0.08f);
    private float Radius => Math.Min(Size.X, Size.Y) * 0.2f;

    protected override void Pressed(Vector2 at)
    {
        // A push starts on the dough.
        if ((at - Centre).Length() > Radius * 1.5f)
        {
            Held = false;
            return;
        }

        Started = true;
        _from = at;
        _push = Vector2.Zero;
    }

    protected override void Moved(Vector2 at, Vector2 by)
    {
        if (Held)
            _push = at - _from;
    }

    protected override void Released(Vector2 at)
    {
        Push(at - _from);
    }

    private void Push(Vector2 push)
    {
        var need = Math.Min(Size.X, Size.Y) * Travel;
        var length = push.Length();
        _push = Vector2.Zero;
        if (length < need * 0.25f)
        {
            Note = Loc.GetString("wg-knead-game-short");
            return;
        }

        // Straight along the arrow and far enough is a full push; off to the side or short is less.
        var along = Math.Max(0f, Vector2.Dot(push / length, new Vector2(MathF.Cos(_want), MathF.Sin(_want))));
        var score = along * along * Math.Min(1f, length / need);
        _scores.Add(score);
        _spring = 1f;
        _turn += MathF.PI / 2f;
        Note = Loc.GetString(score >= 0.75f ? "wg-knead-game-good" : score >= 0.4f ? "wg-knead-game-fair" : "wg-knead-game-poor");
        if (_scores.Count >= Pushes)
            End(_scores.Sum() / Pushes, "wg-knead-game-done");
        else
            _want = Want(_scores.Count);
    }

    protected override void Tick(float dt)
    {
        _spring = Math.Max(0f, _spring - dt * 3f);
        if (!Demo)
            return;

        // The preview pushes on its own: a stroke along the arrow, then a breath.
        Started = true;
        _demo += dt;
        var need = Math.Min(Size.X, Size.Y) * Travel;
        var way = new Vector2(MathF.Cos(_want), MathF.Sin(_want));
        if (_demo < 0.6f)
        {
            _push = way * need * 1.1f * (_demo / 0.6f);
        }
        else if (_push != Vector2.Zero)
        {
            Push(_push);
        }

        if (_demo > 1.1f)
            _demo = 0f;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var s = UIScale;
        var size = PixelSize;
        Board(handle, new UIBox2(0, 0, size.X, size.Y), s, true);

        var centre = Centre * s;
        var radius = Radius * s;
        var push = _push * s;
        var length = push.Length();
        var need = Math.Min(size.X, size.Y) * Travel;

        // The dough stretches the way it is pushed and springs back wider once let go.
        var stretch = Math.Min(1f, length / Math.Max(1f, need));
        var angle = length > 1f ? MathF.Atan2(push.Y, push.X) : _turn;
        var rx = radius * (1.25f + 0.55f * stretch + 0.12f * _spring);
        var ry = radius * (1f - 0.3f * stretch + 0.12f * _spring);
        var at = centre + push * 0.35f;
        Turned(handle, at + new Vector2(0, 5f * s), rx * 1.03f, ry * 1.05f, angle, Color.Black.WithAlpha(0.25f));
        Turned(handle, at, rx, ry, angle, DoughShade);
        Turned(handle, at - new Vector2(0, 3f * s), rx * 0.93f, ry * 0.88f, angle, DoughColor);
        Turned(handle, at + new Vector2(MathF.Cos(angle + 2.4f), MathF.Sin(angle + 2.4f)) * radius * 0.35f, rx * 0.35f, ry * 0.25f, angle, DoughLight.WithAlpha(0.7f));
        // A crease where it was last folded over.
        var fold = new Vector2(MathF.Cos(_turn), MathF.Sin(_turn));
        Stroke(handle, at - fold * rx * 0.5f, at + fold * rx * 0.5f, 2f * s, DoughShade.WithAlpha(0.8f));

        // The arrow to push along, from the dough outward.
        if (!Over)
        {
            var way = new Vector2(MathF.Cos(_want), MathF.Sin(_want));
            var side = new Vector2(-way.Y, way.X);
            var tail = centre + way * radius * 1.5f;
            var head = tail + way * need * 0.75f;
            var glow = GoldColor.WithAlpha(0.55f + 0.25f * MathF.Sin(Clock * 6f));
            Stroke(handle, tail, head, 7f * s, glow);
            Triangle(handle, head + way * 16f * s, head + side * 13f * s, head - side * 13f * s, glow);
        }

        // The hands' own stroke, while it is being made.
        if (Held && length > 1f)
            Stroke(handle, _from * s, (_from + _push) * s, 3f * s, Color.White.WithAlpha(0.6f));

        Pips(handle, new Vector2(16f * s, 16f * s), s, Pushes, _scores);
    }
}
