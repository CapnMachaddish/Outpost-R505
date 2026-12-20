using Content.Server._Mono.FireControl;
using Content.Server._WG.ColdStorage;
using Content.Server._WG.NpcCrew.Components;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.Shuttles.Components;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.NpcCrew.Systems;

/// <summary>
/// Decides when a ship is out of the fight, and by each crewed ship's own rule when its crew stop attacking it.
/// Every ship once asked about is watched from then on, so how often anyone asks makes no difference.
/// </summary>
public sealed partial class WGCrewShipStatusSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private WGGridStasisSystem _stasis = default!;
    [Dependency] private Content.Server.Shuttles.Systems.DockingSystem _docking = default!;

    [Dependency] private Content.Server._WG.Drones.WGDroneTargetSystem _droneTargets = default!;
    private readonly HashSet<EntityUid> _boarded = new();

    /// <summary>How long a condition must hold without a break before it counts.</summary>
    public static readonly TimeSpan DisabledDelay = TimeSpan.FromSeconds(10);

    /// <summary>A ship with less than this share of the most thrust it was seen with cannot manoeuvre.</summary>
    private const float CrippledThrust = 0.25f;

    /// <summary>A hull with less than this share of the most tiles it was seen with is a wreck: shot to pieces or split apart.</summary>
    private const float WreckedHull = 0.6f;

    private static readonly TimeSpan CacheTime = TimeSpan.FromSeconds(2);
    // A gap this long between readings means the spell was not watched continuously.
    private static readonly TimeSpan ReadingGap = TimeSpan.FromSeconds(5);

    /// <summary>How many times its disengage range a deterring crew still answers a ship that fires on it.</summary>
    public const float ShooterReach = 3f;

    /// <summary>How often the watched ships are read.</summary>
    private static readonly TimeSpan WatchInterval = TimeSpan.FromSeconds(1);

    private readonly Dictionary<EntityUid, (TimeSpan Until, Reading Reading)> _cache = new();
    private readonly Dictionary<EntityUid, float> _peakThrust = new();
    private readonly Dictionary<EntityUid, int> _peakTiles = new();
    private readonly HashSet<EntityUid> _armed = new();
    private readonly HashSet<EntityUid> _crewed = new();
    private readonly Dictionary<(EntityUid Grid, Condition Condition), (TimeSpan Since, TimeSpan Last)> _spells = new();
    private readonly Dictionary<EntityUid, (WGCrewDisengage Rule, float Range)> _policies = new();

    /// <summary>Starts part way through the second, off the tick other one-second systems run on.</summary>
    private TimeSpan _nextWatch = TimeSpan.FromSeconds(0.6);
    private readonly HashSet<EntityUid> _watch = new();
    private readonly HashSet<EntityUid> _armedNow = new();
    private readonly HashSet<EntityUid> _crewedNow = new();
    private readonly HashSet<EntityUid> _served = new();
    private readonly HashSet<EntityUid> _gunned = new();

    /// <summary>Grids with an unpowered ship weapon or gunnery server, and with an unpowered thruster, from the last survey.</summary>
    private readonly HashSet<EntityUid> _gunsDark = new();
    private readonly HashSet<EntityUid> _thrustDark = new();

    private enum Condition : byte { Abandoned, Disarmed, Crippled, Wrecked }

    /// <summary>One reading of a ship, with the power evidence taken at the same moment as the conditions it explains.</summary>
    private readonly record struct Reading(bool Abandoned, bool Disarmed, bool Crippled, bool Wrecked, bool GunsUnpowered, bool ThrustUnpowered);

    /// <summary>Sets when the crew of a ship stop attacking other ships.</summary>
    public void SetPolicy(EntityUid grid, WGCrewDisengage rule, float range)
    {
        _policies[grid] = (rule, range);
    }

    /// <summary>
    /// Whether the crew of <paramref name="grid"/> should leave <paramref name="target"/> alone under their rule.
    /// <paramref name="range"/> lets a deterring crew also give up on a ship that is far enough away; an Attack task
    /// passes false, because it starts out of range. A <paramref name="shooter"/> that is firing on the ship is
    /// answered from farther out, up to <see cref="ShooterReach"/> times the range, and not chased past that.
    /// </summary>
    public bool ShouldDisengage(EntityUid grid, EntityUid target, bool range = true, bool shooter = false)
    {
        var (rule, distance) = _policies.TryGetValue(grid, out var policy) ? policy : (WGCrewDisengage.Disable, 0f);
        var reading = Read(target);
        if (reading.Abandoned && !HasComp<WGCrewHuntedHullComponent>(target))
            return true;
        if (rule == WGCrewDisengage.Destroy)
            return false;
        if (reading.Disarmed || reading.Crippled || reading.Wrecked)
            return true;
        if (rule != WGCrewDisengage.Deter || !range && !shooter || TerminatingOrDeleted(grid) || TerminatingOrDeleted(target))
            return false;

        var here = _transform.GetMapCoordinates(grid);
        var there = _transform.GetMapCoordinates(target);
        var reach = range ? distance : distance * ShooterReach;
        return here.MapId != there.MapId || (here.Position - there.Position).LengthSquared() > reach * reach;
    }

    /// <summary>
    /// Whether a ship is out of the fight: for <see cref="DisabledDelay"/> without a break, everyone who was aboard
    /// is dead or gone, or it had ship weapons and none can be fired, or it has no weapon that can and under a
    /// quarter of its thrust, or under 60% of its hull is left. Each is judged against what the ship was seen with
    /// earlier, so stations, wrecks, asteroids and drones are never disabled for lacking what they never had.
    /// </summary>
    public bool IsDisabled(EntityUid grid)
    {
        // A simulated ship is whole until it is fought in earnest.
        if (HasComp<WGCrewVirtualShipComponent>(grid))
            return false;

        var reading = Read(grid);
        return reading.Abandoned || reading.Disarmed || reading.Crippled || reading.Wrecked;
    }

    /// <summary>
    /// Whether a ship is out of the fight only for want of power: its guns or thrust have gone dead for the whole
    /// delay while its hull is whole and its people are aboard, and each dead capability is explained by gear still
    /// aboard that takes power and has none: a ship weapon or gunnery server for the guns, a thruster for the thrust.
    /// Guns torn out or pulled apart by hand leave no such evidence and count as a kill. The evidence is part of the
    /// same reading as the conditions, so this and <see cref="IsDisabled"/> never disagree within a reading.
    /// </summary>
    public bool IsStarved(EntityUid grid)
    {
        if (HasComp<WGCrewVirtualShipComponent>(grid))
            return false;

        var reading = Read(grid);
        return (reading.Disarmed || reading.Crippled) && !reading.Wrecked && !reading.Abandoned
               && (!reading.Disarmed || reading.GunsUnpowered) && (!reading.Crippled || reading.ThrustUnpowered);
    }

    /// <summary>The share of the most tiles a hull was seen with that it still has; 1 for one never seen whole.</summary>
    public float HullShare(EntityUid grid)
    {
        if (TerminatingOrDeleted(grid) || !TryComp<MapGridComponent>(grid, out var hull))
            return 0f;

        // A first look starts the watch, so the peak is known from then on.
        Read(grid);
        var peak = _peakTiles.GetValueOrDefault(grid);
        return peak <= 0 ? 1f : Math.Clamp(_maps.GetFilledTileCount((grid, hull)) / (float) peak, 0f, 1f);
    }

    /// <summary>Ship weapons aboard that have power: a rough measure of how hard a ship hits.</summary>
    public int GunCount(EntityUid grid)
    {
        var count = 0;
        var weapons = EntityQueryEnumerator<FireControllableComponent, TransformComponent>();
        while (weapons.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid == grid && _power.IsPowered(uid))
                count++;
        }

        return count;
    }

    /// <summary>Whether any ship weapon aboard can be fired right now.</summary>
    public bool CanFire(EntityUid grid)
    {
        return !TerminatingOrDeleted(grid) && CanShoot(grid);
    }

    /// <summary>Whether a ship has no working thruster at all right now.</summary>
    public bool IsAdrift(EntityUid grid)
    {
        if (TerminatingOrDeleted(grid) || !TryComp<ShuttleComponent>(grid, out var shuttle))
            return false;

        foreach (var thrust in shuttle.LinearThrust)
        {
            if (thrust > 0f)
                return false;
        }

        return true;
    }

    private Reading Read(EntityUid grid)
    {
        var now = _timing.CurTime;

        // Its guns, thrusters and crew are paused, which reads as disarmed and abandoned: keep what was seen awake, or
        // intact if nothing was, so crews neither leave it as a prize nor fear it.
        if (_stasis.IsInStasis(grid))
            return _cache.TryGetValue(grid, out var kept) ? kept.Reading : default;

        if (_cache.TryGetValue(grid, out var cached) && now < cached.Until)
            return cached.Reading;

        // A ship asked about for the first time is read from one survey this tick: a fleet arriving had every one of its
        // hulls walk every weapon, thruster and crewman on the server four times over.
        Reading reading = default;
        if (!TerminatingOrDeleted(grid) && TryComp<ShuttleComponent>(grid, out var shuttle))
        {
            SurveyThisTick();
            reading = Measure(grid, shuttle, _armedNow.Contains(grid), _crewedNow.Contains(grid),
                _gunsDark.Contains(grid), _thrustDark.Contains(grid), now);
        }

        _cache[grid] = (now + CacheTime, reading);
        return reading;
    }

    private GameTick _surveyTick = GameTick.Zero;

    /// <summary>Takes the survey unless it was already taken this tick.</summary>
    private void SurveyThisTick()
    {
        if (_surveyTick == _timing.CurTick && _surveyTick != GameTick.Zero)
            return;

        Survey();
        _surveyTick = _timing.CurTick;
    }

    /// <summary>Takes a fresh reading of a ship from whether it can shoot and has anyone aboard right now.</summary>
    private Reading Measure(EntityUid grid, ShuttleComponent shuttle, bool armed, bool crewed, bool gunsDark, bool thrustDark, TimeSpan now)
    {
        var thrust = 0f;
        foreach (var direction in shuttle.LinearThrust)
        {
            thrust += direction;
        }

        var peak = _peakThrust.GetValueOrDefault(grid);
        if (thrust > peak)
            _peakThrust[grid] = peak = thrust;

        var tiles = TryComp<MapGridComponent>(grid, out var hull) ? _maps.GetFilledTileCount((grid, hull)) : 0;
        var peakTiles = _peakTiles.GetValueOrDefault(grid);
        if (tiles > peakTiles)
            _peakTiles[grid] = peakTiles = tiles;

        if (armed)
            _armed.Add(grid);

        if (crewed)
            _crewed.Add(grid);

        return new Reading(
            Sustained(grid, Condition.Abandoned, !crewed && _crewed.Contains(grid), now),
            Sustained(grid, Condition.Disarmed, !armed && _armed.Contains(grid), now),
            Sustained(grid, Condition.Crippled, !armed && peak > 0f && thrust < peak * CrippledThrust, now),
            Sustained(grid, Condition.Wrecked, peakTiles > 0 && tiles < peakTiles * WreckedHull, now),
            gunsDark,
            thrustDark);
    }

    /// <summary>Whether a condition has held, watched without a gap, for the whole delay.</summary>
    private bool Sustained(EntityUid grid, Condition condition, bool holds, TimeSpan now)
    {
        var key = (grid, condition);
        if (!holds)
        {
            _spells.Remove(key);
            return false;
        }

        var since = _spells.TryGetValue(key, out var spell) && now - spell.Last <= ReadingGap ? spell.Since : now;
        _spells[key] = (since, now);
        return now - since >= DisabledDelay;
    }

    /// <summary>
    /// Whether any ship weapon aboard can be fired: it is powered and registered with a gunnery server, or the ship
    /// has a living NPC gunner, who fires without one, or no gunnery server at all, as on a drone.
    /// </summary>
    private bool CanShoot(EntityUid grid)
    {
        bool? serverless = null;
        var weapons = EntityQueryEnumerator<FireControllableComponent, TransformComponent>();
        while (weapons.MoveNext(out var uid, out var weapon, out var xform))
        {
            if (xform.GridUid != grid || !_power.IsPowered(uid))
                continue;

            if (weapon.ControllingServer != null)
                return true;

            serverless ??= !HasServer(grid) || HasGunner(grid);
            if (serverless.Value)
                return true;
        }

        return false;
    }

    private bool HasServer(EntityUid grid)
    {
        var servers = EntityQueryEnumerator<FireControlServerComponent, TransformComponent>();
        while (servers.MoveNext(out _, out _, out var xform))
        {
            if (xform.GridUid == grid)
                return true;
        }

        return false;
    }

    private bool HasGunner(EntityUid grid)
    {
        var gunners = EntityQueryEnumerator<WGGunnerDutyComponent, WGCrewComponent, TransformComponent>();
        while (gunners.MoveNext(out var uid, out _, out var crew, out var xform))
        {
            if (xform.GridUid == grid && IsGunner(uid, crew))
                return true;
        }

        return false;
    }

    /// <summary>A living NPC on gunnery duty, who lays the guns without a gunnery server.</summary>
    private bool IsGunner(EntityUid uid, WGCrewComponent crew)
    {
        return crew.Duty == WGCrewDuties.Gunnery && _mobs.IsAlive(uid) && !HasComp<ActorComponent>(uid);
    }

    /// <summary>A ship whose people have stepped across a port to the ship alongside is not abandoned.</summary>
    private void AddDocked(EntityUid grid, HashSet<EntityUid> crewed)
    {
        foreach (var dock in _docking.GetDocks(grid))
        {
            if (dock.Comp.DockedWith is { } other && Transform(other).GridUid is { } alongside)
                crewed.Add(alongside);
        }
    }

    /// <summary>Once a second: reads every ship seen working, crewed or armed, and drops the entries of deleted grids.</summary>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _nextWatch)
            return;

        _nextWatch = now + WatchInterval;
        _watch.Clear();
        _watch.UnionWith(_peakThrust.Keys);
        _watch.UnionWith(_peakTiles.Keys);
        _watch.UnionWith(_armed);
        _watch.UnionWith(_crewed);
        SurveyThisTick();
        _droneTargets.ObserveCrew(_crewedNow);
        foreach (var grid in _watch)
        {
            if (TerminatingOrDeleted(grid))
            {
                Forget(grid);
                continue;
            }

            // The survey can't see a ship in stasis, so its last reading stands.
            if (_stasis.IsInStasis(grid))
                continue;

            if (TryComp<ShuttleComponent>(grid, out var shuttle))
                _cache[grid] = (now + CacheTime, Measure(grid, shuttle, _armedNow.Contains(grid), _crewedNow.Contains(grid),
                    _gunsDark.Contains(grid), _thrustDark.Contains(grid), now));
        }

        foreach (var grid in _cache.Keys)
        {
            if (TerminatingOrDeleted(grid))
                _cache.Remove(grid);
        }
        foreach (var grid in _policies.Keys)
        {
            if (TerminatingOrDeleted(grid))
                _policies.Remove(grid);
        }
    }

    /// <summary>
    /// Which grids can shoot, have anyone alive aboard or have unpowered guns or thrusters, in one pass over each
    /// kind instead of one per watched grid.
    /// </summary>
    private void Survey()
    {
        _served.Clear();
        _gunsDark.Clear();
        _thrustDark.Clear();
        var receivers = GetEntityQuery<ApcPowerReceiverComponent>();
        var servers = EntityQueryEnumerator<FireControlServerComponent, TransformComponent>();
        while (servers.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid is not { } grid)
                continue;
            _served.Add(grid);
            if (receivers.TryGetComponent(uid, out var receiver) && !receiver.Powered)
                _gunsDark.Add(grid);
        }

        var thrusters = EntityQueryEnumerator<ThrusterComponent, ApcPowerReceiverComponent, TransformComponent>();
        while (thrusters.MoveNext(out _, out _, out var receiver, out var xform))
        {
            if (xform.GridUid is { } grid && !receiver.Powered)
                _thrustDark.Add(grid);
        }

        _gunned.Clear();
        var gunners = EntityQueryEnumerator<WGGunnerDutyComponent, WGCrewComponent, TransformComponent>();
        while (gunners.MoveNext(out var uid, out _, out var crew, out var xform))
        {
            if (xform.GridUid is { } grid && IsGunner(uid, crew))
                _gunned.Add(grid);
        }

        _armedNow.Clear();
        var weapons = EntityQueryEnumerator<FireControllableComponent, TransformComponent>();
        while (weapons.MoveNext(out var uid, out var weapon, out var xform))
        {
            if (xform.GridUid is { } dark && receivers.TryGetComponent(uid, out var receiver) && !receiver.Powered)
                _gunsDark.Add(dark);

            if (xform.GridUid is { } grid && !_armedNow.Contains(grid) && _power.IsPowered(uid)
                && (weapon.ControllingServer != null || !_served.Contains(grid) || _gunned.Contains(grid)))
                _armedNow.Add(grid);
        }

        _crewedNow.Clear();
        var crews = EntityQueryEnumerator<WGCrewComponent, TransformComponent>();
        while (crews.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid is { } grid && _mobs.IsAlive(uid))
                _crewedNow.Add(grid);
        }

        var players = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (players.MoveNext(out var uid, out _, out var xform))
        {
            // A player's grid lends its crew to the ships docked to it even when an NPC already crews it.
            if (xform.GridUid is { } grid && _mobs.IsAlive(uid))
            {
                _crewedNow.Add(grid);
                _boarded.Add(grid);
            }
        }

        foreach (var grid in _boarded)
        {
            AddDocked(grid, _crewedNow);
        }
        _boarded.Clear();
    }

    private void Forget(EntityUid grid)
    {
        _cache.Remove(grid);
        _peakThrust.Remove(grid);
        _peakTiles.Remove(grid);
        _armed.Remove(grid);
        _crewed.Remove(grid);
        _spells.Remove((grid, Condition.Abandoned));
        _spells.Remove((grid, Condition.Disarmed));
        _spells.Remove((grid, Condition.Crippled));
        _spells.Remove((grid, Condition.Wrecked));
    }
}
