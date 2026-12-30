using System.Linq;
using System.Numerics;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.ShipTactics;
using Content.Server.Shuttles.Systems;
using Content.Shared._Mono.Company;
using Content.Shared._WG.Encounters;
using Content.Shared.Physics;
using Content.Shared.Weapons.Hitscan.Components;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.NpcCrew.Systems;

/// <summary>
/// Clean shots: a gun holds its fire while a ship that is not hostile to its crew lies between it and its target, a
/// bystander or a friend, rather than put rounds through it; nor while one lies past the target in the line of a miss,
/// or near enough the aim point to be caught in the blast. Ships on its own side get a wider berth
/// (<see cref="WGFireLine"/>), measured afresh each time the guns are laid. Companies with reckless fire in their
/// standing shoot through any stranger in the way, but not through their own.
/// </summary>
public sealed partial class WGGunnerDutySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;

    /// <summary>How long a gun's clear or fouled line is trusted before it is looked at again.</summary>
    private static readonly TimeSpan LineInterval = TimeSpan.FromSeconds(0.5);

    private readonly Dictionary<(EntityUid Gun, EntityUid Target), (TimeSpan Next, bool Clear)> _lines = new();

    /// <summary>How far round a line of fire friends are looked for, in metres: further than one flies in <see cref="LineInterval"/>.</summary>
    private const float FriendSearch = 250f;

    /// <summary>The widest spread, in radians, a gun's lane is widened for.</summary>
    private const float MaxLaneSpread = 0.12f;

    /// <summary>The ships on a ship's own side round its line to a target, and when they are looked for again.</summary>
    private readonly Dictionary<(EntityUid Grid, EntityUid Target), (TimeSpan Next, List<EntityUid> Ships)> _friends = new();
    private readonly HashSet<EntityUid> _alongside = new();

    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private ShuttleSystem _shuttles = default!;
    private List<Entity<MapGridComponent>> _splashGrids = new();

    /// <summary>The guns of a list that have a clean line to the aim point on the target.</summary>
    public List<EntityUid> ClearGuns(EntityUid grid, string group, IEnumerable<EntityUid> guns, EntityUid target, MapCoordinates at)
    {
        var now = _timing.CurTime;
        var reckless = Reckless(grid);
        var friends = Friends(grid, group, target, at, reckless, now);
        var clear = new List<EntityUid>();
        foreach (var gun in guns)
        {
            // Batteries are shared out once a second, so a gun can be destroyed while still on the list.
            if (TerminatingOrDeleted(gun))
                continue;

            // A held gun mustn't finish the burst it began before the line fouled.
            if (friends.Count > 0 && EndangersFriend(grid, gun, target, at, friends))
            {
                _guns.WgStopShots(gun);
                continue;
            }

            if (reckless)
            {
                clear.Add(gun);
                continue;
            }

            var key = (gun, target);
            if (!_lines.TryGetValue(key, out var line) || now >= line.Next)
            {
                line = (now + LineInterval, ClearLine(grid, group, gun, target, at));
                _lines[key] = line;
            }

            if (line.Clear)
                clear.Add(gun);
            else
                _guns.WgStopShots(gun);
        }

        if (_lines.Count > 512)
            _lines.Clear();

        return clear;
    }

    /// <summary>The ships on a ship's own side, and no hostile of its crew, that its fire at a target might endanger.</summary>
    private List<EntityUid> Friends(EntityUid grid, string group, EntityUid target, MapCoordinates at, bool reckless, TimeSpan now)
    {
        var key = (grid, target);
        if (_friends.TryGetValue(key, out var known) && now < known.Next)
            return known.Ships;

        if (_friends.Count > 256)
            _friends.Clear();

        var ships = new List<EntityUid>();
        _friends[key] = (now + LineInterval, ships);
        var here = _transform.GetMapCoordinates(grid);
        if (here.MapId != at.MapId)
            return ships;

        // A ship berthed at this one can't get out of its guns' way.
        _alongside.Clear();
        _shuttles.GetAllDockedShuttlesIgnoringFTLLock(grid, _alongside);
        _splashGrids.Clear();
        _map.FindGridsIntersecting(at.MapId, Box2.FromTwoPoints(here.Position, at.Position).Enlarged(FriendSearch), ref _splashGrids,
            approx: true, includeMap: false);
        foreach (var other in _splashGrids)
        {
            if (other.Owner != grid && other.Owner != target && !_alongside.Contains(other.Owner)
                && _alerts.OwnSide(grid, other.Owner) && !Hostile(grid, group, other.Owner)
                && !(reckless && Stronghold(grid, other.Owner)))
                ships.Add(other.Owner);
        }

        return ships;
    }

    /// <summary>
    /// Whether two ships hold one stronghold, as its hub and a battery or two batteries. Batteries stand in the hub's
    /// line of fire on purpose, and the rounds of their own side pass them.
    /// </summary>
    private bool Stronghold(EntityUid first, EntityUid second)
    {
        var one = CompOrNull<WGShipGuardComponent>(first)?.Charge;
        var two = CompOrNull<WGShipGuardComponent>(second)?.Charge;
        return one == second || two == first || one != null && one == two;
    }

    /// <summary>Whether a gun laid on a target puts one of the ship's friends in its line of fire or its rounds' blast.</summary>
    private bool EndangersFriend(EntityUid grid, EntityUid gun, EntityUid target, MapCoordinates at, List<EntityUid> friends)
    {
        var from = _transform.GetMapCoordinates(gun);
        if (from.MapId != at.MapId)
            return false;

        var speed = 0f;
        var spread = 0f;
        if (TryComp<GunComponent>(gun, out var weapon))
        {
            spread = Math.Clamp((float) weapon.MaxAngleModified.Theta / 2f, 0f, MaxLaneSpread);
            if (!_guns.TryNextShootPrototype((gun, weapon), out var round) || !round.TryComp<HitscanAmmoComponent>(out _, _factory))
                speed = weapon.ProjectileSpeedModified;
        }

        // A round carries its ship's own motion, so everything is seen from the ship.
        var own = _physics.GetMapLinearVelocity(grid);
        var aim = WGFireLine.Lead(from.Position, at.Position, _physics.GetMapLinearVelocity(target) - own, speed);
        foreach (var friend in friends)
        {
            if (TerminatingOrDeleted(friend) || !TryComp<MapGridComponent>(friend, out var hull) || Transform(friend).MapID != at.MapId)
                continue;

            if (WGFireLine.Endangers(from.Position, aim, speed, spread, hull.LocalAABB, _transform.GetWorldMatrix(friend),
                    _physics.GetMapLinearVelocity(friend) - own))
                return true;
        }

        return false;
    }

    /// <summary>Whether a ship's company fires through any stranger in its way.</summary>
    private bool Reckless(EntityUid grid)
    {
        return CompOrNull<CompanyComponent>(grid)?.CompanyName.Id is { Length: > 0 } company
               && _prototypes.TryIndex<WGStandingPrototype>(company, out var standing) && standing.RecklessFire;
    }

    /// <summary>
    /// Whether nothing between a gun and its aim point is a ship it must spare: anything but its own hull, the target
    /// and ships its crew already counts as hostile.
    /// </summary>
    private bool ClearLine(EntityUid grid, string group, EntityUid gun, EntityUid target, MapCoordinates at)
    {
        var from = _transform.GetMapCoordinates(gun);
        if (from.MapId != at.MapId)
            return false;

        var offset = at.Position - from.Position;
        var length = offset.Length();
        if (length < 1f)
            return true;

        var mapUid = Transform(grid).MapUid;
        // Past the aim point too: a miss, or a round that goes through, carries on into whatever lies behind.
        var ray = new CollisionRay(from.Position, offset / length, (int) (CollisionGroup.Opaque | CollisionGroup.Impassable));
        if (_physics.IntersectRayWithPredicate(from.MapId, ray, (grid, group, target, mapUid),
            (hit, state) => Transform(hit).GridUid is not { } other || other == state.grid || other == state.target
                            || other == state.mapUid || Hostile(state.grid, state.group, other),
            length + WGFireLine.Overshoot, returnOnFirstHit: true).Any())
            return false;

        // And no ship it must spare inside the blast of a round that lands at the aim point.
        _splashGrids.Clear();
        _map.FindGridsIntersecting(at.MapId, Box2.CenteredAround(at.Position, new Vector2(WGFireLine.SplashRadius * 2f)), ref _splashGrids,
            approx: true, includeMap: false);
        foreach (var other in _splashGrids)
        {
            if (other.Owner != grid && other.Owner != target && !Hostile(grid, group, other.Owner))
                return false;
        }

        return true;
    }

    /// <summary>Whether a crew may put rounds into a ship: one it is fighting, set on or warning off as hostile.</summary>
    private bool Hostile(EntityUid grid, string group, EntityUid other)
    {
        return !_spared.HoldsFireOn(grid, other)
               && (_objectives.IsAttackTarget(grid, group, other) || _alerts.IsHostileShip(grid, group, other)
                   || _security.IsHostileDockingTarget(grid, group, other));
    }
}
