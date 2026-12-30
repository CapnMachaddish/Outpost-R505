using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;

namespace Content.Client._WG.Ghost;

/// <summary>A heading of the wide table. A click sorts by its column, and a drag to the side moves the column.</summary>
public sealed class GhostOrbitHeading : Button
{
    /// <summary>Where a dragged column would land beside this heading.</summary>
    public enum Side : byte
    {
        None,
        Left,
        Right,
    }

    /// <summary>How far the pointer goes before a press becomes a drag.</summary>
    private const float DragStart = 8;

    private readonly GhostOrbitLook _look;
    private float? _pressedAt;
    private bool _dragging;

    public readonly GhostOrbitColumn Column;

    public Side Mark;

    /// <summary>Raised by a click that was no drag.</summary>
    public event Action<GhostOrbitColumn>? Sorted;

    /// <summary>Raised while the heading is dragged and when it is let go of, with the pointer's place across the screen.</summary>
    public event Action<GhostOrbitHeading, float>? Dragged;
    public event Action<GhostOrbitHeading, float>? Dropped;

    public GhostOrbitHeading(GhostOrbitLook look, GhostOrbitColumn column)
    {
        _look = look;
        Column = column;
        ClipText = true;
        HorizontalExpand = true;
        SizeFlagsStretchRatio = GhostOrbitTableColumns.Share(column);
        AddStyleClass("ButtonSmall");
        Label.FontOverride = look.KeyFont;
        OnPressed += _ =>
        {
            if (!_dragging)
                Sorted?.Invoke(Column);
        };
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);

        if (args.Function != EngineKeyFunctions.UIClick)
            return;

        _pressedAt = args.PointerLocation.Position.X / UIScale;
        _dragging = false;
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);

        if (_pressedAt is not { } from)
            return;

        var at = args.GlobalPosition.X;
        _dragging |= MathF.Abs(at - from) >= DragStart;
        if (_dragging)
            Dragged?.Invoke(this, at);
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);

        if (args.Function != EngineKeyFunctions.UIClick || _pressedAt == null)
            return;

        var dropped = _dragging;
        _pressedAt = null;
        _dragging = false;
        if (dropped)
            Dropped?.Invoke(this, args.PointerLocation.Position.X / UIScale);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        if (Mark == Side.None)
            return;

        var width = 3f * UIScale;
        var left = Mark == Side.Left ? 0f : PixelSize.X - width;
        handle.DrawRect(UIBox2.FromDimensions(new Vector2(left, 0f), new Vector2(width, PixelSize.Y)), _look.Skin.NewEra);
    }
}
