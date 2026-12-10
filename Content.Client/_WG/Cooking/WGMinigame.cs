using System.Numerics;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.Cooking;

/// <summary>
/// A cooking minigame: a control that is played with the mouse and reports how well, 0 to 1, when it is over. Each
/// is a bonus only; the server clamps the score and nothing needs one played.
/// </summary>
public abstract class WGMinigame : Control
{
    /// <summary>The game is over, with its score from 0 (botched) to 1 (perfect).</summary>
    public event Action<float>? OnFinished;

    /// <summary>Plays itself, for the preview command.</summary>
    public bool Demo;

    /// <summary>A line on what to do right now, shown under the game.</summary>
    public string Note { get; protected set; } = string.Empty;

    /// <summary>Whether a round is under way.</summary>
    public virtual bool Running => Started && !Over;

    /// <summary>Seconds since the game was made, for whatever moves on its own.</summary>
    protected float Clock;

    /// <summary>The player has made a first move in this round.</summary>
    protected bool Started;

    /// <summary>The round is done; its last picture stays up a moment before the score goes in.</summary>
    protected bool Over;

    /// <summary>Whether the mouse button is down on the game, and where the mouse is, in the control's own units.</summary>
    protected bool Held;
    protected Vector2 Mouse;

    private float _linger;
    private float _score;

    private readonly Vector2[] _fan = new Vector2[34];
    private readonly Vector2[] _poly = new Vector2[4];
    private readonly Vector2[] _plate = new Vector2[22];

    protected WGMinigame()
    {
        MouseFilter = MouseFilterMode.Stop;
        MinSize = new Vector2(420, 280);
    }

    /// <summary>Starts a new round.</summary>
    public virtual void Start()
    {
        Started = Over = Held = false;
        _linger = 0f;
        Begin();
    }

    /// <summary>Sets a new round up.</summary>
    protected virtual void Begin()
    {
    }

    /// <summary>Plays the round on by a frame; not called once it is over.</summary>
    protected virtual void Tick(float dt)
    {
    }

    /// <summary>The mouse button went down on the game, came up, or the mouse moved over it.</summary>
    protected virtual void Pressed(Vector2 at)
    {
    }

    protected virtual void Released(Vector2 at)
    {
    }

    protected virtual void Moved(Vector2 at, Vector2 by)
    {
    }

    protected void Finish(float score)
    {
        OnFinished?.Invoke(Math.Clamp(score, 0f, 1f));
    }

    /// <summary>Ends the round: its last picture and a closing line stay up a moment, then the score goes in.</summary>
    protected void End(float score, string verdict)
    {
        if (Over)
            return;
        Over = true;
        Held = false;
        _score = Math.Clamp(score, 0f, 1f);
        _linger = 0.9f;
        Note = Loc.GetString(verdict + (_score >= 0.75f ? "-good" : _score >= 0.4f ? "-fair" : "-poor"));
    }

    /// <summary>
    /// If the round is over and its score hasn't gone in yet, sends it now and says so. For leaving while the closing
    /// line is still up: a hidden game gets no more frames, and the score would be lost with it.
    /// </summary>
    public virtual bool Settle()
    {
        if (!Over || _linger <= 0f)
            return false;

        _linger = 0f;
        Finish(_score);
        return true;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        var dt = Math.Min(args.DeltaSeconds, 0.1f);
        Clock += dt;
        if (!Over)
        {
            Tick(dt);
            return;
        }

        if (_linger <= 0f)
            return;
        _linger -= dt;
        if (_linger <= 0f)
            Finish(_score);
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (Over || args.Function != EngineKeyFunctions.UIClick)
            return;
        Held = true;
        Mouse = args.RelativePosition;
        args.Handle();
        Pressed(Mouse);
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);
        if (args.Function != EngineKeyFunctions.UIClick || !Held)
            return;
        Held = false;
        if (!Over)
            Released(args.RelativePosition);
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        var by = args.RelativePosition - Mouse;
        Mouse = args.RelativePosition;
        if (!Over)
            Moved(Mouse, by);
    }

    /// <summary>The wooden board the prep games are played on, with a dusting of flour if asked for.</summary>
    protected void Board(DrawingHandleScreen handle, UIBox2 box, float s, bool floured)
    {
        handle.DrawRect(box, BoardColor);
        var plank = 46f * s;
        var row = 0;
        for (var y = box.Top; y < box.Bottom; y += plank, row++)
        {
            handle.DrawRect(new UIBox2(box.Left, y, box.Right, Math.Min(box.Bottom, y + 1.5f * s)), BoardLine);
            for (var i = 0; i < 5; i++)
            {
                var gx = box.Left + Scatter(row * 17 + i) * box.Width;
                var gy = y + (0.2f + 0.6f * Scatter(row * 17 + i + 5)) * plank;
                if (gy < box.Bottom)
                    handle.DrawRect(new UIBox2(gx, gy, Math.Min(box.Right, gx + (20f + 50f * Scatter(row * 17 + i + 9)) * s), gy + 1f * s), BoardLine.WithAlpha(0.5f));
            }
        }

        if (!floured)
            return;
        for (var i = 0; i < 70; i++)
        {
            var at = new Vector2(box.Left + Scatter(i * 3 + 100) * box.Width, box.Top + Scatter(i * 3 + 101) * box.Height);
            handle.DrawRect(UIBox2.FromDimensions(at, new Vector2((1f + 2f * Scatter(i * 3 + 102)) * s)), Color.White.WithAlpha(0.18f));
        }
    }

    /// <summary>A row of pips for the steps of a round, each coloured for how its step went.</summary>
    protected void Pips(DrawingHandleScreen handle, Vector2 at, float s, int total, IReadOnlyList<float> scores)
    {
        for (var i = 0; i < total; i++)
        {
            var centre = at + new Vector2(i * 20f * s, 0);
            Disc(handle, centre, 7f * s, PipTrack);
            if (i < scores.Count)
                Disc(handle, centre, 5f * s, scores[i] >= 0.75f ? PipGood : scores[i] >= 0.4f ? PipFair : PipPoor);
        }
    }

    /// <summary>The top half of an ellipse, flat side down: an arch.</summary>
    protected void Dome(DrawingHandleScreen handle, Vector2 centre, float rx, float ry, Color color)
    {
        _fan[0] = centre;
        var steps = _fan.Length - 2;
        for (var i = 0; i <= steps; i++)
        {
            var a = MathF.PI + i * MathF.PI / steps;
            _fan[i + 1] = centre + new Vector2(MathF.Cos(a) * rx, MathF.Sin(a) * ry);
        }

        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, _fan, Shape(color));
    }

    /// <summary>An ellipse turned through an angle.</summary>
    protected void Turned(DrawingHandleScreen handle, Vector2 centre, float rx, float ry, float angle, Color color)
    {
        _fan[0] = centre;
        var steps = _fan.Length - 2;
        var (sin, cos) = MathF.SinCos(angle);
        for (var i = 0; i <= steps; i++)
        {
            var a = i * MathF.Tau / steps;
            var x = MathF.Cos(a) * rx;
            var y = MathF.Sin(a) * ry;
            _fan[i + 1] = centre + new Vector2(x * cos - y * sin, x * sin + y * cos);
        }

        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, _fan, Shape(color));
    }

    protected static readonly Color BoardColor = Color.FromHex("#7A5A3C");
    protected static readonly Color BoardLine = Color.FromHex("#6A4C31");
    protected static readonly Color PanelColor = Color.FromHex("#1B1B20");
    protected static readonly Color GoldColor = Color.FromHex("#E8B84A");
    private static readonly Color PipTrack = Color.FromHex("#15151A");
    private static readonly Color PipGood = Color.FromHex("#E8B84A");
    private static readonly Color PipFair = Color.FromHex("#A8A8B4");
    private static readonly Color PipPoor = Color.FromHex("#D9483A");

    protected static Color Mix(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return new Color(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t, a.A + (b.A - a.A) * t);
    }

    /// <summary>A steady number from 0 to 1 for a whole number, for scatter that doesn't flicker between frames.</summary>
    protected static float Scatter(int seed)
    {
        var x = MathF.Sin(seed * 12.9898f + 4.1414f) * 43758.547f;
        return x - MathF.Floor(x);
    }

    protected static float Smooth(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    /// <summary>
    /// A colour as a drawn shape needs it. The engine darkens the colour of raw primitives (it reads it as sRGB and
    /// shows it linear) but not of rectangles and textures, so shapes are given the colour brightened to match.
    /// </summary>
    private static Color Shape(Color color)
    {
        return Color.ToSrgb(color);
    }

    protected void Ellipse(DrawingHandleScreen handle, Vector2 centre, float rx, float ry, Color color)
    {
        _fan[0] = centre;
        var steps = _fan.Length - 2;
        for (var i = 0; i <= steps; i++)
        {
            var a = i * MathF.Tau / steps;
            _fan[i + 1] = centre + new Vector2(MathF.Cos(a) * rx, MathF.Sin(a) * ry);
        }

        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, _fan, Shape(color));
    }

    protected void Triangle(DrawingHandleScreen handle, Vector2 a, Vector2 b, Vector2 c, Color color)
    {
        _poly[0] = a;
        _poly[1] = b;
        _poly[2] = c;
        _poly[3] = c;
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, _poly, Shape(color));
    }

    protected void Quad(DrawingHandleScreen handle, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color color)
    {
        _poly[0] = a;
        _poly[1] = b;
        _poly[2] = c;
        _poly[3] = d;
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, _poly, Shape(color));
    }

    /// <summary>A thick line, as a quad.</summary>
    protected void Stroke(DrawingHandleScreen handle, Vector2 from, Vector2 to, float width, Color color)
    {
        var along = to - from;
        if (along.LengthSquared() < 0.0001f)
            return;
        var side = Vector2.Normalize(new Vector2(-along.Y, along.X)) * (width / 2f);
        Quad(handle, from + side, to + side, to - side, from - side, color);
    }

    /// <summary>A filled circle. Drawn as a fan like every other shape here: the engine's own circles come out darker.</summary>
    protected void Disc(DrawingHandleScreen handle, Vector2 centre, float radius, Color color)
    {
        Ellipse(handle, centre, radius, radius, color);
    }

    /// <summary>A box with rounded corners, as one shape so it is one colour all over.</summary>
    protected void Plate(DrawingHandleScreen handle, UIBox2 box, float corner, Color color)
    {
        if (box.Width <= 0f || box.Height <= 0f)
            return;

        corner = Math.Min(corner, Math.Min(box.Width, box.Height) / 2f);
        _plate[0] = new Vector2((box.Left + box.Right) / 2f, (box.Top + box.Bottom) / 2f);
        var n = 1;
        for (var quarter = 0; quarter < 4; quarter++)
        {
            // Right-bottom, left-bottom, left-top, right-top: round the fan clockwise from the right.
            var cx = quarter is 0 or 3 ? box.Right - corner : box.Left + corner;
            var cy = quarter is 0 or 1 ? box.Bottom - corner : box.Top + corner;
            for (var i = 0; i <= 4; i++)
            {
                var a = (quarter + i / 4f) * MathF.PI / 2f;
                _plate[n++] = new Vector2(cx + MathF.Cos(a) * corner, cy + MathF.Sin(a) * corner);
            }
        }

        _plate[n] = _plate[1];
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, _plate, Shape(color));
    }
}

/// <summary>Pictures for the minigames: the icon of what is being cooked.</summary>
public static class WGMinigameArt
{
    /// <summary>The icon of an entity prototype, or null if there is none to be had.</summary>
    public static Texture? Icon(string? prototype)
    {
        if (prototype == null || !IoCManager.Resolve<IPrototypeManager>().HasIndex<EntityPrototype>(prototype))
            return null;

        try
        {
            return IoCManager.Resolve<IEntityManager>().System<SpriteSystem>().GetPrototypeIcon(prototype).Default;
        }
        catch (Exception)
        {
            // Never take the client down over a picture; the game draws a plain shape without it.
            return null;
        }
    }
}

/// <summary>
/// Hosts a minigame in a window in place of its lists: a heading, a line on how to play, the game, a note that follows
/// the play, and a button to step back.
/// </summary>
public sealed class WGMinigamePanel : BoxContainer
{
    /// <summary>The player stepped back without finishing.</summary>
    public event Action? OnLeft;

    private readonly Label _title;
    private readonly Label _hint;
    private readonly Label _note;
    private readonly Button _back;
    private readonly BoxContainer _slot;
    private WGMinigame? _game;

    public WGMinigamePanel()
    {
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 4;
        VerticalExpand = true;
        Visible = false;

        _title = new Label { StyleClasses = { "LabelHeading" } };
        AddChild(_title);
        _hint = new Label { StyleClasses = { "LabelSubText" } };
        AddChild(_hint);
        _slot = new BoxContainer { Orientation = LayoutOrientation.Vertical, VerticalExpand = true, HorizontalExpand = true };
        AddChild(_slot);
        _note = new Label();
        AddChild(_note);
        _back = new Button { Text = Loc.GetString("wg-minigame-leave") };
        _back.OnPressed += _ =>
        {
            // A round already over counts: its score goes in, which closes the panel the way finishing does.
            if (_game?.Settle() == true)
                return;

            Close();
            OnLeft?.Invoke();
        };
        AddChild(_back);
    }

    /// <summary>The game on show, if any.</summary>
    public WGMinigame? Game => Visible ? _game : null;

    /// <summary>Puts a game on show and starts it.</summary>
    public void Open(WGMinigame game, string title, string hint)
    {
        _slot.RemoveAllChildren();
        _game = game;
        game.HorizontalExpand = true;
        game.VerticalExpand = true;
        _slot.AddChild(game);
        _title.Text = title;
        _hint.Text = hint;
        _note.Text = string.Empty;
        Visible = true;
        game.Start();
    }

    /// <summary>
    /// Hides the game. It stays in the tree until the next one opens: a game ends from inside its own frame update,
    /// where taking a control out of the tree would break the walk over it.
    /// </summary>
    public void Close()
    {
        Visible = false;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_game != null && _note.Text != _game.Note)
            _note.Text = _game.Note;
    }
}
