using System.Numerics;
using Content.Server._NF.Shuttles.Components;
using Content.Server._WG.Planets.Hop;
using Content.Server._WG.ShipPa;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Performance;
using Content.Shared._WG.Planets;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Server._WG.Planets;

/// <summary>Pulls adrift hulls in a planet's orbit range toward it and captures deep ones into orbit.</summary>
public sealed partial class WGGravityWellSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ShipPaSystem _pa = default!;
    [Dependency] private WGOrbitDecaySystem _decay = default!;
    [Dependency] private WGPlanetHopSystem _hop = default!;
    [Dependency] private WGLooseDebrisSystem _debris = default!;

    /// <summary>Pull at the rim of the well and at the capture line, in m/s².</summary>
    public const float RimAcceleration = 0.15f;
    public const float DeepAcceleration = 1f;

    /// <summary>Infall speed the well stops adding to, at the rim and at the capture line, in m/s.</summary>
    public const float RimInfall = 2f;
    public const float DeepInfall = 8f;

    /// <summary>Fraction of the orbit range inside which an adrift hull is captured onto the orbit layer.</summary>
    public const float CaptureFraction = 0.35f;

    /// <summary>How long a hull must be adrift before it is pulled, and before it can be captured.</summary>
    // Delays ride out brief thrust loss from a tripped breaker, brownout or FTL arrival.
    public static readonly TimeSpan PullDelay = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan CaptureDelay = TimeSpan.FromSeconds(30);

    /// <summary>Seconds between two looks at the same hull; each hull has its own tick of them.</summary>
    private const float SweepSeconds = 1f;

    /// <summary>A planet's well on its sector map.</summary>
    private readonly record struct Well(EntityUid Body, EntityUid Orbit, EntityUid Map, Vector2 Position, float Range);

    private readonly WGTickBuckets _due = new();
    private readonly List<Well> _wells = new();

    private readonly Dictionary<EntityUid, (EntityUid Body, EntityUid Orbit, float Range)> _pulled = new();

    private readonly Dictionary<EntityUid, TimeSpan> _adriftSince = new();

    // So the PA warns once per fall.
    private readonly HashSet<EntityUid> _warned = new();

    private readonly HashSet<EntityUid> _seen = new();
    private readonly List<EntityUid> _scratch = new();

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_cfg.GetCVar(PlanetCVars.PlanetNetworks))
        {
            Sweep();
        }
        else
        {
            _pulled.Clear();
            _warned.Clear();
            _adriftSince.Clear();
        }

        foreach (var (grid, well) in _pulled)
        {
            Pull(grid, well.Body, well.Range, frameTime);
        }
    }

    /// <summary>Judges this tick's share of the hulls against every planet's well.</summary>
    private void Sweep()
    {
        if (_due.Begin(_timing.CurTick, WGTickSpread.Period(_timing, SweepSeconds)))
            FillDue();

        if (_due.Due.Count == 0)
            return;

        CollectWells();

        foreach (var grid in _due.Due)
        {
            Judge(grid);
        }
    }

    /// <summary>Files every hull under its tick, and forgets the ones that are gone or asleep.</summary>
    private void FillDue()
    {
        _seen.Clear();
        var grids = EntityQueryEnumerator<ShuttleComponent, MapGridComponent>();

        while (grids.MoveNext(out var grid, out _, out _))
        {
            _due.Add(grid);
            _seen.Add(grid);
        }

        _scratch.Clear();

        foreach (var grid in _adriftSince.Keys)
        {
            if (!_seen.Contains(grid))
                _scratch.Add(grid);
        }

        foreach (var grid in _scratch)
        {
            Forget(grid);
        }
    }

    private void CollectWells()
    {
        _wells.Clear();
        var bodies = EntityQueryEnumerator<WGSectorPlanetComponent, TransformComponent>();

        while (bodies.MoveNext(out var body, out var sector, out var bodyXform))
        {
            if (sector.OrbitMap is not { } orbitNet
                || !TryGetEntity(orbitNet, out var orbitUid)
                || !TryComp<WGOrbitLayerComponent>(orbitUid, out var orbit)
                || bodyXform.MapUid is not { } sectorMap)
            {
                continue;
            }

            _wells.Add(new Well(body, orbitUid.Value, sectorMap, _transform.GetWorldPosition(bodyXform), orbit.Range));
        }
    }

    /// <summary>Pulls a hull that has been adrift in a well for long enough, and captures it once it is deep enough.</summary>
    private void Judge(EntityUid grid)
    {
        if (!TryFindWell(grid, out var well, out var distance))
        {
            Forget(grid);
            return;
        }

        var now = _timing.CurTime;

        if (!_adriftSince.TryGetValue(grid, out var since))
            _adriftSince[grid] = since = now;

        if (now < since + PullDelay)
            return;

        _pulled[grid] = (well.Body, well.Orbit, well.Range);

        if (_warned.Add(grid))
        {
            _pa.Announce(grid, Loc.GetString("wg-gravity-well-warning",
                ("ship", _pa.GetShipName(grid)),
                ("planet", Name(well.Body))));
        }

        if (distance <= well.Range * CaptureFraction
            && now >= since + CaptureDelay
            && TryCapture(grid, well.Body, well.Orbit))
        {
            _pulled.Remove(grid);
            _warned.Remove(grid);
        }
    }

    /// <summary>The nearest well an adrift hull is in range of; false for a hull that can hold itself or doesn't move.</summary>
    private bool TryFindWell(EntityUid grid, out Well well, out float distance)
    {
        well = default;
        distance = float.MaxValue;

        if (TerminatingOrDeleted(grid)
            || Paused(grid)
            || !HasComp<ShuttleComponent>(grid)
            || !TryComp<PhysicsComponent>(grid, out var physics)
            || physics.BodyType == BodyType.Static
            || !TryComp(grid, out TransformComponent? xform))
        {
            return false;
        }

        var found = false;
        var position = _transform.GetWorldPosition(xform);

        foreach (var candidate in _wells)
        {
            if (candidate.Map != xform.MapUid)
                continue;

            // Two wells overlapping: the nearer body wins.
            var away = (candidate.Position - position).Length();

            if (away > candidate.Range || away >= distance)
                continue;

            found = true;
            well = candidate;
            distance = away;
        }

        return found
               && !_hop.IsBusy(grid)
               && !HasComp<ForceAnchorComponent>(grid)
               && !_debris.IsDebris(grid)
               && !_decay.HasStationKeeping(grid);
    }

    private void Forget(EntityUid grid)
    {
        _pulled.Remove(grid);
        _adriftSince.Remove(grid);
        _warned.Remove(grid);
    }

    /// <summary>Moves a hull onto the orbit layer, inside the world's circle, via the console's hop.</summary>
    private bool TryCapture(EntityUid grid, EntityUid body, EntityUid orbit)
    {
        if (!TryComp<ShuttleComponent>(grid, out var shuttle))
            return false;

        return _hop.TryStart((grid, shuttle), orbit, _transform.GetWorldPosition(grid), body, true, out _);
    }

    /// <summary>Tops up infall speed toward the local limit for one frame.</summary>
    private void Pull(EntityUid grid, EntityUid body, float range, float frameTime)
    {
        if (TerminatingOrDeleted(grid) || TerminatingOrDeleted(body) || !TryComp<PhysicsComponent>(grid, out var physics))
            return;

        var offset = _transform.GetWorldPosition(body) - _transform.GetWorldPosition(grid);
        var distance = offset.Length();

        if (distance < 1f)
            return;

        var direction = offset / distance;
        var depth = 1f - Math.Clamp((distance - range * CaptureFraction) / (range * (1f - CaptureFraction)), 0f, 1f);
        var limit = MathHelper.Lerp(RimInfall, DeepInfall, depth);
        var infall = Vector2.Dot(physics.LinearVelocity, direction);

        if (infall >= limit)
            return;

        var delta = MathF.Min(MathHelper.Lerp(RimAcceleration, DeepAcceleration, depth) * frameTime, limit - infall);

        _physics.WakeBody(grid, body: physics);
        _physics.ApplyLinearImpulse(grid, direction * delta * physics.Mass, body: physics);
    }
}
