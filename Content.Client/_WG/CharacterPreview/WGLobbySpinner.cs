using Content.Shared._WG.CharacterPreview;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Input;
using Robust.Shared.Timing;

namespace Content.Client._WG.CharacterPreview;

/// <summary>
/// Holds the lobby's character <see cref="SpriteView"/> and turns it: drag to spin it with momentum, or let it turn
/// slowly on its own. A fast fling always comes to rest facing the player.
/// </summary>
/// <remarks>The heading is counted in quarter turns, positive towards the character's right, south at 0.</remarks>
public sealed partial class WGLobbySpinner : Control
{
    [Dependency] private IConfigurationManager _cfg = default!;

    /// <summary>Mouse travel for one quarter turn, in UI units.</summary>
    public const float TurnDistance = 40f;

    /// <summary>How quickly a fling slows down, per second.</summary>
    public const float Friction = 2f;

    /// <summary>Release speed, in quarter turns a second, from which the spin ends facing south.</summary>
    public const float FastSpin = 6f;

    /// <summary>Fastest spin, in quarter turns a second.</summary>
    public const float MaxSpin = 30f;

    /// <summary>Speed of the automatic turn, in quarter turns a second.</summary>
    public const float AutoSpin = 0.75f;

    // Below this release speed the drag just stops where it is.
    private const float FlingThreshold = 0.3f;

    private SpriteView? _view;
    private bool _autoSpin;

    private float _heading;
    private float _velocity;
    private bool _dragging;
    private float _dragHeading;
    private float _lastMouseX;

    private bool _coasting;
    private float _target;
    private float _decay;
    private float _autoDirection = 1f;

    public WGLobbySpinner()
    {
        IoCManager.InjectDependencies(this);
        MouseFilter = MouseFilterMode.Stop;
        DefaultCursorShape = CursorShape.Hand;
    }

    /// <summary>Current heading in quarter turns; 0 faces south.</summary>
    public float Heading => _heading;

    /// <summary>The cardinal direction the preview shows for a heading.</summary>
    public static Direction DirectionFor(float heading)
    {
        var quarter = ((int) MathF.Round(heading) % 4 + 4) % 4;
        return (Direction) (quarter * 2);
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _cfg.OnValueChanged(CharacterPreviewCVars.LobbyAutoSpin, SetAutoSpin, true);
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        _cfg.UnsubValueChanged(CharacterPreviewCVars.LobbyAutoSpin, SetAutoSpin);
        _dragging = false;
    }

    protected override void ChildAdded(Control newChild)
    {
        base.ChildAdded(newChild);
        if (newChild is not SpriteView view)
            return;

        _view = view;
        view.MouseFilter = MouseFilterMode.Ignore;
        view.OverrideDirection = DirectionFor(_heading);
    }

    protected override void ChildRemoved(Control child)
    {
        base.ChildRemoved(child);
        if (child == _view)
            _view = null;
    }

    private void SetAutoSpin(bool value)
    {
        _autoSpin = value;
        if (!value && !_dragging)
            Release(_velocity);
    }

    /// <summary>Advances the spin by <paramref name="dt"/> seconds.</summary>
    public void Step(float dt)
    {
        if (dt <= 0)
            return;

        if (_dragging)
        {
            // Smoothed drag speed, so letting go flings at the speed of the last tenth of a second.
            var speed = (_dragHeading - _heading) / dt;
            _velocity += (speed - _velocity) * (1f - MathF.Exp(-dt / 0.05f));
            _velocity = Math.Clamp(_velocity, -MaxSpin, MaxSpin);
            _heading = _dragHeading;
        }
        else if (_autoSpin)
        {
            _velocity += (_autoDirection * AutoSpin - _velocity) * (1f - MathF.Exp(-Friction * dt));
            _heading += _velocity * dt;
        }
        else if (_coasting)
        {
            // Eases onto the target: the distance left shrinks at the fling's own rate.
            var left = (_target - _heading) * MathF.Exp(-_decay * dt);
            _velocity = left * _decay;
            _heading = _target - left;
            if (MathF.Abs(left) < 0.01f)
                Settle(_target);
        }

        // Keeps the float small over a long automatic spin; whole turns change nothing on screen.
        if (!_dragging && MathF.Abs(_heading) > 400f)
        {
            var shift = MathF.Round(_heading / 4f) * 4f;
            _heading -= shift;
            _target -= shift;
        }

        if (_view != null)
            _view.OverrideDirection = DirectionFor(_heading);
    }

    /// <summary>Lets go of the spin at <paramref name="velocity"/> quarter turns a second.</summary>
    public void Release(float velocity)
    {
        if (_dragging)
            _heading = _dragHeading;

        _dragging = false;
        _velocity = Math.Clamp(velocity, -MaxSpin, MaxSpin);

        if (MathF.Abs(_velocity) >= FlingThreshold)
            _autoDirection = MathF.Sign(_velocity);

        if (_autoSpin)
            return;

        if (MathF.Abs(_velocity) < FlingThreshold)
        {
            Settle(MathF.Round(_heading));
            return;
        }

        // Where friction alone would stop it, moved onto a whole quarter, or onto south after a fast fling.
        var stop = _heading + _velocity / Friction;
        var target = MathF.Abs(_velocity) >= FastSpin
            ? (_velocity > 0 ? MathF.Ceiling(stop / 4f) : MathF.Floor(stop / 4f)) * 4f
            : MathF.Round(stop);

        if ((target - _heading) * _velocity <= 0)
        {
            Settle(MathF.Round(_heading));
            return;
        }

        _target = target;
        _decay = _velocity / (target - _heading);
        _coasting = true;
    }

    private void Settle(float heading)
    {
        _heading = heading;
        _velocity = 0;
        _coasting = false;
    }

    /// <summary>Starts a drag, as pressing the mouse on the preview does.</summary>
    public void BeginDrag()
    {
        _dragging = true;
        _coasting = false;
        _velocity = 0;
        _dragHeading = _heading;
    }

    /// <summary>Moves a drag by <paramref name="distance"/> UI units to the right.</summary>
    public void Drag(float distance)
    {
        if (_dragging)
            _dragHeading += distance / TurnDistance;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        Step(args.DeltaSeconds);
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function != EngineKeyFunctions.UIClick)
            return;

        BeginDrag();
        _lastMouseX = args.RelativePosition.X;
        // Keeps the mouse so the drag carries on outside the box.
        UserInterfaceManager.ControlFocused = this;
        args.Handle();
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);
        if (args.Function != EngineKeyFunctions.UIClick || !_dragging)
            return;

        Release(_velocity);
        if (UserInterfaceManager.ControlFocused == this)
            UserInterfaceManager.ControlFocused = null;
    }

    protected override void ControlFocusExited()
    {
        base.ControlFocusExited();
        if (_dragging)
            Release(_velocity);
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        if (!_dragging)
            return;

        var x = args.RelativePosition.X;
        Drag(x - _lastMouseX);
        _lastMouseX = x;
    }
}
