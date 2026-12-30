using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Client._WG.UserInterface.ResizeEdges;

/// <summary>
/// An invisible strip along some edges of its parent, on top of the parent's children and a few pixels past its frame.
/// A left press on it, and the drag that follows, pass through to the parent, so the parent's own resize grab is easy
/// to catch. The pointer at rest and the mouse wheel go to whatever is under the strip.
/// </summary>
/// <remarks>
/// The engine routes the wheel to the topmost control under the pointer and only bubbles it up through that control's
/// parents, and content can't forward it to a sibling. So the strip takes hit tests only while the click button is
/// held, which covers the press, and tracks the hover itself each frame, setting the resize cursor directly once the
/// engine has set its own for the frame.
/// </remarks>
public sealed partial class WGResizeEdge : Control
{
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IClyde _clyde = default!;

    /// <summary>How far inside the parent's frame the strip reaches, in virtual pixels.</summary>
    public const float Inside = 3;

    /// <summary>How far outside the parent's frame the strip reaches, in virtual pixels.</summary>
    public const float Outside = 6;

    /// <summary>How far from a corner the diagonal cursor reaches, matching the windows' own drag margin.</summary>
    private const float CornerReach = 7;

    /// <summary>
    /// How much wider the strip is while the pointer is on it, so a hand drifting a pixel across its edge doesn't flip
    /// the cursor back and forth. Inside it stays within every window's own drag margin (6 to 16 pixels), where a press
    /// still resizes.
    /// </summary>
    public const float HoverInside = 6;

    /// <inheritdoc cref="HoverInside"/>
    public const float HoverOutside = 10;

    private readonly DirectionFlag _edges;
    private readonly Func<bool>? _enabled;
    private readonly Action _applyCursor;
    private Control? _parent;
    private bool _pressed;
    private bool _hovered;
    private ICursor? _cursor;
    private bool _cursorQueued;

    // Shared, so a probe sees every strip as a press would, and a higher window's strip still covers a lower one's.
    private static bool _probing;

    /// <summary>Whether the pointer is on the strip, as of the last <see cref="Track"/>.</summary>
    public bool Hovered => _hovered;

    /// <summary>Whether a press on the strip is still held.</summary>
    public bool Pressed => _pressed;

    /// <summary>Whether the resize cursor is waiting for the engine's deferred actions to put it on.</summary>
    public bool CursorQueued => _cursorQueued;

    /// <param name="edges">The parent's edges the strip covers.</param>
    /// <param name="enabled">Whether the parent can be resized right now; always, if null.</param>
    public WGResizeEdge(DirectionFlag edges, Func<bool>? enabled = null)
    {
        IoCManager.InjectDependencies(this);
        _edges = edges;
        _enabled = enabled;
        _applyCursor = ApplyCursor;
        MouseFilter = MouseFilterMode.Pass;
    }

    // Tracked from parenting rather than tree entry, so children a parent adds before it is shown can't cover the strip.
    protected override void Parented(Control newParent)
    {
        base.Parented(newParent);
        _parent = newParent;
        _parent.OnChildAdded += OnSiblingAdded;
    }

    protected override void Deparented()
    {
        if (_parent != null)
            _parent.OnChildAdded -= OnSiblingAdded;
        _parent = null;
        base.Deparented();
    }

    // A child added later would otherwise cover the strip; overlays that ignore the mouse can stay above it.
    private void OnSiblingAdded(Control child)
    {
        if (child != this && child.MouseFilter != MouseFilterMode.Ignore && Parent != null)
            SetPositionLast();
    }

    // Only a held click button makes the strip a hit target, so the wheel and the resting pointer reach what is under it.
    protected override bool HasPoint(Vector2 point)
    {
        return InBand(point + Position) && (_probing || _pressed || ClickHeld());
    }

    /// <summary>
    /// Whether a key bound to the click is down. The engine marks the key down before its press hit test, so this holds
    /// for the press itself.
    /// </summary>
    private bool ClickHeld()
    {
        var bindings = _input.GetKeyBindings(EngineKeyFunctions.UIClick);
        if (bindings.Count == 0)
            return _input.IsKeyDown(Keyboard.Key.MouseLeft);

        foreach (var binding in bindings)
        {
            if (_input.IsKeyDown(binding.BaseKey))
                return true;
        }

        return false;
    }

    /// <summary>Whether a point in the parent's coordinates is on the strip, widened while it is hovered.</summary>
    private bool InBand(Vector2 p)
    {
        if (Parent is not { } parent || _enabled?.Invoke() == false)
            return false;

        var size = parent.Size;
        var outside = _hovered ? HoverOutside : Outside;
        var inside = _hovered ? HoverInside : Inside;
        if (p.X < -outside || p.Y < -outside || p.X > size.X + outside || p.Y > size.Y + outside)
            return false;

        return (_edges & DirectionFlag.West) != 0 && p.X < inside
            || (_edges & DirectionFlag.East) != 0 && p.X > size.X - inside
            || (_edges & DirectionFlag.North) != 0 && p.Y < inside
            || (_edges & DirectionFlag.South) != 0 && p.Y > size.Y - inside;
    }

    /// <summary>Whether a press at <paramref name="pointer"/> would land on the strip, with nothing above it there.</summary>
    public bool Covers(ScreenCoordinates pointer)
    {
        if (Parent is not { } parent || !InBand((pointer.Position - parent.GlobalPixelPosition) / parent.UIScale))
            return false;

        _probing = true;
        try
        {
            return UserInterfaceManager.MouseGetControl(pointer) == this;
        }
        finally
        {
            _probing = false;
        }
    }

    // Runs after the engine's own hover update and before its cursor update.
    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        Track(_input.MouseScreenPosition);
    }

    /// <summary>
    /// Updates the hover from the pointer and shows the resize cursor while it is on the strip. During a drag the cursor
    /// stays as it was pressed; the engine shows it from <see cref="Control.DefaultCursorShape"/> while the strip has
    /// the press.
    /// </summary>
    public void Track(ScreenCoordinates pointer)
    {
        if (_pressed)
            return;

        // Another control's drag keeps its own cursor.
        var focused = UserInterfaceManager.ControlFocused;
        if ((focused != null && focused != this) || !Covers(pointer) || Parent is not { } parent)
        {
            Unhover();
            return;
        }

        _hovered = true;
        var p = (pointer.Position - parent.GlobalPixelPosition) / parent.UIScale;
        var shape = ShapeAt(_edges, p, parent.Size, HoverInside);
        if (DefaultCursorShape != shape)
            DefaultCursorShape = shape;

        // The engine sets the hovered control's cursor later this frame whenever the hover, the focus or that control's
        // cursor changes, so the resize cursor goes on after it, from the deferred actions that run next.
        _cursor = _clyde.GetStandardCursor(Standard(shape));
        if (_cursorQueued)
            return;

        _cursorQueued = true;
        UserInterfaceManager.DeferAction(_applyCursor);
    }

    private void ApplyCursor()
    {
        _cursorQueued = false;
        if (_hovered && !_pressed && _cursor != null)
            _clyde.SetCursor(_cursor);
    }

    private void Unhover()
    {
        if (!_hovered)
            return;

        _hovered = false;
        // Assigning the world cursor makes the engine pick the cursor again for whatever it hovers. Unhovered from a
        // frame update, that is later this frame.
        var ui = UserInterfaceManager;
        var world = ui.WorldCursor;
        ui.WorldCursor = world;
    }

    /// <summary>Drops the press and the hover when the release or the next frame can't reach the strip.</summary>
    private void Reset()
    {
        _pressed = false;
        Unhover();
    }

    // A window closed mid-drag never sends the release.
    protected override void ExitedTree()
    {
        Reset();
        base.ExitedTree();
    }

    // Hidden, the strip gets neither the release nor frame updates.
    protected override void VisibilityChanged(bool newVisible)
    {
        base.VisibilityChanged(newVisible);
        if (!newVisible)
            Reset();
    }

    // The engine stops routing the press here, for example when another button is pressed mid-drag.
    protected override void ControlFocusExited()
    {
        base.ControlFocusExited();
        _pressed = false;
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function == EngineKeyFunctions.UIClick)
            _pressed = true;
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);
        if (args.Function == EngineKeyFunctions.UIClick)
            _pressed = false;
    }

    private static StandardCursorShape Standard(CursorShape shape)
    {
        return shape switch
        {
            CursorShape.HResize => StandardCursorShape.HResize,
            CursorShape.VResize => StandardCursorShape.VResize,
            CursorShape.NWSEResize => StandardCursorShape.NWSEResize,
            CursorShape.NESWResize => StandardCursorShape.NESWResize,
            _ => StandardCursorShape.Arrow,
        };
    }

    /// <summary>
    /// The resize cursor at a point on the strip, in the parent's coordinates, for a strip reaching
    /// <paramref name="inside"/> into the frame. Near a corner, within the windows' own 7-pixel margin, it takes the
    /// diagonal, as their drag code does.
    /// </summary>
    public static CursorShape ShapeAt(DirectionFlag edges, Vector2 p, Vector2 size, float inside = Inside)
    {
        var west = (edges & DirectionFlag.West) != 0 && p.X < inside;
        var east = !west && (edges & DirectionFlag.East) != 0 && p.X > size.X - inside;
        var north = (edges & DirectionFlag.North) != 0 && p.Y < inside;
        var south = !north && (edges & DirectionFlag.South) != 0 && p.Y > size.Y - inside;

        if (west || east)
        {
            north |= (edges & DirectionFlag.North) != 0 && p.Y < CornerReach;
            south |= !north && (edges & DirectionFlag.South) != 0 && p.Y > size.Y - CornerReach;
        }

        if (north || south)
        {
            west |= (edges & DirectionFlag.West) != 0 && p.X < CornerReach;
            east |= !west && (edges & DirectionFlag.East) != 0 && p.X > size.X - CornerReach;
        }

        if ((north || south) && (west || east))
            return north == west ? CursorShape.NWSEResize : CursorShape.NESWResize;
        if (north || south)
            return CursorShape.VResize;
        return west || east ? CursorShape.HResize : CursorShape.Arrow;
    }
}
