using System.Numerics;
using Content.Server._NF.Shuttles.Components;
using Content.Server._WG.ColdStorage;
using Content.Server._WG.DockLock;
using Content.Server._WG.Planets.Hop;
using Content.Server._WG.ShipModules;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._WG.TractorBeam;
using Content.Shared.Database;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Robust.Server.GameStates;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;

namespace Content.Server._WG.SafeZones;

/// <summary>
/// The station's beam. It sets the speed of a held ship and all that is docked to it each physics step, after cancelling
/// their engines' force, so no thrust moves them. Once a second it looks ahead for a way out clear of other hulls.
/// </summary>
public sealed partial class WGSafeZoneSystem
{
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private ShuttleSystem _shuttles = default!;
    [Dependency] private DockingSystem _docking = default!;
    [Dependency] private WGDockLockSystem _dockLocks = default!;
    [Dependency] private WGShipTuningSystem _tuning = default!;
    [Dependency] private WGGridStasisSystem _stasis = default!;
    [Dependency] private PvsOverrideSystem _pvs = default!;

    private const string TuningKey = "safe-zone";
    private const string StasisPin = "safe-zone";

    /// <summary>How hard the beam brakes a ship faster than it carries one, and how hard it pulls otherwise, in m/s².</summary>
    private const float Brake = 15f;
    private const float Pull = 12f;

    /// <summary>How hard the beam stops a ship's spin, in rad/s².</summary>
    private const float SpinBrake = 1f;

    /// <summary>How far ahead a heading has to be clear, in metres.</summary>
    private const int LookAhead = 20;

    private static readonly TimeSpan SteerInterval = TimeSpan.FromSeconds(1);
    private static readonly SoundSpecifier EngageSound = new SoundPathSpecifier("/Audio/_WG/TractorBeam/tractorbeam_engage.ogg");
    private static readonly SoundSpecifier LetGoSound = new SoundPathSpecifier("/Audio/_WG/TractorBeam/tractorbeam_disengage.ogg");

    /// <summary>Every ship a beam was put on, for the physics step.</summary>
    private readonly Dictionary<EntityUid, Hold> _held = new();

    /// <summary>Every grid in a beam, with the ship it was put on: that ship itself, or the one the grid is docked to.</summary>
    private readonly Dictionary<EntityUid, EntityUid> _holders = new();
    private readonly List<EntityUid> _left = new();

    private readonly HashSet<EntityUid> _group = new();
    private readonly List<Vector2> _outline = new();
    private readonly List<(MapGridComponent Grid, Matrix3x2 ToLocal)> _hulls = new();
    private List<Entity<MapGridComponent>> _nearby = new();

    /// <summary>What the beam knows of a ship it has.</summary>
    private sealed class Hold
    {
        /// <summary>The ship and everything docked to it.</summary>
        public readonly List<EntityUid> Group = new();

        /// <summary>The ship's free ports, locked while it is held so nobody boards it by docking.</summary>
        public readonly List<EntityUid> Ports = new();

        /// <summary>How far from the middle of the station it is let go.</summary>
        public float Release;

        /// <summary>When it is let go wherever it is.</summary>
        public TimeSpan Until;
        public TimeSpan NextSteer;

        /// <summary>The velocity and spin the beam gives the group now, and the velocity it is working towards.</summary>
        public Vector2 Velocity;
        public float Spin;
        public Vector2 Course;
        public float Speed;
        public EntityUid? Visual;
    }

    /// <summary>Adds every ship in a beam and the station that has it, for the capture warning at the helms.</summary>
    public void CollectHeld(Dictionary<EntityUid, HashSet<EntityUid>> into)
    {
        foreach (var ship in _holders.Keys)
        {
            if (TerminatingOrDeleted(ship) || HolderOf(ship) is not { } station || TerminatingOrDeleted(station.Owner))
                continue;

            if (!into.TryGetValue(ship, out var stations))
                into[ship] = stations = new HashSet<EntityUid>();
            stations.Add(station.Owner);
        }
    }

    /// <summary>Whether any grid of a docked group is in the beam put on another ship.</summary>
    private bool TakenByAnother(EntityUid ship, HashSet<EntityUid> group)
    {
        foreach (var grid in group)
        {
            if (_holders.TryGetValue(grid, out var taken) && taken != ship)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Sets what a hold carries. A grid that joins loses its guns and stays awake; one that left, or all of them for null,
    /// gets its guns back.
    /// </summary>
    private void SetGroup(EntityUid ship, Hold hold, HashSet<EntityUid>? group)
    {
        _left.Clear();
        _left.AddRange(hold.Group);
        hold.Group.Clear();
        if (group != null)
            hold.Group.AddRange(group);

        foreach (var grid in hold.Group)
        {
            if (_left.Remove(grid))
                continue;

            _holders[grid] = ship;
            _stasis.Pin(grid, StasisPin);
            RefreshGuns(grid);
        }

        foreach (var grid in _left)
        {
            _holders.Remove(grid);
            _stasis.Unpin(grid, StasisPin);
            RefreshGuns(grid);
        }
    }

    /// <summary>
    /// Whether the beam can take a ship: within its reach, with nothing docked to it that is fixed in place, jumping or
    /// under staff protection. Fills in the ship and all that is docked to it.
    /// </summary>
    private bool CanCarry(Entity<WGSafeZoneComponent> zone, EntityUid ship, HashSet<EntityUid> group)
    {
        group.Clear();
        if (Transform(ship).MapUid != Transform(zone).MapUid || Vector2.Distance(Centre(zone), Centre(ship)) > zone.Comp.Reach)
            return false;

        _shuttles.GetAllDockedShuttlesIgnoringFTLLock(ship, group);
        foreach (var grid in group)
        {
            if (!IsFree(grid) || IsStaffShip(grid))
                return false;
        }

        return true;
    }

    /// <summary>Whether a grid can be moved at all: no station, not anchored in place and not jumping.</summary>
    private bool IsFree(EntityUid grid)
    {
        return !TerminatingOrDeleted(grid) && !Paused(grid) && !HasComp<WGSafeZoneComponent>(grid) && !HasComp<ForceAnchorComponent>(grid)
               && !HasComp<WGPlanetHopComponent>(grid) && (!TryComp<ShuttleComponent>(grid, out var shuttle) || shuttle.Enabled)
               && !(TryComp<FTLComponent>(grid, out var ftl) && ftl.State is FTLState.Starting or FTLState.Travelling or FTLState.Arriving)
               && TryComp<PhysicsComponent>(grid, out var body) && body.BodyType == BodyType.Dynamic;
    }

    /// <summary>
    /// The beam takes a ship and all that is docked to it: their guns fall silent, the ship's free ports lock and they are
    /// told who has them.
    /// </summary>
    private void Take(Entity<WGSafeZoneComponent> zone, EntityUid ship, Offender offender, TimeSpan now)
    {
        var body = Comp<PhysicsComponent>(ship);
        var hold = new Hold
        {
            Release = WGSafeZoneMath.ReleaseDistance(Vector2.Distance(Centre(zone), Centre(ship)),
                Comp<MapGridComponent>(ship).LocalAABB.Size.Length() / 2f, zone.Comp.Radius, zone.Comp.Clearance, zone.Comp.PushOut),
            Until = now + zone.Comp.HoldLimit,
            NextSteer = now + SteerInterval,
            Velocity = body.LinearVelocity,
            Spin = body.AngularVelocity,
            Speed = zone.Comp.CarrySpeed,
        };
        offender.LockedUntil = null;
        offender.Hold = hold;
        _held[ship] = hold;
        SetGroup(ship, hold, _group);
        foreach (var grid in hold.Group)
        {
            StopFights(zone, grid);
        }

        SetLabel(ship, true);
        hold.Course = FindCourse(zone, ship, hold);
        hold.Visual = ShowBeam(zone, ship, body);
        foreach (var dock in _docking.GetDocks(ship))
        {
            if (!dock.Comp.Docked && !_dockLocks.IsLocked(dock) && _dockLocks.SetLocked(dock, true))
                hold.Ports.Add(dock);
        }

        var popup = Loc.GetString("wg-safe-zone-taken-popup", ("station", Name(zone)));
        foreach (var grid in hold.Group)
        {
            _audio.PlayGlobal(EngageSound, Filter.Empty().AddInGrid(grid), true);
            var name = ("ship", (object) _pa.GetShipName(grid));
            Hail(zone, grid, grid == ship
                ? Loc.GetString("wg-safe-zone-taken", name, ("deed", Deed(zone, offender.Offence)))
                : Loc.GetString("wg-safe-zone-taken-docked", name, ("other", _pa.GetShipName(ship))), popup);
        }

        _adminLog.Add(LogType.Action, LogImpact.High,
            $"{ToPrettyString(zone):station} took {ToPrettyString(ship):ship} in its beam ({offender.Offence}), with {hold.Group.Count - 1} grids docked to it. At its guns: {Gunners(ship)}");
    }

    /// <summary>Checks on a held ship once a second: lets go of one that is out, and finds the others' way.</summary>
    private void Steer(Entity<WGSafeZoneComponent> zone, EntityUid ship, Offender offender, TimeSpan now)
    {
        if (offender.Hold is not { } hold || now < hold.NextSteer)
            return;

        hold.NextSteer = now + SteerInterval;
        // A jump, a raid, or docking with something fixed or in another beam ends it where it is.
        if (StandsAside(zone) || !CanCarry(zone, ship, _group) || TakenByAnother(ship, _group))
        {
            LetGo(zone, ship, offender, now, false);
            return;
        }

        SetGroup(ship, hold, _group);
        var outside = Vector2.Distance(Centre(zone), Centre(ship)) >= hold.Release;
        if (outside || now >= hold.Until)
        {
            foreach (var grid in hold.Group)
            {
                PhysicsSystem.SetLinearVelocity(grid, Vector2.Zero);
                PhysicsSystem.SetAngularVelocity(grid, 0f);
            }

            LetGo(zone, ship, offender, now, outside);
            return;
        }

        hold.Course = FindCourse(zone, ship, hold);
    }

    /// <summary>
    /// The beam lets go of a ship. One it carried all the way out is left alone for a while; one that got loose sooner has
    /// no more than the grace.
    /// </summary>
    private void LetGo(Entity<WGSafeZoneComponent> zone, EntityUid ship, Offender offender, TimeSpan now, bool outside)
    {
        Drop(ship, offender);
        offender.Last = now;
        offender.TakeFrom = now + (outside ? zone.Comp.Rest : zone.Comp.Grace);
        SetLabel(ship, false);
        _audio.PlayGlobal(LetGoSound, Filter.Empty().AddInGrid(ship), true);
        Hail(zone, ship, Loc.GetString(outside ? "wg-safe-zone-released" : "wg-safe-zone-released-early", ("ship", _pa.GetShipName(ship))),
            Loc.GetString("wg-safe-zone-released-popup"));
        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(zone):station} let go of {ToPrettyString(ship):ship} {(outside ? "outside its safe zone" : "before it was out of its safe zone")}");
    }

    /// <summary>Gives a ship back everything the beam took, if it had it. Safe for a ship or station that is gone.</summary>
    private void Drop(EntityUid ship, Offender offender)
    {
        if (offender.Hold is not { } hold)
            return;

        offender.Hold = null;
        _held.Remove(ship);
        SetGroup(ship, hold, null);
        if (hold.Visual is { } visual)
        {
            _pvs.RemoveGlobalOverride(visual);
            if (!TerminatingOrDeleted(visual))
                Del(visual);
        }

        foreach (var port in hold.Ports)
        {
            if (!TerminatingOrDeleted(port))
                _dockLocks.SetLocked(port, false);
        }
    }

    public override void UpdateBeforeSolve(bool prediction, float frameTime)
    {
        if (_held.Count == 0 || prediction || !float.IsFinite(frameTime) || frameTime <= 0f)
            return;

        foreach (var (ship, hold) in _held)
        {
            Carry(ship, hold, frameTime);
        }
    }

    /// <summary>Moves a held ship and all docked to it as one body: first to a stop and out of its spin, then along its course.</summary>
    private void Carry(EntityUid ship, Hold hold, float frameTime)
    {
        if (TerminatingOrDeleted(ship) || !TryComp<PhysicsComponent>(ship, out var own))
            return;

        var target = hold.Spin == 0f ? hold.Course * hold.Speed : Vector2.Zero;
        var step = (hold.Velocity.Length() > hold.Speed ? Brake : Pull) * frameTime;
        hold.Velocity = WGSafeZoneMath.Approach(hold.Velocity, target, step);
        hold.Spin = WGSafeZoneMath.Slow(hold.Spin, SpinBrake * frameTime);

        var middle = MassCentre(ship, own);
        foreach (var grid in hold.Group)
        {
            if (TerminatingOrDeleted(grid) || !TryComp<PhysicsComponent>(grid, out var body))
                continue;

            if (body.Force != Vector2.Zero)
                PhysicsSystem.ApplyForce(grid, -body.Force, body: body);
            if (body.Torque != 0f)
                PhysicsSystem.ApplyTorque(grid, -body.Torque, body: body);

            PhysicsSystem.SetLinearVelocity(grid,
                hold.Velocity + WGSafeZoneMath.SpinVelocity(hold.Spin, MassCentre(grid, body) - middle), body: body);
            PhysicsSystem.SetAngularVelocity(grid, hold.Spin, body: body);
        }
    }

    private Vector2 MassCentre(EntityUid grid, PhysicsComponent body)
    {
        return Vector2.Transform(body.LocalCenter, TransformSystem.GetWorldMatrix(grid));
    }

    /// <summary>
    /// The heading a held ship is carried on: straight out, or the nearest to it on which its hull meets no other for the
    /// next <see cref="LookAhead"/> metres. Zero, to keep still, if every way is blocked.
    /// </summary>
    private Vector2 FindCourse(Entity<WGSafeZoneComponent> zone, EntityUid ship, Hold hold)
    {
        var away = Centre(ship) - Centre(zone);
        var straight = away.LengthSquared() > 0.01f ? Vector2.Normalize(away) : Vector2.UnitY;

        Box2? bounds = null;
        foreach (var grid in hold.Group)
        {
            var box = TransformSystem.GetWorldMatrix(grid).TransformBox(Comp<MapGridComponent>(grid).LocalAABB);
            bounds = bounds?.Union(box) ?? box;
        }

        _nearby.Clear();
        _hulls.Clear();
        if (bounds is { } hull)
            _maps.FindGridsIntersecting(Transform(ship).MapID, hull.Enlarged(LookAhead + 2f), ref _nearby, approx: true, includeMap: false);

        foreach (var near in _nearby)
        {
            if (!hold.Group.Contains(near.Owner))
                _hulls.Add((near.Comp, TransformSystem.GetInvWorldMatrix(near.Owner)));
        }

        if (_hulls.Count == 0)
            return straight;

        TraceOutline(hold);
        foreach (var turn in WGSafeZoneMath.Turns)
        {
            var heading = Angle.FromDegrees(turn).RotateVec(straight);
            if (IsClear(heading))
                return heading;
        }

        return Vector2.Zero;
    }

    /// <summary>Lists the middle of every tile on the edge of the held hulls, on the map.</summary>
    private void TraceOutline(Hold hold)
    {
        _outline.Clear();
        foreach (var uid in hold.Group)
        {
            var grid = Comp<MapGridComponent>(uid);
            var matrix = TransformSystem.GetWorldMatrix(uid);
            var tiles = _maps.GetAllTiles(uid, grid);
            while (tiles.MoveNext(out var tile))
            {
                var at = tile.Value.GridIndices;
                if (IsFloor(grid, at + Vector2i.Up) && IsFloor(grid, at + Vector2i.Down)
                    && IsFloor(grid, at + Vector2i.Left) && IsFloor(grid, at + Vector2i.Right))
                    continue;

                _outline.Add(Vector2.Transform((new Vector2(at.X, at.Y) + new Vector2(0.5f)) * grid.TileSize, matrix));
            }
        }
    }

    private bool IsFloor(MapGridComponent grid, Vector2i at)
    {
        return _maps.TryGetTile(grid, at, out var tile) && !tile.IsEmpty;
    }

    /// <summary>Whether the traced hull can go a way on a heading without running into another, with a tile to spare to each side.</summary>
    private bool IsClear(Vector2 heading)
    {
        var side = new Vector2(-heading.Y, heading.X);
        for (var ahead = 1; ahead <= LookAhead; ahead++)
        {
            var offset = heading * ahead + side * (ahead % 3 - 1);
            foreach (var point in _outline)
            {
                foreach (var (grid, toLocal) in _hulls)
                {
                    var local = Vector2.Transform(point + offset, toLocal) / grid.TileSize;
                    if (IsFloor(grid, new Vector2i((int) MathF.Floor(local.X), (int) MathF.Floor(local.Y))))
                        return false;
                }
            }
        }

        return true;
    }

    /// <summary>Draws the beam from the side of the station nearest the ship, for everyone who can see either.</summary>
    private EntityUid ShowBeam(Entity<WGSafeZoneComponent> zone, EntityUid ship, PhysicsComponent body)
    {
        var from = Centre(ship);
        var to = Centre(zone);
        if (TryComp<MapGridComponent>(zone, out var grid))
        {
            var toLocal = TransformSystem.GetInvWorldMatrix(zone);
            var path = to - from;
            var length = path.Length();
            for (var along = 0f; along < length; along++)
            {
                var point = from + path / length * along;
                var local = Vector2.Transform(point, toLocal) / grid.TileSize;
                if (!IsFloor(grid, new Vector2i((int) MathF.Floor(local.X), (int) MathF.Floor(local.Y))))
                    continue;

                to = point;
                break;
            }
        }

        var visual = SpawnAttachedTo(null, new EntityCoordinates(zone, Vector2.Transform(to, TransformSystem.GetInvWorldMatrix(zone))));
        var effect = EnsureComp<TractorBeamVisualComponent>(visual);
        effect.Target = ship;
        effect.TargetOffset = body.LocalCenter;
        effect.TargetBounds = Comp<MapGridComponent>(ship).LocalAABB;
        effect.Strain = 0.5f;
        Dirty(visual, effect);
        _pvs.AddGlobalOverride(visual);
        return visual;
    }
}
