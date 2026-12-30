using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Content.Client._WG.Billiards.UI;
using Content.Shared._WG.Billiards;
using Content.Shared.Popups;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Billiards;

/// <summary>
/// Replays shots on every billiards table and draws the balls: on the table's own sprite when it has a balls layer,
/// and in the game window.
/// </summary>
public sealed partial class BilliardsTableSystem : SharedBilliardsTableSystem
{
    public const float Apron = 0.175f;

    private const float Rail = 0.2f;
    private const float TableLength = BilliardsSimulation.Length + Rail * 2f;
    private const float ContactSoundInterval = 0.08f;
    private const float SpriteMargin = 1.35f;

    public static readonly Vector2 SpriteSize = new(TableLength, TableLength + Apron);

    private static readonly ProtoId<ShaderPrototype> Shader = "WGBilliardsBalls";
    private static readonly Quaternion HalfTurn = new(0f, 0f, 1f, 0f);
    private static readonly Vector2 Hidden = new(-10f, -10f);
    private static readonly Vector2 Felt = new(BilliardsSimulation.Length, BilliardsSimulation.Width);
    private static readonly Vector2 SpriteExtent = Felt + new Vector2(SpriteMargin * 2f);
    private static readonly Vector2 BallLayerScale = SpriteExtent / SpriteSize;

    /// <summary>The balls canvas texture's own size, in tiles.</summary>
    private static readonly Vector2 CanvasTiles = new Vector2(96f, 103f) / EyeManager.PixelsPerMeter;

    /// <summary>Draws a multi-piece table's root over its other pieces, which would otherwise hide its balls.</summary>
    private const uint RootRenderOrder = 1;

    private const float FootprintCheckSeconds = 0.5f;
    private static readonly AudioParams ContactAudio = AudioParams.Default.WithVolume(-6f).WithVariation(0.15f);

    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private IPlayerManager _player = default!;

    private readonly Dictionary<EntityUid, Display> _displays = new();
    private readonly HashSet<EntityUid> _rolling = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGBilliardsTableComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGBilliardsTableComponent, AfterAutoHandleStateEvent>(OnState);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        using var query = EntityQueryEnumerator<WGBilliardsTableComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var table, out var sprite))
        {
            if (!_displays.TryGetValue(uid, out var display))
            {
                display = new Display(table.Shots);
                _displays.Add(uid, display);

                // Tables without a balls layer still replay shots for the window, but need no shader of their own.
                if (_sprite.LayerMapTryGet((uid, sprite), WGBilliardsTableLayers.Balls, out var layer, false))
                {
                    var shader = _prototype.Index(Shader).InstanceUnique();
                    shader.SetParameter("extent", SpriteExtent);
                    shader.SetParameter("flipped", 0f);
                    shader.SetParameter("stage", 0f);
                    shader.SetParameter("background", 0f);
                    shader.SetParameter("guideNormal", Vector2.Zero);
                    display.Shader = shader;
                    display.Layer = layer;
                    display.Decor = table.Felt != null || table.FeltInsetMin != null;
                    sprite.LayerSetShader(layer, shader);
                    if (!display.Decor)
                        _sprite.LayerSetScale((uid, sprite), layer, BallLayerScale);
                }
            }

            Animate((uid, table), display, frameTime);

            if (display.Shader is not { } layerShader)
                continue;

            if (display.Decor)
            {
                UpdateFelt((uid, table, sprite), display, layerShader, frameTime);
                if (display.Felt == null)
                    continue;
            }

            // Only push uniforms while something on the table changes: balls rolling, a cue drawn, the view turned.
            var aiming = IsAiming((uid, table));
            var facing = (_transform.GetWorldRotation(uid) + _eye.CurrentEye.Rotation).GetCardinalDir();
            if (!display.Changed && display.Simulation == null && !aiming && !display.WasAiming
                && facing == display.Facing)
            {
                continue;
            }

            display.Changed = false;
            display.WasAiming = aiming;
            display.Facing = facing;

            if (!display.Decor)
            {
                var feltShift = (-facing.ToAngle()).RotateVec(new Vector2(0f, Apron / 2f));
                layerShader.SetParameter("origin", new Vector2(-SpriteMargin) - feltShift);
            }

            var pull = aiming ? table.AimPower : -1f;
            ApplyShader(display, layerShader, display.Balls, table.AimDirection, pull, 0f);
        }
    }

    /// <summary>
    /// Whether the table is seen upside down: it faces away from its default on screen, so the window turns its balls
    /// and cue half a turn to match. A table seen sideways, or a one-piece decor table, keeps the window unturned.
    /// </summary>
    public bool IsSeenUpsideDown(EntityUid uid)
    {
        if (_displays.TryGetValue(uid, out var display)
            && display.Decor
            && !(TryComp(uid, out WGBilliardsTableComponent? table) && table.MultiTile))
        {
            return false;
        }

        return (_transform.GetWorldRotation(uid) + _eye.CurrentEye.Rotation).GetCardinalDir() == Direction.North;
    }

    public bool TryGetBalls(EntityUid uid, [NotNullWhen(true)] out Vector2[]? balls)
    {
        balls = _displays.GetValueOrDefault(uid)?.Balls;
        return balls != null;
    }

    /// <summary>
    /// Sets a shader to draw a table's balls and cue at the given places. With <paramref name="upsideDown"/> those are
    /// already half a turn round, and each ball's spin is turned to match.
    /// </summary>
    public bool TryApplyShader(EntityUid uid,
        ShaderInstance shader,
        Vector2[] balls,
        Vector2 direction,
        float pull,
        float guide,
        bool upsideDown)
    {
        if (!_displays.TryGetValue(uid, out var display))
            return false;

        ApplyShader(display, shader, balls, direction, pull, guide);
        if (!upsideDown)
            return true;

        for (var ball = 0; ball < BilliardsSimulation.BallCount; ball++)
        {
            var spin = HalfTurn * display.Spins[ball];
            display.TurnedSpinAxis[ball] = new Vector2(spin.X, spin.Y);
            display.TurnedSpinTurn[ball] = new Vector2(spin.Z, spin.W);
        }

        shader.SetParameter("spinAxis", display.TurnedSpinAxis);
        shader.SetParameter("spinTurn", display.TurnedSpinTurn);
        return true;
    }

    protected override void UpdateUi(Entity<WGBilliardsTableComponent> ent)
    {
        if (UserInterface.TryGetOpenUi(ent.Owner, WGBilliardsUiKey.Key, out var bui))
            bui.Update();
    }

    private static void ApplyShader(Display display,
        ShaderInstance shader,
        Vector2[] balls,
        Vector2 direction,
        float pull,
        float guide)
    {
        shader.SetParameter("balls", balls);
        shader.SetParameter("spinAxis", display.SpinAxis);
        shader.SetParameter("spinTurn", display.SpinTurn);
        shader.SetParameter("cueDirection", direction);
        shader.SetParameter("cuePull", pull);
        shader.SetParameter("guideLength", guide);
    }

    /// <summary>
    /// Fits the balls layer of a table without its own balls art over its felt. On a multi-piece table that is the felt
    /// of every piece, drawn from the piece holding the game; the others hide theirs.
    /// </summary>
    private void UpdateFelt(Entity<WGBilliardsTableComponent, SpriteComponent> ent,
        Display display,
        ShaderInstance shader,
        float frameTime)
    {
        display.FootprintCheck -= frameTime;
        if (display.FootprintCheck > 0f)
            return;

        display.FootprintCheck = FootprintCheckSeconds;
        var (uid, table, sprite) = ent;

        var felt = table.Felt;
        if (table.FeltInsetMin is { } insetMin)
        {
            felt = TryGetFootprint((uid, table), out var bounds) ? Inset(bounds, insetMin, table.FeltInsetMax) : null;
        }

        if (Nullable.Equals(felt, display.Felt))
            return;

        display.Felt = felt;
        display.Changed = true;
        _sprite.LayerSetVisible((uid, sprite), display.Layer, felt != null);
        if (table.MultiTile)
            sprite.RenderOrder = felt != null ? RootRenderOrder : 0;

        if (felt is not { } box)
            return;

        // Table units to tiles, along the layer before it is turned upright.
        var size = table.FeltUpright ? new Vector2(box.Height, box.Width) : box.Size;
        var tilesPerUnit = size / Felt;
        _sprite.LayerSetScale((uid, sprite), display.Layer, SpriteExtent * tilesPerUnit / CanvasTiles);
        _sprite.LayerSetRotation((uid, sprite), display.Layer, table.FeltUpright ? Angle.FromDegrees(90) : Angle.Zero);
        _sprite.LayerSetOffset((uid, sprite), display.Layer, box.Center);
        shader.SetParameter("origin", new Vector2(-SpriteMargin));
    }

    /// <summary>
    /// The felt inside a multi-piece table's rails. Along an axis too short for both rails, as on a table one tile
    /// high, it keeps the whole span.
    /// </summary>
    private static Box2 Inset(Box2 bounds, Vector2 min, Vector2 max)
    {
        var bottomLeft = bounds.BottomLeft + min;
        var topRight = bounds.TopRight - max;
        if (topRight.X <= bottomLeft.X)
            (bottomLeft.X, topRight.X) = (bounds.Left, bounds.Right);

        if (topRight.Y <= bottomLeft.Y)
            (bottomLeft.Y, topRight.Y) = (bounds.Bottom, bounds.Top);

        return new Box2(bottomLeft, topRight);
    }

    private static void Roll(Display display, int ball, Vector2 travel)
    {
        var distance = travel.Length();
        if (distance <= 0f)
            return;

        var axis = new Vector3(-travel.Y, travel.X, 0f) / distance;
        var turn = Quaternion.CreateFromAxisAngle(axis, distance / BilliardsSimulation.BallRadius);
        var spin = Quaternion.Normalize(turn * display.Spins[ball]);

        display.Spins[ball] = spin;
        display.SpinAxis[ball] = new Vector2(spin.X, spin.Y);
        display.SpinTurn[ball] = new Vector2(spin.Z, spin.W);
    }

    private void OnShutdown(Entity<WGBilliardsTableComponent> ent, ref ComponentShutdown args)
    {
        _rolling.Remove(ent);
        if (!_displays.Remove(ent, out var display) || display.Shader is not { } shader)
            return;

        // The sprite can outlive the table component; its layer mustn't keep a disposed shader.
        if (TryComp(ent, out SpriteComponent? sprite) && _sprite.LayerExists((ent, sprite), display.Layer))
            sprite.LayerSetShader(display.Layer, (ShaderInstance?) null);

        shader.Dispose();
    }

    private void OnState(Entity<WGBilliardsTableComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (_displays.TryGetValue(ent, out var display))
            display.Changed = true;

        var settled = false;
        if (ent.Comp.ShotEnd != null)
            _rolling.Add(ent);
        else
            settled = _rolling.Remove(ent);

        UpdateUi(ent);

        if (settled)
            AnnounceTurn(ent);
    }

    private void AnnounceTurn(Entity<WGBilliardsTableComponent> ent)
    {
        var table = ent.Comp;
        UserInterface.TryGetOpenUi<BilliardsBoundUserInterface>(ent.Owner, WGBilliardsUiKey.Key, out var bui);

        if (table.Mode == BilliardsMode.Freeplay)
        {
            if (table.BallInHand)
                bui?.ShowTurnCallout(true);

            return;
        }

        if (_player.LocalEntity is not { } user
            || table.Finished
            || table.Turn >= table.Players.Count
            || table.Players[table.Turn].Entity != GetNetEntity(user)
            || (table.Players.Count == 1 && !table.BallInHand))
        {
            return;
        }

        if (bui != null)
            bui.ShowTurnCallout(table.BallInHand);
        else
            Popup.PopupEntity(Loc.GetString("wg-billiards-popup-your-turn"), user, user, PopupType.Large);
    }

    private void Animate(Entity<WGBilliardsTableComponent> ent, Display display, float frameTime)
    {
        var table = ent.Comp;
        if (table.Balls.Count != BilliardsSimulation.BallCount)
        {
            Array.Fill(display.Balls, Hidden);
            return;
        }

        if (table.ShotEnd == null)
        {
            display.Simulation = null;
            display.Shots = table.Shots;

            for (var ball = 0; ball < BilliardsSimulation.BallCount; ball++)
            {
                display.Balls[ball] = table.Balls[ball].Pocketed ? Hidden : table.Balls[ball].Position;
            }

            return;
        }

        // Rebuilt for a new shot, and for a corrected one: a predicted Freeplay shot can lose to another player's with
        // the same number.
        if (display.Simulation is not { } simulation
            || display.Shots != table.Shots
            || display.ShotVelocity != table.ShotVelocity
            || display.JoltCount != table.Jolts.Count
            || display.ShotStart != table.ShotStart)
        {
            simulation = new BilliardsSimulation(table.Balls, table.ShotVelocity, table.Jolts);
            display.Simulation = simulation;
            display.Shots = table.Shots;
            display.ShotVelocity = table.ShotVelocity;
            display.JoltCount = table.Jolts.Count;
            display.ShotStart = table.ShotStart;
            display.Contacts = 0;
            display.NextContactSound = 0f;
            display.Elapsed = table.ShotStart is { } start
                ? MathF.Max(0f, (float) (Timing.CurTime - start).TotalSeconds)
                : 0f;
        }

        display.Elapsed += frameTime;
        simulation.AdvanceTo(display.Elapsed);

        for (var ball = 0; ball < BilliardsSimulation.BallCount; ball++)
        {
            if (simulation.Pocketed[ball])
            {
                display.Balls[ball] = Hidden;
                continue;
            }

            if (display.Balls[ball] != Hidden)
                Roll(display, ball, simulation.Positions[ball] - display.Balls[ball]);

            display.Balls[ball] = simulation.Positions[ball];
        }

        if (simulation.Contacts == display.Contacts)
            return;

        display.Contacts = simulation.Contacts;
        if (display.Elapsed < display.NextContactSound)
            return;

        display.NextContactSound = display.Elapsed + ContactSoundInterval;
        _audio.PlayEntity(table.ContactSound, Filter.Local(), ent, false, ContactAudio);
    }

    /// <summary>One table's replayed balls and their spin, and the shader that draws them on its sprite, if it has one.</summary>
    private sealed class Display
    {
        public readonly Vector2[] Balls = new Vector2[BilliardsSimulation.BallCount];
        public readonly Quaternion[] Spins = new Quaternion[BilliardsSimulation.BallCount];
        public readonly Vector2[] SpinAxis = new Vector2[BilliardsSimulation.BallCount];
        public readonly Vector2[] SpinTurn = new Vector2[BilliardsSimulation.BallCount];

        /// <summary>The spins half a turn round, for a window showing the table upside down.</summary>
        public readonly Vector2[] TurnedSpinAxis = new Vector2[BilliardsSimulation.BallCount];
        public readonly Vector2[] TurnedSpinTurn = new Vector2[BilliardsSimulation.BallCount];

        public ShaderInstance? Shader;
        public int Layer;

        /// <summary>The table has no balls art of its own, so its balls layer is fitted to <see cref="Felt"/>.</summary>
        public bool Decor;

        public Box2? Felt;
        public float FootprintCheck;
        public BilliardsSimulation? Simulation;

        /// <summary>The shot <see cref="Simulation"/> replays, to rebuild it if the server corrects it.</summary>
        public Vector2 ShotVelocity;

        public int JoltCount;
        public TimeSpan? ShotStart;
        public bool Changed = true;
        public bool WasAiming;
        public Direction Facing = Direction.Invalid;
        public int Shots;
        public int Contacts;
        public float Elapsed;
        public float NextContactSound;

        public Display(int shots)
        {
            Shots = shots;
            Array.Fill(Spins, Quaternion.Identity);
            Array.Fill(SpinTurn, Vector2.UnitY);
        }
    }
}
