using System.Linq;
using System.Numerics;
using Content.Server._Mono.FireControl;
using Content.Server._Mono.Projectiles.TargetSeeking;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.ShipMissiles;
using Content.Shared._Mono.ShipGuns;
using Content.Shared._WG.NpcCrew;
using Content.Shared._WG.ShipShields;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Hitscan.Components;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;

namespace Content.Server._WG.NpcCrew.Systems;

/// <summary>
/// Point defence: while an enemy missile is headed for the ship, its light rapid-fire guns leave whatever they were
/// firing at and shoot the missile down. The other guns stay on the ship's target. A missile fired by the ship, its own
/// side, its formation or a friend is never a target, and neither is one whose launching ship isn't known.
/// </summary>
public sealed partial class WGGunnerDutySystem
{
    [Dependency] private FireControlSystem _fireControl = default!;

    /// <summary>How often missiles are looked for and guns shared out among them.</summary>
    private static readonly TimeSpan DefenceInterval = TimeSpan.FromSeconds(0.25);

    /// <summary>The slowest a gun may fire, in rounds a second, and the largest it may be, to be point defence.</summary>
    private const float DefenceFireRate = 4f;
    private const ShipGunClass DefenceClass = ShipGunClass.Medium;

    /// <summary>The guns put on one missile before the next is seen to, and the most missiles seen to at once.</summary>
    private const int GunsPerMissile = 3;
    private const int MaxMissiles = 8;

    /// <summary>The share of a gunner's laying error that is left at a missile's range.</summary>
    private const float DefenceError = 0.25f;

    /// <summary>A missile in flight: the ship that fired it, what its seeker is on, and where it was and was going when last looked at.</summary>
    private readonly record struct Inbound(EntityUid Missile, EntityUid Owner, EntityUid? Lock, MapId Map, Vector2 At, Vector2 Velocity);

    private readonly List<Inbound> _missiles = new();
    private TimeSpan _nextMissiles;

    /// <summary>The ships that fired the missiles in flight, kept from launch: the launcher may be gone before the missile lands.</summary>
    private readonly Dictionary<EntityUid, EntityUid> _launchers = new();

    /// <summary>Whether each launcher was last an enemy to a crew: what its missiles still are once it is gone.</summary>
    private readonly Dictionary<(EntityUid Grid, string Group, EntityUid Launcher), bool> _launcherSides = new();

    /// <summary>Per ship: its point defence guns, shared out among the missiles headed for it.</summary>
    private readonly Dictionary<EntityUid, (TimeSpan Next, List<(EntityUid Missile, List<EntityUid> Guns)> Groups)> _defences = new();

    /// <summary>Ships whose defence has been seen to this tick, and guns that are on a missile.</summary>
    private readonly HashSet<EntityUid> _defended = new();
    private readonly HashSet<EntityUid> _onMissiles = new();

    /// <summary>Lists the missiles in flight and who fired them, a few times a second.</summary>
    private void WatchMissiles(TimeSpan now)
    {
        if (now < _nextMissiles)
            return;

        _nextMissiles = now + DefenceInterval;
        _missiles.Clear();
        var query = EntityQueryEnumerator<WGShipMissileComponent, ProjectileComponent, PhysicsComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var projectile, out var body, out var xform))
        {
            if (xform.GridUid != null || xform.MapUid == null || TerminatingOrDeleted(uid))
                continue;

            if (!_launchers.TryGetValue(uid, out var launcher))
            {
                if ((GridOf(projectile.Weapon) ?? GridOf(projectile.Shooter)) is not { } from)
                    continue;

                _launchers[uid] = launcher = from;
            }

            _missiles.Add(new Inbound(uid, launcher, CompOrNull<TargetSeekingComponent>(uid)?.CurrentTarget, xform.MapID,
                _transform.GetWorldPosition(xform), body.LinearVelocity));
        }

        if (_launchers.Count > _missiles.Count)
        {
            foreach (var gone in _launchers.Keys.Where(missile => TerminatingOrDeleted(missile)).ToArray())
                _launchers.Remove(gone);
        }

        if (_launcherSides.Count > 0)
        {
            var flying = _launchers.Values.ToHashSet();
            foreach (var gone in _launcherSides.Keys.Where(key => !flying.Contains(key.Launcher) || TerminatingOrDeleted(key.Grid)).ToArray())
                _launcherSides.Remove(gone);
        }

        foreach (var gone in _defences.Keys.Where(ship => TerminatingOrDeleted(ship)).ToArray())
            _defences.Remove(gone);
    }

    private EntityUid? GridOf(EntityUid? entity)
    {
        return entity is { } uid && !TerminatingOrDeleted(uid) ? Transform(uid).GridUid : null;
    }

    /// <summary>
    /// Whether a missile fired by a ship is an enemy's to a crew: not its own, its side's, its formation's or a friend's.
    /// A launcher that is gone stays what the crew last took it for, and no enemy if they never knew it.
    /// </summary>
    public bool EnemyMissile(EntityUid gunner, EntityUid grid, string group, EntityUid launcher)
    {
        var key = (grid, group, launcher);
        if (TerminatingOrDeleted(launcher))
            return _launcherSides.GetValueOrDefault(key);

        return _launcherSides[key] = EnemyLauncher(gunner, grid, group, launcher);
    }

    private bool EnemyLauncher(EntityUid gunner, EntityUid grid, string group, EntityUid launcher)
    {
        if (launcher == grid || _spared.HoldsFireOn(grid, launcher))
            return false;

        // A ship of its own side that has turned on it is an enemy all the same.
        if (Hostile(grid, group, launcher))
            return true;

        return !_alerts.IsFriendly(grid, launcher) && !_spared.Spared(grid, launcher) && !_factions.IsEntityFriendly(gunner, launcher);
    }

    /// <summary>The enemy missiles headed for a ship, the soonest to arrive first.</summary>
    public List<EntityUid> InboundMissiles(EntityUid gunner, EntityUid grid, string group)
    {
        var threats = new List<(EntityUid Missile, float Time)>();
        if (_missiles.Count == 0 || !TryComp<MapGridComponent>(grid, out var hull))
            return new List<EntityUid>();

        var map = Transform(grid).MapID;
        var centre = Vector2.Transform(hull.LocalAABB.Center, _transform.GetWorldMatrix(grid));
        var radius = hull.LocalAABB.Size.Length() / 2f;
        var velocity = _physics.GetMapLinearVelocity(grid);
        var sides = new Dictionary<EntityUid, bool>();
        foreach (var missile in _missiles)
        {
            if (missile.Map != map || missile.Owner == grid || TerminatingOrDeleted(missile.Missile))
                continue;

            // Every launcher is judged, whatever its missile is headed for, while it is still there to be.
            if (!sides.TryGetValue(missile.Owner, out var enemy))
                sides[missile.Owner] = enemy = EnemyMissile(gunner, grid, group, missile.Owner);

            // One locked on another ship is that ship's to deal with.
            if (!enemy || missile.Lock is { } locked && locked != grid && !TerminatingOrDeleted(locked))
                continue;

            if (WGMissileThreat.Impact(missile.At - centre, missile.Velocity - velocity, radius, missile.Lock == grid) is { } time)
                threats.Add((missile.Missile, time));
        }

        threats.Sort((a, b) => a.Time.CompareTo(b.Time));
        return threats.Take(MaxMissiles).Select(threat => threat.Missile).ToList();
    }

    /// <summary>Puts a ship's point defence on the missiles headed for it. Guns taken for it are left out of the ship's other fire.</summary>
    private void Defend(EntityUid gunner, EntityUid grid, WGCrewComponent crew, WGGunnerDutyComponent duty, bool aimTurn, TimeSpan now)
    {
        if (!_defences.TryGetValue(grid, out var defence) || now >= defence.Next)
        {
            var threats = InboundMissiles(gunner, grid, crew.Group);
            defence = (now + DefenceInterval, threats.Count > 0 ? ShareOut(grid, threats) : new());
            _defences[grid] = defence;
        }

        if (defence.Groups.Count == 0)
            return;

        var skill = WGCrewSkills.Of(crew);
        var own = _physics.GetMapLinearVelocity(grid);
        foreach (var (missile, guns) in defence.Groups)
        {
            if (TerminatingOrDeleted(missile))
                continue;

            _onMissiles.UnionWith(guns);
            if (!aimTurn)
                continue;

            var at = _transform.GetMapCoordinates(missile).Offset(duty.AimError * DefenceError);
            var clear = ClearGuns(grid, crew.Group, guns, missile, at);
            if (clear.Count > 0)
                _targeting.FireWeapons(grid, clear, at, own, _physics.GetMapLinearVelocity(missile) * skill.Leading, gunner);
        }
    }

    /// <summary>Gives each point defence gun the most pressing missile it can reach past its own hull that has too few guns on it.</summary>
    private List<(EntityUid Missile, List<EntityUid> Guns)> ShareOut(EntityUid grid, List<EntityUid> threats)
    {
        var groups = threats.Select(missile => (Missile: missile, Guns: new List<EntityUid>())).ToList();
        var mounted = EntityQueryEnumerator<FireControllableComponent, GunComponent, TransformComponent>();
        while (mounted.MoveNext(out var uid, out _, out var gun, out var xform))
        {
            if (xform.GridUid != grid || !xform.Anchored || DefenceReach((uid, gun)) is not { } reach)
                continue;

            var from = _transform.GetWorldPosition(xform);
            foreach (var (missile, guns) in groups.OrderBy(group => group.Guns.Count >= GunsPerMissile))
            {
                var to = _transform.GetWorldPosition(missile);
                if ((to - from).LengthSquared() > reach * reach || !_fireControl.WgClearShot(uid, from, to, xform.MapID))
                    continue;

                guns.Add(uid);
                break;
            }
        }

        groups.RemoveAll(group => group.Guns.Count == 0);
        return groups;
    }

    /// <summary>How far a gun reaches as point defence, or null when it is none: too slow, too large, empty or a launcher.</summary>
    private float? DefenceReach(Entity<GunComponent> gun)
    {
        if (gun.Comp.FireRateModified < DefenceFireRate || !TryComp<ShipGunClassComponent>(gun, out var size) || size.Class > DefenceClass
            || !_guns.TryNextShootPrototype((gun.Owner, gun.Comp), out var proto))
            return null;

        var round = RoundReach(gun.Comp, proto, out var launched);
        return launched || round <= 0f ? null : round;
    }

    /// <summary>
    /// How far one round of a gun carries: a beam's length, or its speed for as long as it lasts. A missile is taken at
    /// its own top speed, no further than its seeker sees. 0 for a decoy, unlimited when it can't be told.
    /// </summary>
    private float RoundReach(GunComponent gun, EntityPrototype proto, out bool launched)
    {
        launched = false;
        if (proto.TryComp<HitscanAmmoComponent>(out _, _factory))
            return proto.TryComp<HitscanBasicRaycastComponent>(out var raycast, _factory) ? raycast.MaxDistance : float.MaxValue;

        var bullet = _guns.GetBulletPrototype(proto);
        // A flare draws seekers off; it is no gun's reach.
        if (bullet.TryComp<TargetSeekingTargetComponent>(out _, _factory))
            return 0f;

        launched = bullet.TryComp<WGShipMissileComponent>(out _, _factory);
        if (!bullet.TryComp<TimedDespawnComponent>(out var despawn, _factory))
            return float.MaxValue;

        var carry = gun.ProjectileSpeedModified * despawn.Lifetime;
        if (!bullet.TryComp<TargetSeekingComponent>(out var seeker, _factory) || seeker.DetectionRange <= 0f)
            return carry;

        var speed = bullet.TryComp<WGMissileFlightComponent>(out var flight, _factory) ? flight.MaxSpeed : seeker.MaxSpeed;
        return MathF.Max(carry, MathF.Min(speed * despawn.Lifetime, seeker.DetectionRange));
    }

    private readonly Dictionary<EntityUid, (TimeSpan Until, float Reach)> _shipReach = new();

    /// <summary>How far any ship's guns carry, whoever crews it; 0 when it has none or they can't be measured.</summary>
    public float ShipReach(EntityUid grid)
    {
        var now = _timing.CurTime;
        if (_shipReach.TryGetValue(grid, out var known) && now < known.Until)
            return known.Reach;

        if (_shipReach.Count > 256)
            _shipReach.Clear();

        var reach = GunReach(grid);
        if (reach >= float.MaxValue)
            reach = 0f;

        _shipReach[grid] = (now + ReachInterval, reach);
        return reach;
    }
}
