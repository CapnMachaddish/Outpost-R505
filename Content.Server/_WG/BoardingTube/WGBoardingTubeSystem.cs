using System.Numerics;
using Content.Server._WG.BoardingAction;
using Content.Server._WG.ColdStorage;
using Content.Server._WG.DockingTube;
using Content.Server._WG.NpcCrew;
using Content.Server._WG.SafeZones;
using Content.Server.Administration.Logs;
using Content.Server.Doors.Systems;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.BoardingTube;
using Content.Shared._WG.DockingTube;
using Content.Shared.Database;
using Content.Shared.Doors.Components;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Tools.Systems;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Dynamics.Joints;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.BoardingTube;

/// <summary>
/// Boarding tubes: a docking tube whose end latches on to the bare hull of another ship and cuts a hole a tile wide in it,
/// through up to two walls.
/// The grip is a joint of its own and no dock, so the two ships never jump as one. The ship it holds can shoot the passage,
/// fly off, jump or pry the clamp off from inside; the passage then tears like any other.
/// </summary>
public sealed partial class WGBoardingTubeSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private DoorSystem _doors = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedJointSystem _joints = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedToolSystem _tools = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGDockingTubeStyleSystem _styles = default!;
    [Dependency] private WGDockingTubeSystem _tubes = default!;
    [Dependency] private WGFtlDisruptionSystem _disruption = default!;
    [Dependency] private WGGridStasisSystem _stasis = default!;
    [Dependency] private WGSafeZoneSystem _zones = default!;

    private const string PryingQuality = "Prying";

    /// <summary>What a latch counts for with NPC crews and stations: a solid hit by a ship's weapon.</summary>
    private const float AttackDamage = 50f;

    /// <summary>Time after latching before the load on the grip counts, while the ships settle.</summary>
    private static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(2);

    private bool _enabled = true;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGBoardingTubeComponent, GetVerbsEvent<AlternativeVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGBoardingTubeComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGBoardingTubeComponent, WGDockingTubeCastOffEvent>(OnCastOff);
        SubscribeLocalEvent<WGBoardingTubeComponent, EntityTerminatingEvent>(OnTubeGone);
        SubscribeLocalEvent<WGBoardingMarkComponent, InteractUsingEvent>(OnMarkInteractUsing);
        SubscribeLocalEvent<WGBoardingMarkComponent, WGBoardingPryDoAfterEvent>(OnPried);
        SubscribeLocalEvent<WGBoardingMarkComponent, ExaminedEvent>(OnMarkExamined);
        Subs.CVar(_cfg, WGBoardingTubeCVars.Enabled, value => _enabled = value, true);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGBoardingTubeActiveComponent, WGBoardingTubeComponent, WGDockingTubeComponent>();
        while (query.MoveNext(out var uid, out _, out var comp, out var tube))
        {
            if (TerminatingOrDeleted(comp.Target))
            {
                Drop((uid, comp, tube));
                continue;
            }

            if (comp.Phase == WGBoardingPhase.Latching)
                PullIn((uid, comp, tube), now);

            if (now < comp.NextLook)
                continue;

            comp.NextLook = now + comp.LookTime;
            Look((uid, comp, tube), now);
        }
    }

    private void OnGetVerbs(Entity<WGBoardingTubeComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !args.CanComplexInteract || !TryComp<WGDockingTubeComponent>(ent, out var tube)
            || tube.State != WGDockingTubeState.Out || Transform(args.User).GridUid is not { } grid || grid != Transform(ent).GridUid)
            return;

        var user = args.User;
        var free = ent.Comp.Phase == WGBoardingPhase.None;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString(free ? "wg-boarding-tube-verb-latch" : "wg-boarding-tube-verb-let-go"),
            Priority = 6,
            Act = () =>
            {
                if (free)
                    TryLatch((ent, ent.Comp, tube), user);
                else
                    LetGo((ent, ent.Comp, tube), user);
            },
        });
    }

    private void OnExamined(Entity<WGBoardingTubeComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || ent.Comp.Phase == WGBoardingPhase.None)
            return;

        args.PushMarkup(ent.Comp.Phase switch
        {
            WGBoardingPhase.Latching => Loc.GetString("wg-boarding-tube-examine-latching"),
            WGBoardingPhase.Cutting => Loc.GetString("wg-boarding-tube-examine-cutting", ("percent", Percent(ent.Comp))),
            _ => Loc.GetString("wg-boarding-tube-examine-open"),
        });
    }

    private static int Percent(WGBoardingTubeComponent comp)
    {
        return comp.Need <= TimeSpan.Zero ? 0 : (int) Math.Min(99d, comp.Done / comp.Need * 100d);
    }

    /// <summary>Latches on to the hull in front of the passage and starts to cut. False, with the user told why, when it can't.</summary>
    public bool TryLatch(Entity<WGBoardingTubeComponent, WGDockingTubeComponent> ent, EntityUid? user = null)
    {
        var (uid, comp, tube) = ent;
        if (Transform(uid).GridUid is not { } own || comp.Phase != WGBoardingPhase.None || tube.State != WGDockingTubeState.Out
            || tube.FittedPort is not { } head)
            return false;

        if (OwnRefusal(uid, own) is { } mine)
            return Refuse(uid, user, mine);

        if (FindSpot(comp, own, head, out var spot) is { } nowhere)
            return Refuse(uid, user, nowhere);

        // Asked before anything about the other ship, so that trying is an offence whether or not it would have worked.
        if (_zones.RefusesBoarding(own, spot.Grid))
        {
            _adminLog.Add(LogType.Action, LogImpact.Medium,
                $"{ToPrettyString(user):player} tried to latch {ToPrettyString(uid):tube} on to {ToPrettyString(spot.Grid):target} in a safe zone");
            return Refuse(uid, user, Loc.GetString("wg-boarding-tube-refuse-zone"));
        }

        if (TargetRefusal(comp, own, spot.Grid) is { } theirs)
            return Refuse(uid, user, theirs);

        Latch(ent, own, head, spot);
        _adminLog.Add(LogType.Action, LogImpact.High,
            $"{ToPrettyString(user):player} latched {ToPrettyString(uid):tube} of {ToPrettyString(own):source} on to {ToPrettyString(spot.Wall):wall} of {ToPrettyString(spot.Grid):target}");
        return true;
    }

    private void Latch(Entity<WGBoardingTubeComponent, WGDockingTubeComponent> ent, EntityUid own, EntityUid head, Spot spot)
    {
        var (uid, comp, tube) = ent;
        var now = _timing.CurTime;
        var style = _styles.GetStyle(uid);
        var headXform = Transform(head);
        var outward = headXform.LocalRotation.ToWorldVec();
        var face = headXform.LocalPosition + outward / 2f;

        comp.Phase = WGBoardingPhase.Latching;
        comp.Target = spot.Grid;
        comp.Wall = spot.Wall;
        comp.Tile = spot.Tile;
        comp.Outside = spot.Outside;
        comp.Done = TimeSpan.Zero;
        comp.Walls = spot.Walls;
        comp.Through = 0;
        comp.First = spot.First;
        comp.Need = spot.Need;
        comp.LatchedAt = now;
        comp.NextLook = now + comp.LookTime;
        comp.NextNotice = now;
        comp.Seen.Clear();

        // It takes hold where the two are now, and is then drawn flush over a few seconds, so neither ship jumps.
        var ownTurn = _transform.GetWorldRotation(own);
        var turn = _transform.GetWorldRotation(spot.Grid) - ownTurn;
        var world = Vector2.Transform(face, _transform.GetWorldMatrix(own));
        comp.From = (Vector2.Transform(world, _transform.GetInvWorldMatrix(spot.Grid)), (float) turn.Theta);
        var flush = outward.ToAngle() + Math.PI - ((Vector2) spot.Outside).ToAngle();
        comp.To = ((Vector2) spot.Tile + new Vector2(0.5f, 0.5f) + (Vector2) spot.Outside / 2f,
            comp.From.Turn + (float) Angle.ShortestDistance(turn, flush).Theta);

        var joint = _joints.CreateWeldJoint(own, spot.Grid, $"wg-boarding-tube-{uid.Id}");
        joint.LocalAnchorA = face;
        joint.LocalAnchorB = comp.From.At;
        joint.ReferenceAngle = comp.From.Turn;
        joint.CollideConnected = true;
        if (TryComp<PhysicsComponent>(own, out var bodyA) && TryComp<PhysicsComponent>(spot.Grid, out var bodyB))
        {
            SharedJointSystem.LinearStiffness(0.5f, 2f, bodyA.FixturesMass, bodyB.FixturesMass, out var stiffness, out var damping);
            joint.Stiffness = stiffness;
            joint.Damping = damping;
        }

        comp.Mark = SpawnMark(uid, spot.Grid, comp, comp.InnerTile, WGDockingTubePiece.Cut, "WGBoardingTubeCut");
        EnsureComp<WGBoardingTubeActiveComponent>(uid);
        _tubes.SetGrip((uid, tube), joint, spot.Grid, comp.LatchTime + SettleTime);
        _stasis.Pin(spot.Grid, PinReason(uid));
        _stasis.Pin(own, PinReason(uid));
        _audio.PlayPvs(style.ClampSound, uid);
        _audio.PlayPvs(style.ClampSound, comp.Mark.Value);
        _popup.PopupEntity(Loc.GetString("wg-boarding-tube-latching"), uid, PopupType.Medium);
        SoundAlarm((uid, comp), style);

        var attack = new WGCrewHullHitEvent(spot.Grid, own, AttackDamage);
        RaiseLocalEvent(ref attack);
    }

    private static string PinReason(EntityUid tube) => $"boarding tube {tube}";

    /// <summary>Time a wall takes: longer for a tougher one, up to a limit.</summary>
    private static TimeSpan CutTime(WGBoardingTubeComponent comp, float health)
    {
        var time = comp.CutTime * Math.Max(1f, health / comp.CutHealth);
        return time < comp.MostCutTime ? time : comp.MostCutTime;
    }

    private EntityUid SpawnMark(EntityUid tube, EntityUid grid, WGBoardingTubeComponent comp, Vector2i tile, WGDockingTubePiece piece, EntProtoId proto)
    {
        // The cut faces into the ship, the collar out of it.
        var way = piece == WGDockingTubePiece.Collar ? (Vector2) comp.Outside : -(Vector2) comp.Outside;
        var mark = SpawnAttachedTo(proto, new EntityCoordinates(grid, (Vector2) tile + new Vector2(0.5f, 0.5f)), rotation: way.ToWorldAngle());
        EnsureComp<WGBoardingMarkComponent>(mark).Tube = tube;
        _styles.Fit(mark, tube, piece);
        return mark;
    }

    /// <summary>Draws the hull in its grip closer, a little every tick.</summary>
    private void PullIn(Entity<WGBoardingTubeComponent, WGDockingTubeComponent> ent, TimeSpan now)
    {
        var (uid, comp, tube) = ent;
        if (tube.Grip is not { } joint)
            return;

        var share = comp.LatchTime <= TimeSpan.Zero ? 1f : (float) Math.Clamp((now - comp.LatchedAt) / comp.LatchTime, 0d, 1d);
        joint.LocalAnchorB = Vector2.Lerp(comp.From.At, comp.To.At, share);
        joint.ReferenceAngle = comp.From.Turn + (comp.To.Turn - comp.From.Turn) * share;
        _physics.WakeBody(joint.BodyAUid);
        _physics.WakeBody(joint.BodyBUid);
        if (share < 1f)
            return;

        comp.Phase = WGBoardingPhase.Cutting;
        _tubes.SetCutting((uid, tube), true);
        if (comp.Mark is { } mark)
        {
            _styles.SetLook(mark, WGDockingTubeLook.Cutting);
            var style = _styles.GetStyle(uid);
            if (style.CutSound is { } sound)
                _audio.PlayPvs(sound, mark, sound.Params.WithLoop(true));
        }

        _popup.PopupEntity(Loc.GetString("wg-boarding-tube-cutting"), uid, PopupType.Medium);
        _adminLog.Add(LogType.Action, LogImpact.High, $"{ToPrettyString(uid):tube} started to cut into {ToPrettyString(comp.Target):target}");
    }

    /// <summary>Looks after a ship in its grip, twice a second.</summary>
    private void Look(Entity<WGBoardingTubeComponent, WGDockingTubeComponent> ent, TimeSpan now)
    {
        var (uid, comp, tube) = ent;
        if (!_enabled || comp.Target is not { } target || TerminatingOrDeleted(target) || Transform(target).MapUid != Transform(uid).MapUid)
        {
            Drop(ent);
            return;
        }

        // A hull cut in two between the clamp and the rest of the joint, or the wall's own floor shot away.
        if (comp.Mark is not { } mark || TerminatingOrDeleted(mark) || Transform(mark).GridUid != target
            || tube.Grip?.BodyAUid != Transform(uid).GridUid || !TryComp<MapGridComponent>(target, out var grid)
            || !_maps.TryGetTile(grid, comp.Tile, out var tile) || tile.IsEmpty
            || !_maps.TryGetTile(grid, comp.InnerTile, out var innerTile) || innerTile.IsEmpty
            || comp.Sleeve is { } sleeve && (TerminatingOrDeleted(sleeve) || Transform(sleeve).GridUid != target))
        {
            _tubes.Tear((uid, tube), "wg-docking-tube-torn-hit");
            return;
        }

        if (comp.Phase == WGBoardingPhase.Open)
        {
            WatchHole(ent, (target, grid));
            return;
        }

        if (now >= comp.NextNotice)
        {
            comp.NextNotice = now + comp.NoticeTime;
            FlagHelms(target, Loc.GetString("wg-boarding-tube-helm", ("side", SideName(comp.Outside))));
        }

        if (comp.Phase != WGBoardingPhase.Cutting)
            return;

        if (TerminatingOrDeleted(comp.Wall))
        {
            if (comp.Walls == 1)
                Breach(ent, target);
            else
                TakeOn(ent, (target, grid));
            return;
        }

        if (!this.IsPowered(uid, EntityManager))
            return;

        comp.Done += comp.LookTime;
        if (comp.Through + 1 < comp.Walls)
        {
            if (comp.Done >= comp.First)
                OpenOuter(ent, (target, grid));
        }
        else if (comp.Done >= comp.Need)
        {
            Breach(ent, target);
        }
    }

    /// <summary>
    /// The outer of two walls is through: a sleeve takes its place, the end of the passage stays shut and the cut goes on into
    /// the inner one, which still holds the air.
    /// </summary>
    private void OpenOuter(Entity<WGBoardingTubeComponent, WGDockingTubeComponent> ent, Entity<MapGridComponent> target)
    {
        var (uid, comp, _) = ent;
        var sleeve = SpawnMark(uid, target, comp, comp.Tile, WGDockingTubePiece.Collar, "WGBoardingTubeSleeve");
        comp.Sleeve = sleeve;
        foreach (var part in FindWall(target, comp.Tile, out _, out _))
        {
            Del(part);
        }

        comp.Through = 1;
        if (comp.Done < comp.First)
            comp.Done = comp.First;

        _styles.SetLook(sleeve, WGDockingTubeLook.Out);
        _audio.PlayPvs(_styles.GetStyle(uid).BreachSound, sleeve);
        TellBoarders(uid, "wg-boarding-tube-outer");
        _adminLog.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(uid):tube} cut through the outer wall of {ToPrettyString(target.Owner):target}");
        TakeOn(ent, target);
    }

    /// <summary>
    /// Finds what there is to cut now in the wall that is next, as either of two may be gone or another by then. Work done
    /// stays done. It lets go when something stands there that it can't cut.
    /// </summary>
    private void TakeOn(Entity<WGBoardingTubeComponent, WGDockingTubeComponent> ent, Entity<MapGridComponent> target)
    {
        var (uid, comp, _) = ent;
        var outer = comp.Through == 0;
        var tile = outer ? comp.Tile : comp.InnerTile;
        var parts = FindWall(target, tile, out var health, out var refusal);
        if (parts.Count > 0)
        {
            var time = CutTime(comp, health);
            comp.Wall = parts[0];
            comp.Need = outer ? comp.Need - comp.First + time : comp.First + time;
            if (outer)
                comp.First = time;
            return;
        }

        if (refusal != null || InTheWay(target, tile) != null)
        {
            _popup.PopupEntity(Loc.GetString("wg-boarding-tube-blocked"), uid, PopupType.MediumCaution);
            _audio.PlayPvs(_styles.GetStyle(uid).DenySound, uid);
            _adminLog.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(uid):tube} let go of {ToPrettyString(target.Owner):target}: something else stands in the way");
            Drop(ent);
        }
        else if (outer)
        {
            OpenOuter(ent, target);
        }
        else
        {
            Breach(ent, target);
        }
    }

    /// <summary>Shows a popup at the tube to the people on its own ship. The other crew has its alarm.</summary>
    private void TellBoarders(EntityUid tube, LocId message)
    {
        if (Transform(tube).GridUid is { } own)
            _popup.PopupEntity(Loc.GetString(message), tube, Filter.Empty().AddInGrid(own, EntityManager), true, PopupType.Medium);
    }

    /// <summary>The wall is through: it goes, the collar takes its place and the end of the passage opens on to it.</summary>
    private void Breach(Entity<WGBoardingTubeComponent, WGDockingTubeComponent> ent, EntityUid target)
    {
        var (uid, comp, tube) = ent;
        if (!TryComp<MapGridComponent>(target, out var grid) || tube.FittedPort is not { } head)
            return;

        // The collar first, so the air never finds the hole open.
        var cut = comp.Mark;
        comp.Mark = SpawnMark(uid, target, comp, comp.InnerTile, WGDockingTubePiece.Collar, comp.Walls == 1 ? "WGBoardingTubeCollar" : "WGBoardingTubeLiner");
        foreach (var part in FindWall((target, grid), comp.InnerTile, out _, out _))
        {
            Del(part);
        }

        if (cut is { } old)
            Del(old);

        comp.Phase = WGBoardingPhase.Open;
        comp.Wall = null;
        comp.Through = comp.Walls;
        _tubes.SetCutting((uid, tube), false);
        _styles.SetLook(comp.Mark.Value, WGDockingTubeLook.Out);
        if (TryComp<DoorComponent>(head, out var door))
        {
            // As with two docks: the end stands open, and stays airtight towards space.
            _doors.StartOpening(head, door);
            door.ChangeAirtight = false;
        }

        var style = _styles.GetStyle(uid);
        _audio.PlayPvs(style.BreachSound, comp.Mark.Value);
        TellBoarders(uid, "wg-boarding-tube-through");
        StopAlarm(target);
        Announce(target, Loc.GetString("wg-boarding-tube-pa-open", ("side", SideName(comp.Outside))));
        FlagHelms(target, Loc.GetString("wg-boarding-tube-helm-open", ("side", SideName(comp.Outside))));
        _adminLog.Add(LogType.Action, LogImpact.High, $"{ToPrettyString(uid):tube} cut through the hull of {ToPrettyString(target):target}");
    }

    /// <summary>Logs every player who comes through the hole, once.</summary>
    private void WatchHole(Entity<WGBoardingTubeComponent, WGDockingTubeComponent> ent, Entity<MapGridComponent> target)
    {
        for (var i = 0; i < ent.Comp1.Walls; i++)
        {
            foreach (var uid in _lookup.GetLocalEntitiesIntersecting(target, ent.Comp1.Tile - ent.Comp1.Outside * i, 0f, LookupFlags.Uncontained, target.Comp))
            {
                if (HasComp<ActorComponent>(uid) && ent.Comp1.Seen.Add(uid))
                    _adminLog.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(uid):player} is in the hole {ToPrettyString(ent.Owner):tube} cut in {ToPrettyString(target.Owner):target}");
            }
        }
    }

    /// <summary>Lets go of the ship without tearing the passage. A hole it has cut stays.</summary>
    public void LetGo(Entity<WGBoardingTubeComponent, WGDockingTubeComponent> ent, EntityUid? user = null)
    {
        if (ent.Comp1.Phase == WGBoardingPhase.None)
            return;

        _popup.PopupEntity(Loc.GetString("wg-boarding-tube-released"), ent, PopupType.Medium);
        _adminLog.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(user):player} had {ToPrettyString(ent.Owner):tube} let go of {ToPrettyString(ent.Comp1.Target):target}");
        Drop(ent);
    }

    /// <summary>The passage is torn, taken in or gone, and has to let go first.</summary>
    private void OnCastOff(Entity<WGBoardingTubeComponent> ent, ref WGDockingTubeCastOffEvent args)
    {
        if (TryComp<WGDockingTubeComponent>(ent, out var tube))
            Drop((ent, ent.Comp, tube));
    }

    /// <summary>However a housing goes, with its ship or without, what it has done to the other ship is taken off.</summary>
    private void OnTubeGone(Entity<WGBoardingTubeComponent> ent, ref EntityTerminatingEvent args)
    {
        if (TryComp<WGDockingTubeComponent>(ent, out var tube))
            Drop((ent, ent.Comp, tube));
    }

    /// <summary>Lets go and clears up after itself on both ships.</summary>
    private void Drop(Entity<WGBoardingTubeComponent, WGDockingTubeComponent> ent)
    {
        var (uid, comp, tube) = ent;
        if (comp.Phase == WGBoardingPhase.None)
            return;

        comp.Phase = WGBoardingPhase.None;
        if (tube.Grip is { } joint)
            _joints.RemoveJoint(joint);

        if (comp.Mark is { } mark && !TerminatingOrDeleted(mark))
            Del(mark);

        if (comp.Sleeve is { } sleeve && !TerminatingOrDeleted(sleeve))
            Del(sleeve);

        if (comp.Target is { } target && !TerminatingOrDeleted(target))
        {
            EnsureComp<WGBoardingRestComponent>(target).Until = _timing.CurTime + comp.Rest;
            StopAlarm(target);
            _stasis.Unpin(target, PinReason(uid));
        }

        comp.Mark = null;
        comp.Sleeve = null;
        comp.Wall = null;
        comp.Target = null;
        comp.Seen.Clear();
        if (Transform(uid).GridUid is { } own)
            _stasis.Unpin(own, PinReason(uid));

        if (TerminatingOrDeleted(uid))
        {
            tube.Grip = null;
            tube.GripGrid = null;
            return;
        }

        if (tube.FittedPort is { } head && !TerminatingOrDeleted(head) && TryComp<DoorComponent>(head, out var door))
        {
            door.ChangeAirtight = true;
            if (door.State == DoorState.Open)
                _doors.TryClose(head, door);
        }

        RemCompDeferred<WGBoardingTubeActiveComponent>(uid);
        _tubes.SetGrip((uid, tube), null, null);
    }

    private void OnMarkExamined(Entity<WGBoardingMarkComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || !TryComp<WGBoardingTubeComponent>(ent.Comp.Tube, out var comp))
            return;

        args.PushMarkup(comp.Phase == WGBoardingPhase.Open
            ? Loc.GetString("wg-boarding-tube-mark-open")
            : Loc.GetString("wg-boarding-tube-mark-cutting", ("percent", Percent(comp))));
        args.PushMarkup(Loc.GetString("wg-boarding-tube-mark-pry"));
    }

    private void OnMarkInteractUsing(Entity<WGBoardingMarkComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !_tools.HasQuality(args.Used, PryingQuality) || !TryComp<WGBoardingTubeComponent>(ent.Comp.Tube, out var comp)
            || Transform(args.User).GridUid != Transform(ent).GridUid)
            return;

        args.Handled = _tools.UseTool(args.Used, args.User, ent, (float) comp.PryTime.TotalSeconds, new[] { PryingQuality },
            new WGBoardingPryDoAfterEvent());
        if (args.Handled)
            _popup.PopupEntity(Loc.GetString("wg-boarding-tube-prying"), ent, PopupType.MediumCaution);
    }

    private void OnPried(Entity<WGBoardingMarkComponent> ent, ref WGBoardingPryDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || ent.Comp.Tube is not { } tube || !TryComp<WGDockingTubeComponent>(tube, out var comp))
            return;

        args.Handled = true;
        _adminLog.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(args.User):player} pried {ToPrettyString(tube):tube} off");
        _tubes.Tear((tube, comp), "wg-boarding-tube-torn-pried");
    }

    /// <summary>Says why something wasn't done. Always false.</summary>
    private bool Refuse(EntityUid tube, EntityUid? user, string reason)
    {
        if (user is { } asking)
            _popup.PopupEntity(reason, tube, asking, PopupType.MediumCaution);
        else
            _popup.PopupEntity(reason, tube, PopupType.MediumCaution);

        _audio.PlayPvs(_styles.GetStyle(tube).DenySound, tube);
        return false;
    }
}
