using System.Numerics;
using Content.Server._WG.Planets;
using Content.Server._WG.Planets.Flight;
using Content.Server.Shuttles.Components;
using Content.Shared._CE.ZLevels.Core.Components;
using Content.Shared._WG.PlanetMap;
using Content.Shared._WG.Planets;
using Content.Shared._WG.Planets.Flight;
using Content.Shared._WG.RMCCore.Animations;
using Content.Shared._WG.Xenonids.Construction;
using Content.Shared._WG.Xenonids.Construction.Events;
using Content.Shared._WG.Xenonids.Hive;
using Content.Shared.Damage;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Xenonids.Construction.AcidSpire;

/// <summary>Strikes surface and airborne engines outside the planet's protected landing zone.</summary>
public sealed partial class WGAcidSpireSystem : EntitySystem
{
    [Dependency] private SharedRMCAnimationSystem _animation = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private SharedXenoHiveSystem _hive = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGThrusterIndexSystem _index = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly ResPath Sprite = new("_WG/Xenonids/Structures/Xenos/acid_spire.rsi");
    private static readonly SpriteSpecifier.Rsi Attack = new(Sprite, "attack");
    private static readonly SpriteSpecifier.Rsi Idle = new(Sprite, "idle");
    private static readonly TimeSpan ScanInterval = TimeSpan.FromSeconds(0.5);

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<XenoConstructionComponent, WGXenoPlacementAttemptEvent>(OnPlacement);
    }

    /// <summary>Only the terrain grid itself can support a spire, even with a ship parked over it.</summary>
    private WGPlanetNetworkComponent? Surface(EntityUid grid)
    {
        if (TryComp<WGPlanetLayerComponent>(grid, out var layer) &&
            layer.Network is { } net &&
            TryComp<WGPlanetNetworkComponent>(GetEntity(net), out var planet) &&
            planet.GroundMap == grid)
            return planet;

        return null;
    }

    /// <summary>The landing ring itself is protected because a spire can hit at its exact maximum range.</summary>
    private static bool ReachesLandingZone(WGPlanetMapComponent map, Vector2 position, float range = 0f)
    {
        var radius = map.LandingRadius + range;
        return Vector2.DistanceSquared(position, map.Centre) <= radius * radius;
    }

    private void OnPlacement(Entity<XenoConstructionComponent> builder, ref WGXenoPlacementAttemptEvent args)
    {
        if (!args.Structure.TryComp(out WGAcidSpireComponent? spire, _factory))
            return;

        var position = _transform.ToMapCoordinates(args.Target);
        if (_transform.GetGrid(args.Target) is not { } grid ||
            Surface(grid) is not { } planet ||
            !TryComp<WGPlanetMapComponent>(planet.OrbitMap, out var map) ||
            map.LandingRadius <= 0 ||
            ReachesLandingZone(map, position.Position, spire.Range))
        {
            args.Failure = "wg-xeno-spire-landing";
            return;
        }

        var count = 0;
        var query = AllEntityQuery<WGAcidSpireComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (TerminatingOrDeleted(uid))
                continue;

            if (xform.GridUid == grid && Vector2.Distance(position.Position, _transform.GetWorldPosition(uid)) < spire.Separation)
            {
                args.Failure = "wg-xeno-spire-spacing";
                return;
            }

            if (_hive.FromSameHive(builder.Owner, uid) && ++count >= spire.HiveLimit)
            {
                args.Failure = "wg-xeno-spire-limit";
                return;
            }
        }
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGAcidSpireComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var spire, out var xform))
        {
            if (now < spire.NextCheck)
                continue;

            spire.NextCheck = now + ScanInterval;
            if (!xform.Anchored || xform.GridUid is not { } grid || Surface(grid) is not { } planet)
            {
                spire.Target = null;
                continue;
            }

            var position = _transform.GetWorldPosition(uid);
            if (spire.Target is not { } target || Engine(target, planet, position, spire.Range, out _) is not { } engine)
            {
                spire.Target = Acquire(planet, position, spire.Range);
                if (spire.Target is { } ship)
                {
                    Warn(ship);
                    if (spire.NextShot < now + spire.LockTime)
                        spire.NextShot = now + spire.LockTime;
                }

                continue;
            }

            if (now < spire.NextShot)
                continue;

            spire.NextShot = now + spire.Cooldown;
            _animation.Flick(uid, Attack, Idle);
            _audio.PlayPvs(spire.Sound, uid);
            _audio.PlayPvs(spire.Sound, engine);
            SpawnAttachedTo("XenoAcidExtinguishEffect", Transform(engine).Coordinates);
            _damageable.TryChangeDamage(engine, spire.Damage, origin: uid);
        }
    }

    /// <summary>Lock the ship with the closest in-range engine until it leaves or loses its engines.</summary>
    private EntityUid? Acquire(WGPlanetNetworkComponent planet, Vector2 position, float range)
    {
        EntityUid? best = null;
        var closest = float.PositiveInfinity;
        foreach (var grid in _index.Parents)
        {
            if (Engine(grid, planet, position, range, out var distance) == null || distance >= closest)
                continue;

            best = grid;
            closest = distance;
        }

        return best;
    }

    /// <summary>Measure in the planet's common XY frame, including temporary maps between flight layers.</summary>
    private EntityUid? Engine(EntityUid grid, WGPlanetNetworkComponent planet, Vector2 position, float range, out float closest)
    {
        closest = float.PositiveInfinity;
        if (TerminatingOrDeleted(grid) || !HasComp<ShuttleComponent>(grid) ||
            Transform(grid).MapUid is not { } map || _index.ThrustersOn(grid) is not { } engines)
            return null;

        var layer = TryComp<CEZTransitMapComponent>(map, out var transit) ? transit.LowerMap : map;
        if (layer is not { } level || level == planet.OrbitMap || !planet.Layers.Contains(level) ||
            !TryComp<WGPlanetMapComponent>(planet.OrbitMap, out var zone) || zone.LandingRadius <= 0)
            return null;

        EntityUid? best = null;
        var bestPriority = -1;
        var bestDistance = float.PositiveInfinity;
        foreach (var uid in engines)
        {
            if (TerminatingOrDeleted(uid) || !TryComp<ThrusterComponent>(uid, out var thruster) ||
                thruster.Type != ThrusterType.Linear || !Transform(uid).Anchored)
                continue;

            var enginePosition = _transform.GetWorldPosition(uid);
            var distance = Vector2.DistanceSquared(position, enginePosition);
            if (distance > range * range || ReachesLandingZone(zone, enginePosition))
                continue;

            closest = MathF.Min(closest, distance);
            var priority = (thruster.IsOn ? 2 : 0) + (HasComp<WGLandingThrusterComponent>(uid) ? 1 : 0);
            if (priority < bestPriority || priority == bestPriority && distance >= bestDistance)
                continue;

            best = uid;
            bestPriority = priority;
            bestDistance = distance;
        }

        return best;
    }

    private void Warn(EntityUid grid)
    {
        var consoles = EntityQueryEnumerator<ShuttleConsoleComponent, TransformComponent>();
        while (consoles.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid == grid)
                _popup.PopupEntity(Loc.GetString("wg-xeno-spire-lock"), uid, PopupType.LargeCaution);
        }
    }
}
