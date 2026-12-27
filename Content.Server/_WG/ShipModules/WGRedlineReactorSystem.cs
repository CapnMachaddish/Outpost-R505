using System.Numerics;
using Content.Server._Crescent.ShipShields;
using Content.Server._Mono.FireControl;
using Content.Server._WG.ShipShields;
using Content.Server.Administration.Logs;
using Content.Server.Explosion.EntitySystems;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._WG.ShipModules;
using Content.Shared.Database;
using Content.Shared.Popups;
using Content.Shared.Tiles;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.ShipModules;

/// <summary>
/// Runs the redline reactor: engines that heat the ship, parts that cut out as it runs hot, and at full heat a
/// countdown nothing stops, then blasts that gut the hull. Near a protected grid the reactor shuts down instead.
/// </summary>
public sealed partial class WGRedlineReactorSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ExplosionSystem _explosion = default!;
    [Dependency] private ShipShieldsSystem _shields = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ShuttleSystem _shuttle = default!;
    [Dependency] private WGShipBurnoutSystem _burnout = default!;
    [Dependency] private WGShipModuleSystem _modules = default!;
    [Dependency] private WGShipPartFaultSystem _faults = default!;

    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(0.5);

    /// <summary>How far below the fault mark the heat has to fall before the warning sounds again.</summary>
    private const float WarningReset = 0.1f;

    /// <summary>Longest wait between two of a wreck's blasts, in seconds.</summary>
    private const float BlastGap = 0.35f;

    private readonly List<EntityUid> _parts = new();
    private readonly List<Vector2i> _tiles = new();
    private readonly HashSet<EntityUid> _docked = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGShipModuleActivatedEvent>(OnActivated);
        SubscribeLocalEvent<WGShipModuleDeactivatedEvent>(OnDeactivated);
        SubscribeLocalEvent<WGShipModuleGaugeEvent>(OnGauge);
        SubscribeLocalEvent<WGShipHeatFullEvent>(OnHeatFull);
    }

    private void OnActivated(ref WGShipModuleActivatedEvent args)
    {
        if (args.Module.Effect is not WGRedlineReactorEffect redline)
            return;

        var reactor = EnsureComp<WGRedlineReactorComponent>(args.Grid);
        reactor.Effect = redline;
        reactor.Module = args.Module.ID;
    }

    private void OnDeactivated(ref WGShipModuleDeactivatedEvent args)
    {
        if (args.Module.Effect is not WGRedlineReactorEffect)
            return;

        RemComp<WGRedlineReactorComponent>(args.Grid);
        RemComp<WGShipReactorCriticalComponent>(args.Grid);
    }

    /// <summary>The module's key reads the ship's heat.</summary>
    private void OnGauge(ref WGShipModuleGaugeEvent args)
    {
        if (args.Module.Effect is WGRedlineReactorEffect)
            args.Gauge = HeatShare(args.Grid);
    }

    /// <summary>Notes a full ship; the reactor goes critical on the next tick, outside the heat code.</summary>
    private void OnHeatFull(ref WGShipHeatFullEvent args)
    {
        if (TryComp<WGRedlineReactorComponent>(args.Grid, out var reactor))
            reactor.Full = true;
    }

    private float HeatShare(EntityUid grid)
    {
        var (heat, capacity) = _shields.GetWolfgateShipHeat(grid);
        return capacity > 0f ? Math.Clamp(heat / capacity, 0f, 1f) : 0f;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var blasts = EntityQueryEnumerator<WGReactorBlastsComponent>();
        while (blasts.MoveNext(out var grid, out var wreck))
        {
            UpdateBlasts(grid, wreck, now);
        }

        var reactors = EntityQueryEnumerator<WGRedlineReactorComponent>();
        while (reactors.MoveNext(out var grid, out var reactor))
        {
            if (reactor.MeltdownAt is { } meltdown)
                UpdateCritical(grid, reactor, meltdown, now);
            else if (reactor.Full)
                GoCritical(grid, reactor, now);
            else if (now >= reactor.NextCheck)
                UpdateHeat(grid, reactor, now);
        }
    }

    /// <summary>Heats the ship by its engines, warns the crew at the fault mark and cuts parts out past it.</summary>
    private void UpdateHeat(EntityUid grid, WGRedlineReactorComponent reactor, TimeSpan now)
    {
        reactor.NextCheck = now + CheckInterval;
        var effect = reactor.Effect;
        var seconds = (float) CheckInterval.TotalSeconds;
        if (TryComp<ShuttleComponent>(grid, out var shuttle) && shuttle.ThrustDirections != DirectionFlag.None)
        {
            _shields.AddWolfgateShipHeat(grid, _shields.GetWolfgateShipHeat(grid).Capacity * effect.ThrustHeat * seconds,
                Math.Clamp(effect.ThrustHeatLimit, 0f, 0.99f));
        }

        var heat = HeatShare(grid);
        if (heat < effect.FaultHeat)
        {
            if (heat < effect.FaultHeat - WarningReset)
                reactor.Warned = false;
            return;
        }

        if (!reactor.Warned)
        {
            reactor.Warned = true;
            _audio.PlayGlobal(effect.WarningSound, _modules.Crew(grid, null), true);
            Announce(grid, Loc.GetString("wg-ship-module-redline-warning"), PopupType.MediumCaution);
        }

        var over = (heat - effect.FaultHeat) / MathF.Max(1f - effect.FaultHeat, 0.01f);
        if (_random.Prob(Math.Clamp(effect.FaultChance * over * seconds, 0f, 1f)) && PickPart(grid) is { } part)
            _faults.Fault(part, effect.FaultTime);
    }

    /// <summary>A random gun or thruster bolted to a ship that still works.</summary>
    private EntityUid? PickPart(EntityUid grid)
    {
        _parts.Clear();
        var guns = EntityQueryEnumerator<FireControllableComponent, TransformComponent>();
        while (guns.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid == grid && xform.Anchored && !HasComp<WGShipPartFaultComponent>(uid))
                _parts.Add(uid);
        }

        var thrusters = EntityQueryEnumerator<ThrusterComponent, TransformComponent>();
        while (thrusters.MoveNext(out var uid, out var thruster, out var xform))
        {
            if (xform.GridUid == grid && thruster.IsOn && !HasComp<WGShipPartFaultComponent>(uid))
                _parts.Add(uid);
        }

        return _parts.Count == 0 ? null : _random.Pick(_parts);
    }

    private void GoCritical(EntityUid grid, WGRedlineReactorComponent reactor, TimeSpan now)
    {
        reactor.Full = false;
        if (NearProtected(grid, reactor.Effect.SafeRange))
        {
            Scram(grid, reactor);
            return;
        }

        reactor.MeltdownAt = now + reactor.Effect.MeltdownTime;
        reactor.Announced = -1;
        EnsureComp<WGShipReactorCriticalComponent>(grid);
        _audio.PlayGlobal(reactor.Effect.CriticalSound, _modules.Crew(grid, null), true);
        _adminLog.Add(LogType.Explosion, LogImpact.High, $"Redline reactor of {ToPrettyString(grid):grid} went critical");
    }

    /// <summary>Counts the seconds down aboard, then blows the ship up.</summary>
    private void UpdateCritical(EntityUid grid, WGRedlineReactorComponent reactor, TimeSpan meltdown, TimeSpan now)
    {
        var left = (int) Math.Ceiling((meltdown - now).TotalSeconds);
        if (left > 0)
        {
            if (left != reactor.Announced)
            {
                reactor.Announced = left;
                Announce(grid, Loc.GetString("wg-ship-module-redline-critical", ("seconds", left)), PopupType.LargeCaution);
            }

            return;
        }

        // The ship may have drifted up to a station since the countdown started.
        if (NearProtected(grid, reactor.Effect.SafeRange))
            Scram(grid, reactor);
        else
            Detonate(grid, reactor, now);
    }

    /// <summary>Shuts the reactor down instead of blowing it: the heat goes, and so does everything it powers for a while.</summary>
    private void Scram(EntityUid grid, WGRedlineReactorComponent reactor)
    {
        reactor.MeltdownAt = null;
        reactor.Full = false;
        RemComp<WGShipReactorCriticalComponent>(grid);
        _shields.ClearWolfgateShipHeat(grid);
        _burnout.Start(grid, reactor.Effect.ScramTime, reactor.Effect.Scram);
        Announce(grid, Loc.GetString("wg-ship-module-redline-scram"), PopupType.LargeCaution);
    }

    /// <summary>Whether a ship is docked to a protected grid, or has one on its map within range of its hull.</summary>
    private bool NearProtected(EntityUid grid, float range)
    {
        _docked.Clear();
        _shuttle.GetAllDockedShuttlesIgnoringFTLLock(grid, _docked);
        foreach (var docked in _docked)
        {
            if (docked != grid && HasComp<ProtectedGridComponent>(docked))
                return true;
        }

        if (!TryComp<MapGridComponent>(grid, out var hull))
            return false;

        var map = Transform(grid).MapID;
        var reach = _transform.GetWorldMatrix(grid).TransformBox(hull.LocalAABB).Enlarged(range);
        var query = EntityQueryEnumerator<ProtectedGridComponent, MapGridComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var other, out var xform))
        {
            if (uid != grid && xform.MapID == map
                && reach.Intersects(_transform.GetWorldMatrix(xform).TransformBox(other.LocalAABB)))
                return true;
        }

        return false;
    }

    /// <summary>Sets the blasts off through the hull, a bigger ship more of them, and uses the module up.</summary>
    private void Detonate(EntityUid grid, WGRedlineReactorComponent reactor, TimeSpan now)
    {
        var effect = reactor.Effect;
        var module = reactor.Module;
        _tiles.Clear();
        if (TryComp<MapGridComponent>(grid, out var hull))
        {
            var tiles = _map.GetAllTiles(grid, hull);
            while (tiles.MoveNext(out var tile))
            {
                _tiles.Add(tile.Value.GridIndices);
            }
        }

        var wreck = EnsureComp<WGReactorBlastsComponent>(grid);
        wreck.Effect = effect;
        var wanted = Math.Clamp(_tiles.Count / Math.Max(effect.TilesPerBlast, 1), 1, Math.Max(effect.MaxBlasts, 1));
        _random.Shuffle(_tiles);
        CentreFirst(_tiles);
        var at = now;
        foreach (var tile in _tiles)
        {
            if (wreck.Blasts.Count >= wanted)
                break;

            if (TooClose(tile, wreck.Blasts, effect.BlastSpacing))
                continue;

            wreck.Blasts.Add((tile, at));
            at += TimeSpan.FromSeconds(_random.NextFloat(0.1f, BlastGap));
        }

        _adminLog.Add(LogType.Explosion, LogImpact.Extreme,
            $"Redline reactor of {ToPrettyString(grid):grid} blew up in {wreck.Blasts.Count} blasts");

        // The reactor is gone, and with it the module.
        if (_modules.FittedSlot(grid, module) is { } slot)
            _modules.Unfit(grid, slot);
        else
            RemComp<WGRedlineReactorComponent>(grid);
        RemComp<WGShipReactorCriticalComponent>(grid);
    }

    /// <summary>Moves the tile nearest the hull's middle to the front, so even a small ship loses its heart.</summary>
    private static void CentreFirst(List<Vector2i> tiles)
    {
        if (tiles.Count == 0)
            return;

        var middle = Vector2.Zero;
        foreach (var tile in tiles)
        {
            middle += new Vector2(tile.X, tile.Y);
        }

        middle /= tiles.Count;
        var best = 0;
        var nearest = float.MaxValue;
        for (var i = 0; i < tiles.Count; i++)
        {
            var distance = (new Vector2(tiles[i].X, tiles[i].Y) - middle).LengthSquared();
            if (distance >= nearest)
                continue;

            nearest = distance;
            best = i;
        }

        (tiles[0], tiles[best]) = (tiles[best], tiles[0]);
    }

    private static bool TooClose(Vector2i tile, List<(Vector2i Tile, TimeSpan At)> blasts, float spacing)
    {
        foreach (var (other, _) in blasts)
        {
            if ((tile - other).LengthSquared < spacing * spacing)
                return true;
        }

        return false;
    }

    private void UpdateBlasts(EntityUid grid, WGReactorBlastsComponent wreck, TimeSpan now)
    {
        while (wreck.Blasts.Count > 0 && now >= wreck.Blasts[0].At)
        {
            var tile = wreck.Blasts[0].Tile;
            wreck.Blasts.RemoveAt(0);
            if (!TryComp<MapGridComponent>(grid, out var hull))
                continue;

            _explosion.QueueExplosion(_map.GridTileToLocal(grid, hull, tile), ExplosionSystem.DefaultExplosionPrototypeId,
                wreck.Effect.BlastIntensity, wreck.Effect.BlastSlope, wreck.Effect.BlastMaxIntensity, grid);
        }

        if (wreck.Blasts.Count == 0)
            RemCompDeferred<WGReactorBlastsComponent>(grid);
    }

    /// <summary>Tells everyone aboard.</summary>
    private void Announce(EntityUid grid, string message, PopupType type)
    {
        foreach (var session in _modules.Crew(grid, null).Recipients)
        {
            if (session.AttachedEntity is { } crew)
                _popup.PopupEntity(message, crew, crew, type);
        }
    }
}

/// <summary>A redline reactor running on a ship's grid.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGRedlineReactorComponent : Component
{
    [ViewVariables]
    public WGRedlineReactorEffect Effect = new();

    /// <summary>The module it came with, used up as it blows.</summary>
    [ViewVariables]
    public string Module = string.Empty;

    /// <summary>Whether the ship was heated past what it holds since the last tick.</summary>
    [ViewVariables]
    public bool Full;

    /// <summary>When the reactor blows, once critical.</summary>
    [ViewVariables]
    public TimeSpan? MeltdownAt;

    /// <summary>Seconds left when the crew was last told.</summary>
    [ViewVariables]
    public int Announced;

    /// <summary>Whether the crew was warned of the heat it runs at now.</summary>
    [ViewVariables]
    public bool Warned;

    [ViewVariables]
    public TimeSpan NextCheck;
}

/// <summary>The blasts still to go off through a ship whose reactor blew.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGReactorBlastsComponent : Component
{
    [ViewVariables]
    public WGRedlineReactorEffect Effect = new();

    /// <summary>Where and when each goes off, in order.</summary>
    [ViewVariables]
    public List<(Vector2i Tile, TimeSpan At)> Blasts = new();
}
