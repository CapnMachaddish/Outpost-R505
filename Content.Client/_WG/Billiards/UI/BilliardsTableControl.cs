using System.Numerics;
using Content.Client.UserInterface.Systems;
using Content.Shared._WG.Billiards;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Input;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.Billiards.UI;

/// <summary>
/// The felt seen from above: press and drag the way the ball should go to aim and set the power, let go to shoot, and
/// place the cue ball in hand.
/// </summary>
public sealed partial class BilliardsTableControl : Control
{
    public const float PixelsPerUnit = 240f;

    private const float FullPull = 0.6f;
    private const float Gutter = 0.6f;
    private const float TubeX = 2.40625f;
    private const float TubeTop = 1f - BilliardsSimulation.BallRadius;
    private const float FallAcceleration = 5f;

    /// <summary>A ball further left than this is pocketed, and the shader doesn't draw it.</summary>
    private const float OffTable = -0.5f;

    private const float FineAimDegrees = 0.5f;

    /// <summary>How much one step of the wheel changes the power while the wheel sets it.</summary>
    private const float WheelPowerStep = 0.05f;

    /// <summary>How far a draw must go before it sets the aim, so a press doesn't swing it.</summary>
    private const float MinPullLength = 0.02f;

    private static readonly ProtoId<ShaderPrototype> Shader = "WGBilliardsBalls";
    private static readonly SpriteSpecifier TableSprite =
        new SpriteSpecifier.Rsi(new ResPath("/Textures/_WG/Billiards/billiards_table.rsi"), "table");
    private static readonly Vector2 Origin = new(-Gutter);
    private static readonly Vector2 Extent =
        new Vector2(BilliardsSimulation.Length, BilliardsSimulation.Width) + new Vector2(Gutter * 2f);

    [Dependency] private IEntityManager _entity = default!;
    [Dependency] private IPrototypeManager _prototype = default!;

    private readonly BilliardsTableSystem _billiards;
    private readonly SpriteSystem _sprite;
    private readonly ProgressColorSystem _progressColor;
    private readonly ShaderInstance _stage;
    private readonly ShaderInstance _shader;
    private readonly Vector2[] _drawn = new Vector2[BilliardsSimulation.BallCount];
    private readonly List<int> _returned = new();
    private readonly float[] _returnHeight = new float[BilliardsSimulation.BallCount];
    private readonly float[] _returnSpeed = new float[BilliardsSimulation.BallCount];

    private Vector2 _direction = Vector2.UnitX;
    private Vector2 _pointed = Vector2.UnitX;
    private Angle _fineAim;
    private float _power;
    private Vector2? _pullStart;

    /// <summary>The power the wheel was last set to, kept from shot to shot.</summary>
    private float _wheelPower = 0.5f;

    /// <summary>The current draw has gone far enough to set the aim.</summary>
    private bool _drawAimed;
    private bool _canAim;
    private bool _ballInHand;
    private bool _placing;
    private Vector2? _placeAt;
    private bool _aiming;
    private bool _returnFilled;

    /// <summary>
    /// The table is seen upside down in the world, so the balls and cue are drawn and read half a turn round. The
    /// power meter, the tube and the table art stay upright.
    /// </summary>
    private bool _upsideDown;

    public BilliardsTableControl()
    {
        IoCManager.InjectDependencies(this);

        _billiards = _entity.System<BilliardsTableSystem>();
        _sprite = _entity.System<SpriteSystem>();
        _progressColor = _entity.System<ProgressColorSystem>();
        _stage = CreateShader(true);
        _shader = CreateShader(false);
        MouseFilter = MouseFilterMode.Stop;
    }

    public event Action<Vector2, float>? OnAim;
    public event Action<Vector2, float>? OnShoot;
    public event Action<Vector2>? OnPlace;

    public EntityUid? Table { get; set; }

    /// <summary>The wheel sets the power and the draw only aims, instead of the draw doing both and the wheel aiming finely.</summary>
    public bool WheelPower { get; set; }

    /// <summary>The local player is drawing a shot, whose power the window shows over the table's.</summary>
    public bool Drawing => _pullStart != null;

    public void SetTurn(bool canAim, bool ballInHand)
    {
        if (!canAim || !ballInHand)
            _placing = false;
        else if (!_ballInHand || !_canAim)
            BeginPlacing();

        if (!canAim)
        {
            _pullStart = null;
            _power = 0f;
        }

        _canAim = canAim;
        _ballInHand = ballInHand;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (!disposing)
            return;

        _stage.Dispose();
        _shader.Dispose();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (Table is not { } uid || !_billiards.TryGetBalls(uid, out var balls))
            return;

        _upsideDown = _billiards.IsSeenUpsideDown(uid);

        for (var ball = BilliardsSimulation.CueBall + 1; ball < balls.Length; ball++)
        {
            var pocketed = balls[ball].X < 0f;
            if (pocketed == _returned.Contains(ball))
                continue;

            if (!pocketed)
            {
                _returned.Remove(ball);
                continue;
            }

            _returned.Add(ball);
            _returnHeight[ball] = _returnFilled ? TubeTop : SlotHeight(_returned.Count - 1);
            _returnSpeed[ball] = 0f;
        }

        _returnFilled = true;

        for (var slot = 0; slot < _returned.Count; slot++)
        {
            var ball = _returned[slot];
            var rest = SlotHeight(slot);
            if (_returnHeight[ball] <= rest)
            {
                _returnHeight[ball] = rest;
                continue;
            }

            _returnSpeed[ball] += FallAcceleration * args.DeltaSeconds;
            _returnHeight[ball] = MathF.Max(rest, _returnHeight[ball] - _returnSpeed[ball] * args.DeltaSeconds);
        }
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        if (Table is not { } uid
            || !_billiards.TryGetBalls(uid, out var balls)
            || !_entity.TryGetComponent(uid, out WGBilliardsTableComponent? table))
        {
            return;
        }

        var aimed = _billiards.IsAiming((uid, table));
        var direction = table.AimDirection;
        var pull = aimed ? table.AimPower : -1f;
        var power = aimed ? table.AimPower : 0f;
        var guide = 0f;
        var struck = Vector2.Zero;

        if (_canAim && _placing)
        {
            pull = -1f;
            power = 0f;
        }
        else if (_canAim && _aiming)
        {
            direction = _direction;
            pull = _power;
            power = _power;
            guide = Guide(balls, direction, out struck);
        }

        handle.UseShader(_stage);
        handle.DrawTextureRect(Texture.White, PixelSizeBox);
        handle.UseShader(null);

        var scale = PixelSize / Extent;
        var center = PixelSize / 2f + new Vector2(0f, BilliardsTableSystem.Apron / 2f) * scale;
        var half = BilliardsTableSystem.SpriteSize / 2f * scale;
        handle.DrawTextureRect(_sprite.Frame0(TableSprite), new UIBox2(center - half, center + half));

        Array.Copy(balls, _drawn, balls.Length);
        if (_canAim && _placing && _placeAt is { } placing)
            _drawn[BilliardsSimulation.CueBall] = placing;

        if (_upsideDown)
        {
            direction = -direction;
            struck = -struck;
            for (var ball = 0; ball < _drawn.Length; ball++)
            {
                if (_drawn[ball].X > OffTable)
                    _drawn[ball] = HalfTurn(_drawn[ball]);
            }
        }

        foreach (var ball in _returned)
        {
            _drawn[ball] = new Vector2(TubeX, _returnHeight[ball]);
        }

        if (!_billiards.TryApplyShader(uid, _shader, _drawn, direction, pull, guide, _upsideDown))
            return;

        var meter = _progressColor.GetProgressColor(1f - power);
        _shader.SetParameter("guideNormal", struck);
        _shader.SetParameter("meterPower", power);
        _shader.SetParameter("meterColor", new Vector3(meter.R, meter.G, meter.B));

        handle.UseShader(_shader);
        handle.DrawTextureRect(Texture.White, PixelSizeBox);
        handle.UseShader(null);
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);

        if (!_canAim || Table is not { } uid || !_billiards.TryGetBalls(uid, out var balls))
            return;

        var mouse = ToTable(args.RelativePixelPosition);
        if (_placing)
        {
            var spot = Vector2.Clamp(mouse,
                new Vector2(BilliardsSimulation.BallRadius),
                new Vector2(BilliardsSimulation.Length, BilliardsSimulation.Width)
                    - new Vector2(BilliardsSimulation.BallRadius));

            if (_entity.TryGetComponent(uid, out WGBilliardsTableComponent? table)
                && BilliardsSimulation.CanPlace(table.Balls, spot))
            {
                _placeAt = spot;
            }

            return;
        }

        // The shot goes the way the mouse was dragged from where the button went down, harder the further the drag.
        if (_pullStart is not { } start)
            return;

        var pull = mouse - start;
        var length = pull.Length();
        if (!WheelPower)
            _power = Math.Clamp(length / FullPull, 0f, 1f);

        if (length >= MinPullLength)
        {
            _pointed = pull / length;
            _direction = _fineAim.RotateVec(_pointed);
            _drawAimed = true;
        }

        OnAim?.Invoke(_direction, _power);
    }

    /// <summary>While drawing, the wheel turns the aim a fraction of a degree at a time, for thin cuts, or sets the power.</summary>
    protected override void MouseWheel(GUIMouseWheelEventArgs args)
    {
        base.MouseWheel(args);

        if (!_canAim || _placing || _pullStart == null || args.Delta.Y == 0f)
            return;

        if (WheelPower)
        {
            _wheelPower = Math.Clamp(_wheelPower + WheelPowerStep * MathF.Sign(args.Delta.Y), WheelPowerStep, 1f);
            _power = _wheelPower;
        }
        else
        {
            _fineAim += Angle.FromDegrees(FineAimDegrees * MathF.Sign(args.Delta.Y));
            _direction = _fineAim.RotateVec(_pointed);
        }

        _aiming = true;
        OnAim?.Invoke(_direction, _power);
        args.Handle();
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);

        if (!_canAim)
            return;

        if (args.Function == EngineKeyFunctions.UIClick && _placing)
        {
            // A click before the mouse has found a free spot keeps the ball in hand.
            if (_placeAt is { } spot)
            {
                _placing = false;
                OnPlace?.Invoke(spot);
            }
        }
        else if (args.Function == EngineKeyFunctions.UIClick)
        {
            _pullStart = ToTable(args.RelativePixelPosition);
            _fineAim = Angle.Zero;
            _power = WheelPower ? _wheelPower : 0f;
            _drawAimed = false;
            _aiming = true;
            OnAim?.Invoke(_direction, _power);
        }
        else if (args.Function == EngineKeyFunctions.UIRightClick && _pullStart != null)
        {
            CancelPull();
        }
        else if (args.Function == EngineKeyFunctions.UIRightClick && _ballInHand && !_placing)
        {
            BeginPlacing();
        }
        else
        {
            return;
        }

        args.Handle();
    }

    /// <summary>Letting go of a full enough draw takes the shot; a short one is put down.</summary>
    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);

        if (args.Function != EngineKeyFunctions.UIClick || _pullStart == null)
            return;

        // A draw too short to have aimed yet would fire along the last one.
        if (_canAim && _drawAimed && _power >= SharedBilliardsTableSystem.MinShotPower)
            OnShoot?.Invoke(_direction, _power);

        CancelPull();
        args.Handle();
    }

    private static float SlotHeight(int slot)
    {
        return BilliardsSimulation.BallRadius * (1 + slot * 2);
    }

    private static float Guide(Vector2[] balls, Vector2 direction, out Vector2 struck)
    {
        struck = Vector2.Zero;
        const float radius = BilliardsSimulation.BallRadius;
        var cue = balls[BilliardsSimulation.CueBall];

        var length = float.MaxValue;
        if (direction.X != 0f)
        {
            var edge = direction.X > 0f ? BilliardsSimulation.Length - radius : radius;
            length = MathF.Min(length, (edge - cue.X) / direction.X);
        }

        if (direction.Y != 0f)
        {
            var edge = direction.Y > 0f ? BilliardsSimulation.Width - radius : radius;
            length = MathF.Min(length, (edge - cue.Y) / direction.Y);
        }

        for (var ball = BilliardsSimulation.CueBall + 1; ball < balls.Length; ball++)
        {
            var offset = balls[ball] - cue;
            var along = Vector2.Dot(offset, direction);
            var gapSquared = radius * radius * 4f - (offset.LengthSquared() - along * along);
            if (along <= 0f || gapSquared <= 0f)
                continue;

            var reach = along - MathF.Sqrt(gapSquared);
            if (reach >= length)
                continue;

            length = reach;
            struck = Vector2.Normalize(offset - direction * reach);
        }

        return MathF.Max(length, 0f);
    }

    private ShaderInstance CreateShader(bool background)
    {
        var shader = _prototype.Index(Shader).InstanceUnique();
        shader.SetParameter("origin", Origin);
        shader.SetParameter("extent", Extent);
        // A rect drawn on screen has UV2 from its bottom left, as a sprite does, so y is already up, as ToTable reads it.
        shader.SetParameter("flipped", 0f);
        shader.SetParameter("stage", 1f);
        shader.SetParameter("background", background ? 1f : 0f);
        return shader;
    }

    private Vector2 ToTable(Vector2 pixelPosition)
    {
        var uv = new Vector2(pixelPosition.X / PixelWidth, 1f - pixelPosition.Y / PixelHeight);
        var position = Origin + uv * Extent;
        return _upsideDown ? HalfTurn(position) : position;
    }

    /// <summary>A position on the table turned half round the middle of the felt.</summary>
    private static Vector2 HalfTurn(Vector2 position)
    {
        return new Vector2(BilliardsSimulation.Length, BilliardsSimulation.Width) - position;
    }

    private void BeginPlacing()
    {
        _placing = true;
        _placeAt = null;
        _pullStart = null;
        _power = 0f;
    }

    private void CancelPull()
    {
        _pullStart = null;
        _power = 0f;
        _aiming = false;
        _drawAimed = false;
        OnAim?.Invoke(_direction, _power);
    }
}
