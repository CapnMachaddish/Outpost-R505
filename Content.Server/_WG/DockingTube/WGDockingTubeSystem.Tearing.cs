using System.Linq;
using Content.Server._WG.Planets.Hop;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared.Database;
using Content.Shared.Doors;
using Content.Shared.Doors.Components;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Shuttles.Components;
using Robust.Server.Physics;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Map.Components;
using Robust.Shared.Map.Events;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Dynamics.Joints;
using Robust.Shared.Player;

namespace Content.Server._WG.DockingTube;

// What ends a passage before its crew takes it in: damage, a load on the dock, a hull split or a save. A torn one casts off
// at once, shuts at both ends and leaks for a few seconds, so whoever is inside can still get out by hand.
public sealed partial class WGDockingTubeSystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private ShuttleSystem _shuttles = default!;

    /// <summary>Set when a piece, a tile or a housing may be gone; the next update looks at every passage that is out.</summary>
    private bool _checkAll;

    /// <summary>Grids that may hold passage floor whose tube is gone.</summary>
    private readonly HashSet<EntityUid> _sweep = new();

    private void InitializeTearing()
    {
        SubscribeLocalEvent<WGDockingTubeComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGDockingTubeComponent, EntityTerminatingEvent>(OnHousingGone);
        SubscribeLocalEvent<WGDockingTubeComponent, AnchorStateChangedEvent>(OnHousingAnchor);
        SubscribeLocalEvent<WGDockingTubePartComponent, EntityTerminatingEvent>(OnPartGone);
        SubscribeLocalEvent<TileChangedEvent>(OnTileChanged);
        SubscribeLocalEvent<GridSplitEvent>(OnGridSplit);
        SubscribeLocalEvent<BeforeSerializationEvent>(OnBeforeSave);
        SubscribeLocalEvent<WGPlanetHopAttemptEvent>(OnHopAttempt);
        SubscribeLocalEvent<FTLComponent, ComponentStartup>(OnJumpSpool);
        SubscribeLocalEvent<WGDockingTubePartComponent, ActivateInWorldEvent>(OnPartActivate);
    }

    /// <summary>A ship saved while something stood in the hatch comes back with it open.</summary>
    private void OnStartup(Entity<WGDockingTubeComponent> ent, ref ComponentStartup args)
    {
        Dress(ent);
        if (!IsShut(ent))
            Activate(ent, ent.Comp.WatchTime);
    }

    /// <summary>Tears off every passage of a grid at once, for something about to take the hull apart.</summary>
    public void TearAll(EntityUid grid)
    {
        foreach (var tube in OutOn(uid => uid == grid))
        {
            TearOff(tube, "wg-docking-tube-torn-hit");
        }
    }

    /// <summary>The passages that are out on a grid that matches, or also those docked to one.</summary>
    private List<Entity<WGDockingTubeComponent>> OutOn(Predicate<EntityUid> match, bool docked = false)
    {
        var tubes = new List<Entity<WGDockingTubeComponent>>();
        foreach (var uid in _out)
        {
            if (!TryComp<WGDockingTubeComponent>(uid, out var comp))
                continue;

            if (Transform(uid).GridUid is { } own && match(own) || docked && DockedGrid(comp) is { } other && match(other))
                tubes.Add((uid, comp));
        }

        return tubes;
    }

    private EntityUid? DockedGrid(WGDockingTubeComponent comp)
    {
        if (comp.GripGrid is { } held)
            return held;

        return comp.FittedPort is { } port && TryComp<DockingComponent>(port, out var docking) && docking.DockedWith is { } with
            ? Transform(with).GridUid
            : null;
    }

    private void OnHopAttempt(ref WGPlanetHopAttemptEvent args)
    {
        var ship = args.Uid;
        // One that has a grip on it is left behind and doesn't keep it here.
        if (args.Cancelled || OutOn(uid => uid == ship, true).All(tube => tube.Comp.GripGrid == ship))
            return;

        args.Cancelled = true;
        args.Reason = Loc.GetString("wg-docking-tube-refuse-hop");
    }

    /// <summary>A saved ship never has a passage out. A lone item being saved is no business of its ship's.</summary>
    private void OnBeforeSave(BeforeSerializationEvent args)
    {
        foreach (var uid in _out.ToArray())
        {
            if (!TryComp<WGDockingTubeComponent>(uid, out var comp))
                continue;

            var xform = Transform(uid);
            if (xform.GridUid is { } grid && args.Entities.Contains(grid) || xform.MapUid is { } map && args.Entities.Contains(map))
                Stow((uid, comp));
        }
    }

    private void OnPartGone(Entity<WGDockingTubePartComponent> ent, ref EntityTerminatingEvent args)
    {
        _checkAll |= _out.Count > 0;
        _portsChanged |= HasComp<DockingComponent>(ent);
    }

    private void OnHousingAnchor(Entity<WGDockingTubeComponent> ent, ref AnchorStateChangedEvent args)
    {
        _checkAll |= _out.Count > 0;
    }

    private void OnTileChanged(ref TileChangedEvent args)
    {
        if (_out.Count == 0 || _checkAll)
            return;

        foreach (var change in args.Changes)
        {
            if (!_styles.IsFloor(change.OldTile))
                continue;

            _checkAll = true;
            return;
        }
    }

    private void OnGridSplit(ref GridSplitEvent args)
    {
        if (_out.Count == 0)
            return;

        _checkAll = true;
        _sweep.Add(args.Grid);
        _sweep.UnionWith(args.NewGrids);
    }

    /// <summary>However a housing goes, its passage is torn off with it. The floor is taken up on the next update.</summary>
    private void OnHousingGone(Entity<WGDockingTubeComponent> ent, ref EntityTerminatingEvent args)
    {
        if (Transform(ent).GridUid is { } grid)
        {
            if (TerminatingOrDeleted(grid))
            {
                _out.Remove(ent);
                return;
            }

            ReleaseReserve(ent);
            _sweep.Add(grid);
        }

        // Paused, it is on a sold or doomed hull that is being deleted piece by piece.
        if (_out.Contains(ent) && !Paused(ent))
        {
            AnnounceTear(ent, "wg-docking-tube-torn-hit");
            Burst(ent);
            CastOff(ent);
        }

        LetGo(ent);
        StopLoops(ent);

        _out.Remove(ent);

        foreach (var part in Parts(ent.Comp))
        {
            if (Transform(part).GridUid is { } partGrid)
                _sweep.Add(partGrid);
            QueueDel(part);
        }
    }

    private List<EntityUid> Parts(WGDockingTubeComponent comp)
    {
        var parts = comp.Sections.Where(uid => !TerminatingOrDeleted(uid)).ToList();
        if (comp.FittedPort is { } port && !TerminatingOrDeleted(port))
            parts.Add(port);
        return parts;
    }

    /// <summary>Tears passages that lost a piece since the last update, and clears up after housings that are gone.</summary>
    private void CheckBroken()
    {
        if (_checkAll)
        {
            _checkAll = false;
            foreach (var uid in _out.ToArray())
            {
                if (!TryComp<WGDockingTubeComponent>(uid, out var comp))
                    continue;

                var stands = HasItsFloor((uid, comp));
                if (stands && (comp.State == WGDockingTubeState.Leaking || HasItsPieces(comp)))
                    continue;

                // On a hull being deleted piece by piece, what is in the passage goes with the hull.
                if (Paused(uid))
                    _checkAll = true;
                else if (stands)
                    Tear((uid, comp), "wg-docking-tube-torn-hit");
                else
                    TearOff((uid, comp), "wg-docking-tube-torn-hit");
            }
        }

        if (_sweep.Count == 0)
            return;

        var grids = _sweep.ToArray();
        _sweep.Clear();
        foreach (var grid in grids)
        {
            if (!TerminatingOrDeleted(grid) && Paused(grid))
                _sweep.Add(grid);
            else
                SweepFloor(grid);
        }
    }

    /// <summary>Whether a passage still stands on its hull, with all its floor. Without that nothing can hold it.</summary>
    private bool HasItsFloor(Entity<WGDockingTubeComponent> ent)
    {
        if (!TryGetMount(ent, out var mount))
            return false;

        for (var i = 1; i <= ent.Comp.Sections.Count; i++)
        {
            if (!_maps.TryGetTile(mount.GridComp, mount.Tile(i), out var tile) || !_styles.IsFloor(tile))
                return false;

            // On another hull than its housing, as after a split.
            if (!TerminatingOrDeleted(ent.Comp.Sections[i - 1]) && Transform(ent.Comp.Sections[i - 1]).GridUid != mount.Grid)
                return false;
        }

        return true;
    }

    /// <summary>Whether a passage has all its walls and its port.</summary>
    private bool HasItsPieces(WGDockingTubeComponent comp)
    {
        return comp.Sections.All(Stands) && (comp.FittedPort is not { } port || Stands(port));

        bool Stands(EntityUid part)
        {
            return !TerminatingOrDeleted(part) && Transform(part).Anchored;
        }
    }

    /// <summary>
    /// Looks at a passage that is out: docked, whether the ships pull on it more than it holds; not docked, whether its
    /// port has shut. One with a high load creaks; an overloaded one warns, then tears after a few looks in a row.
    /// </summary>
    private void Watch(Entity<WGDockingTubeComponent> ent)
    {
        var comp = ent.Comp;
        comp.NextStep = _timing.CurTime + comp.WatchTime;
        if (comp.FittedPort is not { } port)
        {
            _checkAll = true;
            return;
        }

        if (!IsDocked(comp))
        {
            comp.Overloads = 0;
            SetStrained(ent, false);
            TryShut(port);
            if (IsShut(port))
                RemComp<WGDockingTubeActiveComponent>(ent);
            return;
        }

        if (_timing.CurTime < comp.WatchFrom)
            return;

        var joint = HoldingJoint(comp);
        if (!comp.Settled)
        {
            Settle(joint);
            comp.Settled = true;
            return;
        }

        var load = Load(comp, joint);
        SetStrained(ent, load >= comp.CreakShare);
        if (comp.Strained && _timing.CurTime >= comp.NextCreak)
        {
            comp.NextCreak = _timing.CurTime + comp.CreakTime;
            PlayInside(ent, _styles.GetStyle(ent).StrainSound);
        }

        if (load < 1f)
        {
            comp.Overloads = 0;
            Ease(comp, joint);
            return;
        }

        if (++comp.Overloads >= comp.TearLooks)
            Tear(ent, "wg-docking-tube-torn-pull");
        else if (comp.Overloads == 1)
            Warn(ent, "wg-docking-tube-warn-pull");
    }

    /// <summary>What holds the passage to the other ship: its port's dock, or a grip.</summary>
    private WeldJoint? HoldingJoint(WGDockingTubeComponent comp)
    {
        // Whoever set a grip on a ship that is gone may not have heard of it yet.
        if (comp.Grip is { } grip)
            return TerminatingOrDeleted(grip.BodyAUid) || TerminatingOrDeleted(grip.BodyBUid) ? null : grip;

        return comp.FittedPort is { } port ? CompOrNull<DockingComponent>(port)?.DockJoint as WeldJoint : null;
    }

    /// <summary>
    /// Gives the end of a passage a grip on another hull, watched for load like a dock from a while on. Whoever gives it one
    /// takes it off again when <see cref="WGDockingTubeCastOffEvent"/> says so.
    /// </summary>
    public void SetGrip(Entity<WGDockingTubeComponent> ent, WeldJoint? joint, EntityUid? grid, TimeSpan settle = default)
    {
        var comp = ent.Comp;
        comp.Grip = joint;
        comp.GripGrid = grid;
        comp.Cutting &= joint != null;
        comp.Overloads = 0;
        comp.Strained = false;
        comp.Settled = false;
        comp.WatchFrom = _timing.CurTime + settle;
        Dress(ent);
        if (comp.State == WGDockingTubeState.Out)
            Activate(ent, comp.WatchTime);
    }

    /// <summary>Has the passage drawn as cutting, or no longer so.</summary>
    public void SetCutting(Entity<WGDockingTubeComponent> ent, bool cutting)
    {
        if (ent.Comp.Cutting == cutting)
            return;

        ent.Comp.Cutting = cutting;
        Dress(ent);
    }

    private void SetStrained(Entity<WGDockingTubeComponent> ent, bool strained)
    {
        if (ent.Comp.Strained == strained)
            return;

        ent.Comp.Strained = strained;
        Dress(ent);
    }

    /// <summary>The load on a dock as a share of what the passage holds: the pull or the turn, whichever is worse.</summary>
    private float Load(WGDockingTubeComponent comp, WeldJoint? joint)
    {
        if (joint == null
            || !TryComp<PhysicsComponent>(joint.BodyAUid, out var bodyA)
            || !TryComp<PhysicsComponent>(joint.BodyBUid, out var bodyB)
            || !bodyA.Awake && !bodyB.Awake)
            return 0f;

        var pull = joint.GetReactionForce(StepRate()).Length() / PullLimit(comp, bodyA, bodyB);
        var turned = new Angle(Turn(joint) - joint.ReferenceAngle);
        var turn = Math.Abs(Angle.ShortestDistance(turned, Angle.Zero).Degrees) / TurnLimit(comp, joint, bodyA, bodyB);
        return MathF.Max(pull, (float) turn);
    }

    /// <summary>
    /// The pull that tears the passage between two ships, in newtons. One that thrusts away at some acceleration pulls on
    /// the dock with that times the two masses' product over their sum, so this is the same acceleration for any pair.
    /// </summary>
    private static float PullLimit(WGDockingTubeComponent comp, PhysicsComponent bodyA, PhysicsComponent bodyB)
    {
        var inverseMass = bodyA.InvMass + bodyB.InvMass;
        return MathF.Max(comp.MinTearForce, inverseMass <= 0f ? 0f : comp.TearPull / inverseMass);
    }

    private double Turn(WeldJoint joint)
    {
        return _transform.GetWorldRotation(joint.BodyBUid).Theta - _transform.GetWorldRotation(joint.BodyAUid).Theta;
    }

    /// <summary>
    /// Takes how the two hulls lie now as the dock's rest. Ships dock up to 15 degrees askew and are then pressed flush,
    /// which would leave the dock's spring loaded for as long as they stay.
    /// </summary>
    private void Settle(WeldJoint? joint)
    {
        if (joint != null)
            joint.ReferenceAngle = (float) Turn(joint);
    }

    /// <summary>Moves the dock's rest a little towards how the two hulls lie now.</summary>
    private void Ease(WGDockingTubeComponent comp, WeldJoint? joint)
    {
        if (joint == null)
            return;

        var most = MathHelper.DegreesToRadians(comp.EaseAngle);
        var off = (float) Angle.ShortestDistance(new Angle(joint.ReferenceAngle), new Angle(Turn(joint))).Theta;
        joint.ReferenceAngle += Math.Clamp(off, -most, most);
    }

    /// <summary>
    /// How far one ship may turn against the other, in degrees. The dock's spring is set by the ships' mass alone, so its
    /// swing after a leftover spin grows with their inertia about the port: about 6 degrees for a small shuttle and 45
    /// for a capital ship, at <see cref="WGDockingTubeComponent.DockSpin"/>.
    /// </summary>
    private static float TurnLimit(WGDockingTubeComponent comp, WeldJoint joint, PhysicsComponent bodyA, PhysicsComponent bodyB)
    {
        var inverseMass = bodyA.InvMass + bodyB.InvMass;
        if (inverseMass <= 0f || joint.Stiffness <= 0f)
            return comp.TearAngle;

        var give = Give(bodyA, joint.LocalAnchorA) + Give(bodyB, joint.LocalAnchorB);
        if (give <= 0f)
            return comp.TearAngle;

        var swing = comp.DockSpin / MathF.Sqrt(give * joint.Stiffness);
        return MathF.Max(comp.TearAngle, MathF.Min(swing, comp.MaxTearAngle));

        // Inverse inertia about the port, with the mass that swings on it. None for a hull that can't move.
        float Give(PhysicsComponent body, System.Numerics.Vector2 anchor)
        {
            return body.InvMass <= 0f || body.InvI <= 0f
                ? 0f
                : 1f / (1f / body.InvI + (anchor - body.LocalCenter).LengthSquared() / inverseMass);
        }
    }

    /// <summary>Physics steps a second, which turns a joint's last impulse into a force.</summary>
    private float StepRate()
    {
        float rate = _timing.TickRate;
        return rate * MathF.Max(1f, MathF.Ceiling(_cfg.GetCVar(CVars.TargetMinimumTickrate) / rate));
    }

    /// <summary>Tells everyone in the passage, and anyone at the hatch, that it is about to go.</summary>
    private void Warn(Entity<WGDockingTubeComponent> ent, string message)
    {
        var text = Loc.GetString(message);
        _popup.PopupEntity(text, ent, OthersNear(ent, TellInside(ent, text)), true, PopupType.LargeCaution);
        PlayInside(ent, _styles.GetStyle(ent).StrainSound);
    }

    /// <summary>Says that an outage holds the passage up: at the helm to whoever is at it, at the hatch to the others.</summary>
    private void SayStalled(Entity<WGDockingTubeComponent> ent)
    {
        var text = Loc.GetString("wg-docking-tube-stalled");
        var told = new HashSet<EntityUid>();
        var pilots = EntityQueryEnumerator<PilotComponent>();
        while (pilots.MoveNext(out var uid, out var pilot))
        {
            if (pilot.Console is not { } console || TerminatingOrDeleted(console) || Transform(console).GridUid != Transform(ent).GridUid)
                continue;

            _popup.PopupEntity(text, console, uid, PopupType.MediumCaution);
            told.Add(uid);
        }

        _popup.PopupEntity(text, ent, OthersNear(ent, told), true, PopupType.MediumCaution);
        _audio.PlayPvs(_styles.GetStyle(ent).DenySound, ent);
    }

    /// <summary>The players near a housing, without those who have been told already.</summary>
    private Filter OthersNear(EntityUid tube, HashSet<EntityUid> told)
    {
        return Filter.Pvs(Transform(tube).Coordinates, entityMan: EntityManager).RemovePlayersByAttachedEntity(told);
    }

    /// <summary>Tells each player in the passage once, wherever they stand in it, and returns who they are.</summary>
    private HashSet<EntityUid> TellInside(Entity<WGDockingTubeComponent> ent, string text)
    {
        var told = new HashSet<EntityUid>();
        if (!TryGetMount(ent, out var mount))
            return told;

        for (var i = 1; i <= ent.Comp.Sections.Count; i++)
        {
            _found.Clear();
            _lookup.GetLocalEntitiesIntersecting(mount.Grid, mount.Tile(i), _found, 0f, LookupFlags.Uncontained, mount.GridComp);
            foreach (var uid in _found)
            {
                // Someone between two tiles is found on both.
                if (HasComp<ActorComponent>(uid) && told.Add(uid))
                    _popup.PopupEntity(text, uid, uid, PopupType.LargeCaution);
            }
        }

        return told;
    }

    /// <summary>
    /// Tears the passage: it casts off, shuts at both ends and leaks. Whoever is inside has a few seconds to open the hatch
    /// or the port by hand before it goes.
    /// </summary>
    public void Tear(Entity<WGDockingTubeComponent> ent, string message)
    {
        var comp = ent.Comp;
        if (!_out.Contains(ent) || comp.State == WGDockingTubeState.Leaking)
            return;

        AnnounceTear(ent, message);
        comp.Torn = true;
        comp.Strained = false;
        var leak = LeakTimeLeft(ent);
        SetState(ent, WGDockingTubeState.Leaking);
        CastOff(ent);
        _hatches.SetLocked(ent, false);
        comp.HatchToShut = !IsShut(ent);
        comp.PortToShut = comp.FittedPort is { } port && !TerminatingOrDeleted(port) && !IsShut(port);
        ShutEnds(ent);
        Activate(ent, TimeSpan.Zero);
        LeakFor(ent, leak);
    }

    /// <summary>Sets how long a torn passage still leaks, and tells those inside.</summary>
    private void LeakFor(Entity<WGDockingTubeComponent> ent, TimeSpan time)
    {
        ent.Comp.LeakUntil = _timing.CurTime + time;
        TellInside(ent, Loc.GetString("wg-docking-tube-leaking", ("seconds", Math.Max(1, (int) Math.Round(time.TotalSeconds)))));
    }

    /// <summary>
    /// Shuts the ends of a torn passage that haven't been shut yet: one can still be opening, or have someone in it. An end
    /// that has shut once is left to whoever opens it by hand.
    /// </summary>
    private void ShutEnds(Entity<WGDockingTubeComponent> ent)
    {
        if (ent.Comp.HatchToShut)
            TryShut(ent);

        if (ent.Comp.PortToShut && ent.Comp.FittedPort is { } port && !TerminatingOrDeleted(port))
            TryShut(port);
    }

    private void OnHatchMoved(Entity<WGDockingTubeComponent> ent, ref DoorStateChangedEvent args)
    {
        if (args.State == DoorState.Closed)
            ent.Comp.HatchToShut = false;
    }

    private void OnPortMoved(Entity<WGDockingTubePartComponent> ent, ref DoorStateChangedEvent args)
    {
        if (args.State == DoorState.Closed && ent.Comp.Tube is { } tube && TryComp<WGDockingTubeComponent>(tube, out var comp)
            && comp.FittedPort == ent.Owner)
            comp.PortToShut = false;
    }

    /// <summary>Lets some of a torn passage's air out to space, so that it is empty as it goes.</summary>
    private void Leak(Entity<WGDockingTubeComponent> ent, Mount mount)
    {
        var comp = ent.Comp;
        var left = comp.LeakUntil - _timing.CurTime;
        if (left <= TimeSpan.Zero)
        {
            GoneNow(ent);
            return;
        }

        comp.NextStep = _timing.CurTime + (left < comp.WatchTime ? left : comp.WatchTime);
        ShutEnds(ent);
        TryGetTanks(mount, comp.Sections.Count);
        var share = (float) Math.Min(1d, comp.WatchTime / left);
        foreach (var tank in _tanks)
        {
            tank.RemoveRatio(share);
        }
    }

    /// <summary>Someone in a torn passage pushes its port open. It opens to nobody at any other time.</summary>
    private void OnPartActivate(Entity<WGDockingTubePartComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex || ent.Comp.Tube is not { } tube || !TryComp<WGDockingTubeComponent>(tube, out var comp)
            || comp.State != WGDockingTubeState.Leaking || comp.FittedPort != ent.Owner)
            return;

        args.Handled = _doors.TryOpen(ent, user: args.User);
    }

    /// <summary>Tears the passage off at once, when there is no time or no hull left for it to leak.</summary>
    private void TearOff(Entity<WGDockingTubeComponent> ent, string message)
    {
        if (!_out.Contains(ent))
            return;

        if (ent.Comp.State != WGDockingTubeState.Leaking)
            AnnounceTear(ent, message);

        GoneNow(ent);
    }

    /// <summary>
    /// Takes a torn passage away: its pieces and floor are gone, and whoever and whatever was still in it is in space. The
    /// housing has to be welded before it goes out again.
    /// </summary>
    private void GoneNow(Entity<WGDockingTubeComponent> ent)
    {
        _audio.PlayPvs(_styles.GetStyle(ent).TearSound, Transform(ent).Coordinates);
        ent.Comp.Torn = true;
        Dismantle(ent);
        Burst(ent);
        Activate(ent, ent.Comp.WatchTime);
    }

    /// <summary>Shows the style's effect where the passage came off.</summary>
    private void Burst(Entity<WGDockingTubeComponent> ent)
    {
        if (_styles.GetStyle(ent).TearEffect is { } effect)
            SpawnAtPosition(effect, Transform(ent).Coordinates);
    }

    /// <summary>Tells everyone in and near a passage that it has torn, and logs it. Said at a spot, as the housing may be gone too.</summary>
    private void AnnounceTear(Entity<WGDockingTubeComponent> ent, string message)
    {
        var text = Loc.GetString(message);
        var coords = Transform(ent).Coordinates;
        _popup.PopupCoordinates(text, coords, OthersNear(ent, TellInside(ent, text)), true, PopupType.LargeCaution);
        _audio.PlayPvs(_styles.GetStyle(ent).TearSound, coords);
        _adminLog.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(ent):tube} was torn off ({message})");
    }

    /// <summary>Lets go of the other ship, by whatever it is held.</summary>
    private void CastOff(Entity<WGDockingTubeComponent> ent)
    {
        if (ent.Comp.Grip != null)
        {
            var ev = new WGDockingTubeCastOffEvent();
            RaiseLocalEvent(ent, ref ev);
        }

        UndockPort(ent.Comp);
    }

    private void UndockPort(WGDockingTubeComponent comp)
    {
        if (comp.FittedPort is { } port && TryComp<DockingComponent>(port, out var docking))
            _docking.Undock((port, docking));
    }

    /// <summary>Takes the passage in at once, with its air kept and what was in it moved into the ship.</summary>
    private void Stow(Entity<WGDockingTubeComponent> ent)
    {
        if (TryGetMount(ent, out var mount))
        {
            var inboard = _maps.GridTileToLocal(mount.Grid, mount.GridComp, InboardTile(mount));
            foreach (var uid in Inside(mount, 1, ent.Comp.Sections.Count))
            {
                var xform = Transform(uid);
                if (xform.Anchored)
                    _transform.Unanchor(uid, xform);
                _transform.SetCoordinates(uid, inboard);
            }

            if (!ent.Comp.Emptied)
                TakeAirBack(ent.Comp, mount);
        }

        Dismantle(ent);
        Activate(ent, ent.Comp.WatchTime);
    }

    /// <summary>The tile behind the hatch if there is room on it, else the hatch's own.</summary>
    private Vector2i InboardTile(Mount mount)
    {
        var behind = mount.Tile(-1);
        if (!HasFloor(mount.GridComp, behind))
            return mount.Base;

        foreach (var uid in _maps.GetAnchoredEntities(mount.Grid, mount.GridComp, behind))
        {
            if (TryComp<PhysicsComponent>(uid, out var body) && body is { CanCollide: true, Hard: true })
                return mount.Base;
        }

        return behind;
    }

    /// <summary>Undocks the port, deletes the pieces, takes up the floor and shuts the hatch.</summary>
    private void Dismantle(Entity<WGDockingTubeComponent> ent)
    {
        var comp = ent.Comp;
        CastOff(ent);

        var grids = new HashSet<EntityUid>();
        if (Transform(ent).GridUid is { } own)
            grids.Add(own);

        var parts = Parts(comp);
        comp.Sections.Clear();
        comp.FittedPort = null;
        comp.Strained = false;
        comp.Overloads = 0;
        comp.Emptied = false;
        comp.Stalled = false;
        comp.HatchToShut = false;
        comp.PortToShut = false;
        _out.Remove(ent);
        SetState(ent, WGDockingTubeState.Stowed);

        foreach (var part in parts)
        {
            if (Transform(part).GridUid is { } grid)
                grids.Add(grid);
            Del(part);
        }

        foreach (var grid in grids)
        {
            SweepFloor(grid);
        }

        _hatches.SetLocked(ent, true);
        TryShut(ent);
    }
}
