using System.Numerics;
using Content.Client._WG.PowderToy.Engine;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Shared.Input;
using Robust.Shared.Timing;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._WG.PowderToy;

/// <summary>Runs a session while in the UI tree, draws it, paints with the mouse and steers stickmen with the keyboard.</summary>
public sealed partial class PowderToyScreen : Control
{
    public const int MaxRadius = 40;
    private const float Aspect = PowderToySession.Width / (float) PowderToySession.Height;

    private static readonly Dictionary<Keyboard.Key, int> Controls = new()
    {
        { Keyboard.Key.Left, 1 },
        { Keyboard.Key.Right, 2 },
        { Keyboard.Key.Up, 4 },
        { Keyboard.Key.Down, 8 },
    };

    private static readonly Dictionary<Keyboard.Key, int> Controls2 = new()
    {
        { Keyboard.Key.A, 1 },
        { Keyboard.Key.D, 2 },
        { Keyboard.Key.W, 4 },
        { Keyboard.Key.S, 8 },
    };

    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private ILogManager _log = default!;

    private readonly Stopwatch _upload = new();
    private OwnedTexture? _texture;
    private Vector2i _mouse;
    private Vector2i _painted;
    private PowderToyBrush? _painting;
    private bool _hovered;
    private int _radius = 5;
    private int _held;
    private int _held2;

    /// <summary>What left click paints.</summary>
    public PowderToyBrush Brush = new(PowderToyBrushKind.Element, Pt.SAND);

    /// <summary>What right click paints, or null to erase.</summary>
    public PowderToyBrush? RightBrush;

    /// <summary>A new game started, so the options need setting again.</summary>
    public event Action<PowderToySession>? Started;

    /// <summary>The game stopped with an error.</summary>
    public event Action? Failed;

    public event Action<int>? RadiusChanged;

    /// <summary>Whether the game stopped with an error and hasn't been restarted.</summary>
    public bool HasFailed { get; private set; }

    /// <summary>Whether anything was painted or opened since the game started.</summary>
    public bool Painted;

    /// <summary>Whether there is nothing to lose or share. Walls aren't particles, so they only count as painted.</summary>
    public bool Empty => !Painted && Session is not { ParticleCount: > 0 };

    public int Radius
    {
        get => _radius;
        set
        {
            value = Math.Clamp(value, 0, MaxRadius);
            if (_radius == value)
                return;

            _radius = value;
            RadiusChanged?.Invoke(value);
        }
    }

    /// <summary>The space bar was pressed.</summary>
    public event Action? PausePressed;

    public PowderToySession? Session { get; private set; }

    /// <summary>Milliseconds the last frame took to hand to the graphics card, on the main thread.</summary>
    public float UploadTime { get; private set; }

    public PowderToyScreen()
    {
        IoCManager.InjectDependencies(this);

        CanKeyboardFocus = true;
        KeyboardFocusOnClick = true;
        MouseFilter = MouseFilterMode.Stop;
        HorizontalExpand = true;
        VerticalExpand = true;
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();

        _input.FirstChanceOnKeyEvent += OnKeyEvent;
        if (Session == null)
            Start();
    }

    /// <summary>Ends this game and starts an empty one.</summary>
    public void Restart()
    {
        Stop();
        Start();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();

        _input.FirstChanceOnKeyEvent -= OnKeyEvent;
        _painting = null;
        _hovered = false;

        // Popping the window out takes it off the tree and puts it back at once, which mustn't end the game.
        UserInterfaceManager.DeferAction(() =>
        {
            if (!IsInsideTree)
                Stop();
        });
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);

        if (args.Function == EngineKeyFunctions.UIClick)
            _painting = Brush;
        else if (args.Function == EngineKeyFunctions.UIRightClick)
            _painting = RightBrush ?? Brush.Opposite();
        else
            return;

        Painted = true;
        _mouse = _painted = ToSimulation(args.RelativePosition);

        // At once, since the button can be up again before the next frame.
        if (Session != null)
            _painting?.Paint(Session, _painted, _mouse, Radius);

        args.Handle();
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);

        if (args.Function == EngineKeyFunctions.UIClick || args.Function == EngineKeyFunctions.UIRightClick)
            _painting = null;
    }

    protected override void KeyboardFocusExited()
    {
        base.KeyboardFocusExited();

        _held = 0;
        _held2 = 0;
        Session?.SetControls(0, 0);
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);

        _hovered = true;
        _mouse = ToSimulation(args.RelativePosition);
        Session?.LookAt(_mouse);
    }

    protected override void MouseExited()
    {
        base.MouseExited();

        _hovered = false;
        Session?.LookAt(null);
    }

    protected override void MouseWheel(GUIMouseWheelEventArgs args)
    {
        base.MouseWheel(args);

        Radius += Math.Sign(args.Delta.Y);
        args.Handle();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (Session == null || _texture == null || HasFailed)
            return;

        if (Session.Error is { } error)
        {
            HasFailed = true;
            _log.GetSawmill("powder.toy").Error($"The Powder Toy stopped: {error}");
            Failed?.Invoke();
            return;
        }

        if (_painting is { } brush)
        {
            brush.Paint(Session, _painted, _mouse, Radius);
            _painted = _mouse;
        }

        Session.Update(args.DeltaSeconds);
        if (!Session.TryTakeFrame(out var pixels))
            return;

        _upload.Restart();
        _texture.SetSubImage<Rgba32>(Vector2i.Zero, (PowderToySession.Width, PowderToySession.Height), pixels);
        UploadTime = (float) _upload.Elapsed.TotalMilliseconds;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        if (_texture == null)
            return;

        var box = PictureBox();
        handle.DrawTextureRect(_texture, box);
        if (!_hovered || HasFailed)
            return;

        var scale = box.Width / PowderToySession.Width;
        var centre = box.TopLeft + (new Vector2(_mouse.X, _mouse.Y) + new Vector2(0.5f)) * scale;
        if (UIBox2.FromDimensions(Vector2.Zero, PixelSize).Contains(centre))
            handle.DrawCircle(centre, (Radius + 0.5f) * scale, Color.White.WithAlpha(0.6f), false);
    }

    private void Start()
    {
        HasFailed = false;
        Painted = false;
        Session = new PowderToySession();
        _texture = _clyde.CreateBlankTexture<Rgba32>((PowderToySession.Width, PowderToySession.Height), "powder-toy");
        Started?.Invoke(Session);
    }

    private void Stop()
    {
        _painting = null;
        Session?.Dispose();
        Session = null;
        _texture?.Dispose();
        _texture = null;
    }

    private void OnKeyEvent(KeyEventArgs args, KeyEventType type)
    {
        if (Session == null || type == KeyEventType.Repeat || type == KeyEventType.Down && !HasKeyboardFocus())
            return;

        if (args.Key == Keyboard.Key.Space && type == KeyEventType.Down)
        {
            PausePressed?.Invoke();
            args.Handle();
            return;
        }

        if (Controls.TryGetValue(args.Key, out var bit))
            _held = type == KeyEventType.Down ? _held | bit : _held & ~bit;
        else if (Controls2.TryGetValue(args.Key, out bit))
            _held2 = type == KeyEventType.Down ? _held2 | bit : _held2 & ~bit;
        else
            return;

        Session.SetControls(_held, _held2);
        if (HasKeyboardFocus())
            args.Handle();
    }

    private UIBox2 PictureBox()
    {
        var width = Math.Min(PixelWidth, PixelHeight * Aspect);
        var size = new Vector2(width, width / Aspect);
        var corner = (PixelSize - size) / 2f;
        return UIBox2.FromDimensions(corner, size);
    }

    private Vector2i ToSimulation(Vector2 position)
    {
        var box = PictureBox();
        var at = (position * UIScale - box.TopLeft) / box.Size;
        return new Vector2i(
            (int) MathF.Floor(Math.Clamp(at.X, 0, 0.9999f) * PowderToySession.Width),
            (int) MathF.Floor(Math.Clamp(at.Y, 0, 0.9999f) * PowderToySession.Height));
    }
}
