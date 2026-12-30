using System.Numerics;
using Content.Client._WG.WolfWeather;
using Content.Shared._WG.BattleFlags;
using Content.Shared._WG.WolfWeather;
using Content.Shared.Gravity;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Light.Components;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Client._WG.BattleFlags;

/// <summary>
/// Flies every raised battle flag in view: finds its staff, in a bearer's hands or planted, and moves its cloth with
/// the bearer's speed, gravity and the wind that reaches it.
/// </summary>
public sealed partial class WGBattleFlagClothSystem : EntitySystem
{
    /// <summary>Where a bearer holds the staff's foot, to their right and below their middle, in tiles.</summary>
    private static readonly Vector2 Grip = new(0.22f, -0.25f);

    /// <summary>Radians the staff leans for each tile per second its bearer moves sideways, and the most it leans.</summary>
    private const float LeanPerSpeed = 0.03f;

    private const float MaxLean = 0.16f;

    /// <summary>The draught that comes and goes in still air, in tiles per second.</summary>
    private const float Draught = 0.25f;

    /// <summary>A staff that moves further than this in a frame was teleported; its cloth is laid out afresh.</summary>
    private const float JumpDistance = 3f;

    private static readonly TimeSpan ExposureInterval = TimeSpan.FromSeconds(0.5);

    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WolfWeatherSystem _weather = default!;

    private readonly Dictionary<EntityUid, FlagCloth> _cloths = new();
    private readonly List<EntityUid> _gone = new();

    public override void Initialize()
    {
        base.Initialize();
        _overlays.AddOverlay(new WGBattleFlagOverlay(_cloths));
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay<WGBattleFlagOverlay>();
        _cloths.Clear();
        base.Shutdown();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (frameTime <= 0f)
            return;

        foreach (var cloth in _cloths.Values)
        {
            cloth.Seen = false;
        }

        // Flags stand upright on screen whichever way the eye is turned.
        var screenUp = (-_eye.CurrentEye.Rotation).RotateVec(Vector2.UnitY);
        var time = (float) (_timing.RealTime.TotalSeconds % 1000);

        var flags = EntityQueryEnumerator<WGBattleFlagComponent, TransformComponent>();
        while (flags.MoveNext(out var uid, out var flag, out var xform))
        {
            if (Carrier((uid, flag, xform)) is { } carrier)
                Fly(uid, flag, carrier.Owner, carrier.Held, screenUp, frameTime, time);
        }

        _gone.Clear();
        foreach (var (uid, cloth) in _cloths)
        {
            if (!cloth.Seen)
                _gone.Add(uid);
        }

        foreach (var uid in _gone)
        {
            _cloths.Remove(uid);
        }
    }

    /// <summary>What a raised flag's staff stands on: the body carrying it, or the flag itself once planted.</summary>
    private (EntityUid Owner, bool Held)? Carrier(Entity<WGBattleFlagComponent, TransformComponent> flag)
    {
        var parent = flag.Comp2.ParentUid;
        if (TryComp<HandsComponent>(parent, out var hands) && _hands.IsHolding((parent, hands), flag.Owner))
            return (parent, true);

        if (flag.Comp1.Planted && (parent == flag.Comp2.GridUid || parent == flag.Comp2.MapUid))
            return (flag.Owner, false);

        return null;
    }

    private void Fly(EntityUid uid, WGBattleFlagComponent flag, EntityUid carrier, bool held, Vector2 screenUp,
        float frameTime, float time)
    {
        var xform = Transform(carrier);
        if ((xform.GridUid ?? xform.MapUid) is not { } frame)
            return;

        if (!_cloths.TryGetValue(uid, out var cloth))
        {
            // A flag whose art is missing is not drawn, rather than failing every frame.
            if (!_resources.TryGetResource<TextureResource>(flag.Cloth, out var clothArt)
                || !_resources.TryGetResource<TextureResource>(flag.Pole, out var poleArt))
                return;

            cloth = new FlagCloth
            {
                ClothTexture = clothArt.Texture,
                PoleTexture = poleArt.Texture,
                Phase = uid.Id % 64,
            };
            _cloths[uid] = cloth;
        }

        cloth.Seen = true;
        cloth.ClothSize = flag.ClothSize;
        cloth.PoleSize = flag.PoleSize;
        cloth.MapId = xform.MapID;
        cloth.FrameMatrix = _transform.GetWorldMatrix(frame);

        var frameRotation = _transform.GetWorldRotation(frame);
        var world = _transform.GetWorldPosition(xform);
        var up = (-frameRotation).RotateVec(screenUp);
        var right = new Vector2(up.Y, -up.X);
        var foot = Vector2.Transform(world, _transform.GetInvWorldMatrix(frame));
        if (held)
            foot += right * Grip.X + up * Grip.Y;

        var moved = foot - cloth.Foot;
        var fresh = !cloth.Laid || cloth.Frame != frame || moved.LengthSquared() > JumpDistance * JumpDistance;
        cloth.Frame = frame;
        cloth.Foot = foot;
        cloth.Right = right;

        // The staff's head lags behind a moving bearer.
        var lean = fresh ? 0f : Math.Clamp(-Vector2.Dot(moved / frameTime, right) * LeanPerSpeed, -MaxLean, MaxLean);
        cloth.Lean = fresh ? 0f : cloth.Lean + (lean - cloth.Lean) * MathF.Min(1f, frameTime * 5f);
        var staff = up * MathF.Cos(cloth.Lean) + right * MathF.Sin(cloth.Lean);
        cloth.Head = foot + staff * flag.PoleSize.Y;

        if (fresh)
        {
            cloth.Lay(staff);
            cloth.NextExposureCheck = TimeSpan.Zero;
        }

        var weightless = _gravity.IsWeightless(carrier);
        // Adrift off any grid there is no air to drag the cloth; aboard, or on a planet, there is.
        var vacuum = weightless && xform.GridUid == null;
        var air = Vector2.Zero;
        if (!vacuum)
        {
            // Still air is never quite still: a draught that comes and goes keeps a hanging flag stirring.
            var draught = Draught * MathF.Sin(time * 0.7f + cloth.Phase);
            air = (-frameRotation).RotateVec(Wind(cloth, xform, world)) + right * draught;
        }

        cloth.Step(frameTime, staff, -up, air, weightless, vacuum, time);
    }

    /// <summary>The weather's wind at a flag, if weather reaches the tile it stands on.</summary>
    private Vector2 Wind(FlagCloth cloth, TransformComponent xform, Vector2 world)
    {
        if (!TryComp<WolfWeatherMapComponent>(xform.MapUid, out var weather) || weather.Wind == Vector2.Zero)
            return Vector2.Zero;

        var now = _timing.RealTime;
        if (now >= cloth.NextExposureCheck)
        {
            cloth.NextExposureCheck = now + ExposureInterval;
            cloth.Exposed = xform.GridUid is { } gridUid
                            && TryComp<MapGridComponent>(gridUid, out var grid)
                            && _weather.IsExposed((gridUid, grid, CompOrNull<RoofComponent>(gridUid)),
                                _map.GetTileRef(gridUid, grid, _map.WorldToTile(gridUid, grid, world)));
        }

        return cloth.Exposed ? weather.Wind : Vector2.Zero;
    }
}
