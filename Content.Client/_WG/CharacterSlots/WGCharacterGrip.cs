using Content.Client._WG.FontAwesome;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;

namespace Content.Client._WG.CharacterSlots;

/// <summary>The grip a row of the character list is dragged by.</summary>
public sealed class WGCharacterGrip : Control
{
    private static readonly Color Idle = Color.FromHex("#7B7F7E");

    private readonly Label _icon;
    private bool _dragging;

    /// <summary>The mouse moved with the grip held; carries its height on the screen, in UI units.</summary>
    public event Action<float>? Dragged;

    /// <summary>The grip was let go.</summary>
    public event Action? Dropped;

    public WGCharacterGrip()
    {
        MouseFilter = MouseFilterMode.Stop;
        DefaultCursorShape = CursorShape.Hand;
        VerticalAlignment = VAlignment.Center;
        Margin = new Thickness(6, 0, 0, 0);
        ToolTip = Loc.GetString("wg-character-slots-grip-tooltip");

        _icon = WGFontAwesome.Label("grip-vertical", 14);
        _icon.FontColorOverride = Idle;
        AddChild(_icon);
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function != EngineKeyFunctions.UIClick)
            return;

        _dragging = true;
        _icon.FontColorOverride = Color.White;
        // Keeps the mouse, so the drag carries on outside the grip.
        UserInterfaceManager.ControlFocused = this;
        args.Handle();
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);
        if (args.Function != EngineKeyFunctions.UIClick || !_dragging)
            return;

        Drop();
        if (UserInterfaceManager.ControlFocused == this)
            UserInterfaceManager.ControlFocused = null;
    }

    protected override void ControlFocusExited()
    {
        base.ControlFocusExited();
        if (_dragging)
            Drop();
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        if (_dragging)
            Dragged?.Invoke(args.GlobalPosition.Y);
    }

    private void Drop()
    {
        _dragging = false;
        _icon.FontColorOverride = Idle;
        Dropped?.Invoke();
    }
}
