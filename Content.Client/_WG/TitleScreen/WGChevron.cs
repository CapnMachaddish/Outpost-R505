using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Timing;

namespace Content.Client._WG.TitleScreen;

/// <summary>A pointed chevron showing whether a row is folded: right when closed, turning down when open.</summary>
public sealed class WGChevron : Control
{
    /// <summary>Degrees per second the chevron turns at; a quarter turn takes about 80 ms.</summary>
    private const float TurnSpeed = 1100f;

    private readonly Vector2[] _quad = new Vector2[4];
    private bool _open;
    private float _angle;

    /// <summary>Points down when true, right when false.</summary>
    public bool Open
    {
        get => _open;
        set => _open = value;
    }

    /// <summary>The chevron's colour.</summary>
    public Color Color { get; set; } = Color.FromHex("#e8dcc4");

    /// <summary>A closed chevron at its smallest useful size, letting clicks through to its row.</summary>
    public WGChevron()
    {
        MinSize = new Vector2(14, 14);
        VerticalAlignment = VAlignment.Center;
        MouseFilter = MouseFilterMode.Ignore;
    }

    /// <summary>Turns toward the state's angle, a quarter turn in about 80 ms.</summary>
    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        var target = _open ? 90f : 0f;
        if (MathF.Abs(_angle - target) < 0.01f)
            return;
        var step = TurnSpeed * args.DeltaSeconds;
        _angle = _angle < target ? MathF.Min(target, _angle + step) : MathF.Max(target, _angle - step);
    }

    /// <summary>Draws the two arms meeting at the tip, turned about the centre.</summary>
    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var size = PixelSize;
        var centre = new Vector2(size.X / 2f, size.Y / 2f);
        var reach = MathF.Min(size.X, size.Y) * 0.22f;
        var stroke = MathF.Max(1.5f, 2f * UIScale);

        // Drawn pointing right, then turned about the centre.
        var tip = new Vector2(reach * 0.6f, 0);
        var upper = new Vector2(-reach * 0.6f, -reach * 1.1f);
        var lower = new Vector2(-reach * 0.6f, reach * 1.1f);
        var turn = Matrix3x2.CreateRotation(_angle * MathF.PI / 180f);
        tip = Vector2.Transform(tip, turn) + centre;
        upper = Vector2.Transform(upper, turn) + centre;
        lower = Vector2.Transform(lower, turn) + centre;

        Stroke(handle, upper, tip, stroke);
        Stroke(handle, lower, tip, stroke);
    }

    /// <summary>A straight stroke of the given width, run past its end so two strokes meet in a point.</summary>
    private void Stroke(DrawingHandleScreen handle, Vector2 from, Vector2 to, float width)
    {
        var along = Vector2.Normalize(to - from);
        var side = new Vector2(-along.Y, along.X) * (width / 2f);
        // Run the stroke half its width past the tip, so the two arms meet in a point rather than a notch.
        to += along * (width / 2f);
        // A reused array: stackalloc fails the client sandbox.
        _quad[0] = from + side;
        _quad[1] = from - side;
        _quad[2] = to + side;
        _quad[3] = to - side;
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, _quad, Color);
    }
}
