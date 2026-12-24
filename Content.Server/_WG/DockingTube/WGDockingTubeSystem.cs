using System.Linq;
using Content.Server.Administration.Logs;
using Content.Server.Power.EntitySystems;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Events;
using Content.Server.Shuttles.Systems;
using Content.Shared._WG.DockingTube;
using Content.Shared._WG.ShipAccess;
using Content.Shared.Construction.Components;
using Content.Shared.Database;
using Content.Shared.DeviceLinking.Events;
using Content.Shared.Doors;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Rejuvenate;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Content.Shared.Tiles;
using Content.Shared.Tools.Systems;
using Content.Shared.Verbs;
using Content.Shared.Wires;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server._WG.DockingTube;

/// <summary>
/// Docking tubes: runs a passage out from a hatch in the hull and takes it back in, a tile at a time. The passage is
/// made of the ship's own tiles and ends in an ordinary docking port, which rides at its front all the way. It tears when it
/// is hit, pulled or jumped with.
/// </summary>
public sealed partial class WGDockingTubeSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private DockingSystem _docking = default!;
    [Dependency] private ShuttleConsoleSystem _consoles = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoorSystem _doors = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedToolSystem _tools = default!;
    [Dependency] private WGDockingHatchSystem _hatches = default!;
    [Dependency] private WGDockingTubeStyleSystem _styles = default!;
    [Dependency] private WGShipAccessSystem _access = default!;

    private const string WeldingQuality = "Welding";

    /// <summary>Every housing with at least one tile of passage out.</summary>
    private readonly HashSet<EntityUid> _out = new();

    private readonly List<Entity<WGDockingTubeComponent>> _due = new();

    /// <summary>Set when a port was fitted or has gone, which open docking screens aren't told of.</summary>
    private bool _portsChanged;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGDockingTubeComponent, GetVerbsEvent<AlternativeVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGDockingTubeComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGDockingTubeComponent, SignalReceivedEvent>(OnSignal);
        SubscribeLocalEvent<WGDockingTubeComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<WGDockingTubeComponent, WGDockingTubeRepairDoAfterEvent>(OnRepaired);
        SubscribeLocalEvent<WGDockingTubeComponent, UnanchorAttemptEvent>(OnUnanchorAttempt);
        SubscribeLocalEvent<WGDockingTubeComponent, AttemptChangePanelEvent>(OnPanelAttempt);
        SubscribeLocalEvent<WGDockingTubeComponent, LinkAttemptEvent>(OnLinkAttempt);
        SubscribeLocalEvent<WGDockingTubeComponent, RejuvenateEvent>(OnRejuvenate);
        SubscribeLocalEvent<WGDockingTubePartComponent, DockEvent>(OnDocked);
        SubscribeLocalEvent<WGDockingTubePartComponent, UndockEvent>(OnUndocked);
        SubscribeLocalEvent<WGDockingTubeComponent, DoorStateChangedEvent>(OnHatchMoved);
        SubscribeLocalEvent<WGDockingTubePartComponent, DoorStateChangedEvent>(OnPortMoved);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        InitializeTearing();
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _out.Clear();
        _sweep.Clear();
        _checkAll = false;
        _portsChanged = false;
        _spooling.Clear();
        _jumping.Clear();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        CheckBroken();
        CheckJumps();

        var now = _timing.CurTime;
        _due.Clear();
        var query = EntityQueryEnumerator<WGDockingTubeActiveComponent, WGDockingTubeComponent>();
        while (query.MoveNext(out var uid, out _, out var comp))
        {
            if (now >= comp.NextStep)
                _due.Add((uid, comp));
        }

        foreach (var tube in _due)
        {
            if (!TerminatingOrDeleted(tube))
                Step(tube);
        }

        if (!_portsChanged)
            return;

        _portsChanged = false;
        _consoles.WGForgetDocks();
        _consoles.RefreshShuttleConsoles();
    }

    /// <summary>Whether any docking tube of a grid is out, wholly or partly.</summary>
    public bool IsOut(EntityUid grid)
    {
        return _out.Any(uid => Transform(uid).GridUid == grid);
    }

    /// <summary>Starts running the passage out. False, with the user told why, when it can't.</summary>
    public bool TryExtend(Entity<WGDockingTubeComponent> ent, EntityUid? user = null)
    {
        if (ent.Comp.State != WGDockingTubeState.Stowed)
            return Refuse(ent, user, Loc.GetString("wg-docking-tube-refuse-already-out"));

        if (ExtendRefusal(ent) is { } reason)
            return Refuse(ent, user, reason);

        ent.Comp.Emptied = false;
        ent.Comp.Pushes = 0;
        ent.Comp.HullBeside = null;
        SetState(ent, WGDockingTubeState.Extending);
        Activate(ent, TimeSpan.Zero);
        Say(ent, Loc.GetString("wg-docking-tube-extending"));
        if (user != null)
            _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(user.Value):player} extended {ToPrettyString(ent):tube}");
        return true;
    }

    /// <summary>
    /// Starts taking the passage in. False, with the user told why, when it is docked, or someone or something is in it.
    /// </summary>
    public bool TryRetract(Entity<WGDockingTubeComponent> ent, EntityUid? user = null)
    {
        var comp = ent.Comp;
        if (comp.State is WGDockingTubeState.Stowed or WGDockingTubeState.Retracting)
            return Refuse(ent, user, Loc.GetString("wg-docking-tube-refuse-not-out"));

        if (comp.State == WGDockingTubeState.Leaking)
            return Refuse(ent, user, Loc.GetString("wg-docking-tube-refuse-leaking"));

        if (!this.IsPowered(ent, EntityManager))
            return Refuse(ent, user, Loc.GetString("wg-docking-tube-refuse-power"));

        if (RetractRefusal(ent) is { } reason)
            return Refuse(ent, user, reason);

        _hatches.SetLocked(ent, true);
        if (!TryShut(ent))
        {
            _hatches.SetLocked(ent, comp.State != WGDockingTubeState.Out);
            return Refuse(ent, user, Loc.GetString("wg-docking-tube-refuse-hatch"));
        }

        SetState(ent, WGDockingTubeState.Retracting);
        Activate(ent, TimeSpan.Zero);
        Say(ent, Loc.GetString("wg-docking-tube-retracting"));
        if (user != null)
            _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(user.Value):player} retracted {ToPrettyString(ent):tube}");
        return true;
    }

    /// <summary>Why a stowed passage can't go out at all, or null. What stands in its way is looked at tile by tile.</summary>
    private string? ExtendRefusal(Entity<WGDockingTubeComponent> ent)
    {
        if (ent.Comp.Torn)
            return Loc.GetString("wg-docking-tube-refuse-torn");

        if (!this.IsPowered(ent, EntityManager))
            return Loc.GetString("wg-docking-tube-refuse-power");

        // An open panel is the first step of taking the housing apart.
        if (TryComp<WiresPanelComponent>(ent, out var panel) && panel.Open)
            return Loc.GetString("wg-docking-tube-refuse-panel");

        if (!TryGetMount(ent, out var mount))
            return Loc.GetString("wg-docking-tube-refuse-unbolted");

        // On a planet the ground is a grid of its own, and there is air outside.
        if (Transform(mount.Grid).MapUid is not { } map || HasComp<MapGridComponent>(map))
            return Loc.GetString("wg-docking-tube-refuse-planet");

        if (TryComp<FTLComponent>(mount.Grid, out var ftl) && ftl.State is FTLState.Starting or FTLState.Travelling or FTLState.Arriving)
            return Loc.GetString("wg-docking-tube-refuse-jump");

        var floor = new FloorTileAttemptEvent();
        RaiseLocalEvent(mount.Grid, ref floor);
        if (floor.Cancelled || TryComp<ProtectedGridComponent>(mount.Grid, out var guarded) && guarded.PreventFloorPlacement)
            return Loc.GetString("wg-docking-tube-refuse-protected");

        return IsShut(ent) ? null : Loc.GetString("wg-docking-tube-refuse-hatch");
    }

    /// <summary>Why the passage can't come in right now, or null.</summary>
    private string? RetractRefusal(Entity<WGDockingTubeComponent> ent)
    {
        if (!TryGetMount(ent, out var mount))
            return Loc.GetString("wg-docking-tube-refuse-unbolted");

        if (IsDocked(ent.Comp))
            return Loc.GetString("wg-docking-tube-refuse-docked");

        if (FirstInside(mount, 1, ent.Comp.Sections.Count) is { } what)
            return Loc.GetString("wg-docking-tube-refuse-inside", ("what", what));

        return ent.Comp.HullBeside is { } before && CountHullBeside(mount, ent.Comp.Sections.Count) > before
            ? Loc.GetString("wg-docking-tube-refuse-built-on")
            : null;
    }

    private void Step(Entity<WGDockingTubeComponent> ent)
    {
        var comp = ent.Comp;
        comp.NextStep = _timing.CurTime + comp.StepTime;
        if (comp.State == WGDockingTubeState.Stowed)
        {
            // Only left active to get the hatch shut after a tear.
            if (TryShut(ent) && IsShut(ent))
                RemComp<WGDockingTubeActiveComponent>(ent);
            return;
        }

        if (!TryGetMount(ent, out var mount))
        {
            // Without a hull under it nothing has gone out yet, or the next check tears it off.
            _checkAll = true;
            if (comp.Sections.Count == 0)
                SetState(ent, WGDockingTubeState.Stowed);
            return;
        }

        if (comp.State == WGDockingTubeState.Leaking)
        {
            Leak(ent, mount);
            return;
        }

        if (comp.State == WGDockingTubeState.Out)
        {
            Watch(ent);
            return;
        }

        if (!this.IsPowered(ent, EntityManager))
        {
            LetGo(ent);
            StopLoops(ent);
            return;
        }

        StartLoops(ent);
        switch (comp.State)
        {
            case WGDockingTubeState.Extending:
                ExtendStep(ent, mount);
                break;
            case WGDockingTubeState.Filling:
                comp.NextStep = _timing.CurTime + comp.FillTime;
                if (Fill(comp, mount) || --comp.PulsesLeft <= 0)
                    Open(ent, mount);
                break;
            case WGDockingTubeState.Retracting:
                RetractStep(ent, mount);
                break;
        }
    }

    private void ExtendStep(Entity<WGDockingTubeComponent> ent, Mount mount)
    {
        var comp = ent.Comp;
        var next = comp.Sections.Count + 1;

        // An outage can hold it here until after its ship has jumped or landed.
        if (comp.Sections.Count == 0 && ExtendRefusal(ent) is { } reason)
        {
            SetState(ent, WGDockingTubeState.Stowed);
            Refuse(ent, null, reason);
            return;
        }

        if (next > comp.Reach)
        {
            Close(ent, mount);
            return;
        }

        if (FindBlocker(mount, mount.Tile(next)) is { } blocker)
        {
            StopShort(ent, mount, blocker);
            return;
        }

        if (FindLoose(mount, mount.Tile(next)) is { Count: > 0 } loose)
        {
            var stuck = FindStuck(mount, next, loose);
            if (stuck == null && comp.Pushes >= comp.PushTries)
                stuck = loose[0];

            if (stuck is { } thing)
            {
                StopShort(ent, mount, Loc.GetString("wg-docking-tube-what-stuck", ("what", Describe(thing))));
                return;
            }

            comp.Pushes++;
            Push(ent, mount, next, loose);
            comp.NextStep = _timing.CurTime + comp.PushTime;
            return;
        }

        LetGo(ent);
        AddSection(ent, mount, next);
        _audio.PlayPvs(_styles.GetStyle(ent).StepSound, ent);
        if (next >= comp.Reach)
        {
            Close(ent, mount);
            return;
        }

        // Gives what stands on the next tile the whole step to get clear.
        if (FindBlocker(mount, mount.Tile(next + 1)) == null && FindLoose(mount, mount.Tile(next + 1)) is { Count: > 0 } ahead
            && FindStuck(mount, next + 1, ahead) == null)
            Push(ent, mount, next + 1, ahead);
    }

    /// <summary>Ends the passage where it is, as it can't go on.</summary>
    private void StopShort(Entity<WGDockingTubeComponent> ent, Mount mount, string blocker)
    {
        if (ent.Comp.Sections.Count == 0)
        {
            SetState(ent, WGDockingTubeState.Stowed);
            RemComp<WGDockingTubeActiveComponent>(ent);
            Refuse(ent, null, Loc.GetString("wg-docking-tube-blocked", ("what", blocker)));
            return;
        }

        Say(ent, Loc.GetString("wg-docking-tube-stopped-short", ("what", blocker), ("tiles", ent.Comp.Sections.Count)));
        Close(ent, mount);
    }

    /// <summary>Ends the passage at the length it has and starts letting air in.</summary>
    private void Close(Entity<WGDockingTubeComponent> ent, Mount mount)
    {
        var comp = ent.Comp;
        comp.Emptied = false;
        comp.HullBeside = CountHullBeside(mount, comp.Sections.Count);
        comp.PulsesLeft = comp.FillPulses;
        SetState(ent, WGDockingTubeState.Filling);
    }

    /// <summary>Frees the hatch once the passage has its air.</summary>
    private void Open(Entity<WGDockingTubeComponent> ent, Mount mount)
    {
        SetState(ent, WGDockingTubeState.Out);
        _hatches.SetLocked(ent, false);
        var thin = PassagePressure(mount, ent.Comp.Sections.Count) < ThinAir;
        Say(ent, Loc.GetString(thin ? "wg-docking-tube-out-thin" : "wg-docking-tube-out"));
        // Undocked while it filled, its port may still be held open by someone.
        if (!IsDocked(ent.Comp) && ent.Comp.FittedPort is { } port && IsShut(port))
            RemComp<WGDockingTubeActiveComponent>(ent);
    }

    private void RetractStep(Entity<WGDockingTubeComponent> ent, Mount mount)
    {
        var comp = ent.Comp;
        if (!IsShut(ent))
        {
            if (TryComp<DoorComponent>(ent, out var hatch) && hatch.State == DoorState.Closing)
                return;

            // Someone stepped into the hatch as it shut.
            StayOut(ent, Loc.GetString("wg-docking-tube-refuse-hatch"));
            return;
        }

        if (!comp.Emptied)
        {
            // With both ends shut nobody can get in any more, so this look is the one that counts.
            if (RetractRefusal(ent) is { } reason)
            {
                StayOut(ent, reason);
                return;
            }

            TakeAirBack(comp, mount);
            comp.Emptied = true;
        }

        var last = comp.Sections.Count;
        if (last > 0 && FirstInside(mount, Math.Max(1, last - 1), last) is { } what)
        {
            comp.HullBeside = null;
            SetState(ent, WGDockingTubeState.Extending);
            Refuse(ent, null, Loc.GetString("wg-docking-tube-retract-stopped", ("what", what)));
            return;
        }

        if (last > 0)
        {
            RemoveLastSection(ent, mount);
            _audio.PlayPvs(_styles.GetStyle(ent).StepSound, ent);
        }

        if (comp.Sections.Count > 0)
            return;

        SetState(ent, WGDockingTubeState.Stowed);
        RemComp<WGDockingTubeActiveComponent>(ent);
        Say(ent, Loc.GetString("wg-docking-tube-stowed"));
    }

    /// <summary>Calls off a retract that hasn't moved anything yet.</summary>
    private void StayOut(Entity<WGDockingTubeComponent> ent, string reason)
    {
        SetState(ent, WGDockingTubeState.Out);
        _hatches.SetLocked(ent, false);
        Refuse(ent, null, reason);
    }

    private void OnDocked(Entity<WGDockingTubePartComponent> ent, ref DockEvent args)
    {
        if (ent.Comp.Tube is not { } tube || !TryComp<WGDockingTubeComponent>(tube, out var comp))
            return;

        comp.Strained = false;
        comp.Overloads = 0;
        comp.Settled = false;
        comp.WatchFrom = _timing.CurTime + comp.DockGrace;
        if (comp.State == WGDockingTubeState.Out)
            Activate((tube, comp), comp.WatchTime);
        else if (comp.State is WGDockingTubeState.Extending or WGDockingTubeState.Retracting && TryGetMount(tube, out var mount))
        {
            // The port is there while it moves, so a pilot can catch it on the way. It stays at the length it has then.
            Close((tube, comp), mount);
        }
    }

    private void OnUndocked(Entity<WGDockingTubePartComponent> ent, ref UndockEvent args)
    {
        // Left active until its door has shut, which it can't while someone stands in it.
        if (ent.Comp.Tube is { } tube && TryComp<WGDockingTubeComponent>(tube, out var comp) && comp.State == WGDockingTubeState.Out)
            Activate((tube, comp), comp.WatchTime);
    }

    private void OnGetVerbs(Entity<WGDockingTubeComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        // Only from aboard: nobody works it from outside the hull.
        if (!args.CanAccess || !args.CanInteract || !args.CanComplexInteract
            || Transform(args.User).GridUid is not { } grid || grid != Transform(ent).GridUid)
            return;

        var user = args.User;
        var stowed = ent.Comp.State == WGDockingTubeState.Stowed;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString(stowed ? "wg-docking-tube-verb-extend" : "wg-docking-tube-verb-retract"),
            Priority = 5,
            Act = () =>
            {
                if (stowed)
                    TryExtend(ent, user);
                else
                    TryRetract(ent, user);
            },
        });
    }

    private void OnSignal(Entity<WGDockingTubeComponent> ent, ref SignalReceivedEvent args)
    {
        var stowed = ent.Comp.State == WGDockingTubeState.Stowed;
        if (args.Port == ent.Comp.ExtendPort && stowed || args.Port == ent.Comp.TogglePort && stowed)
            TryExtend(ent);
        else if (args.Port == ent.Comp.RetractPort && !stowed || args.Port == ent.Comp.TogglePort)
            TryRetract(ent);
    }

    private void OnExamined(Entity<WGDockingTubeComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        var state = ent.Comp.State switch
        {
            WGDockingTubeState.Leaking => "wg-docking-tube-examine-leaking",
            WGDockingTubeState.Stowed when ent.Comp.Torn => "wg-docking-tube-examine-torn",
            WGDockingTubeState.Stowed => "wg-docking-tube-examine-stowed",
            WGDockingTubeState.Out => "wg-docking-tube-examine-out",
            WGDockingTubeState.Filling => "wg-docking-tube-examine-filling",
            _ => "wg-docking-tube-examine-moving",
        };
        args.PushMarkup(Loc.GetString(state));
    }

    private void OnInteractUsing(Entity<WGDockingTubeComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !ent.Comp.Torn || ent.Comp.State != WGDockingTubeState.Stowed || !_tools.HasQuality(args.Used, WeldingQuality))
            return;

        args.Handled = _tools.UseTool(args.Used, args.User, ent, (float) ent.Comp.RepairTime.TotalSeconds, WeldingQuality,
            new WGDockingTubeRepairDoAfterEvent(), ent.Comp.RepairFuel);
    }

    private void OnRepaired(Entity<WGDockingTubeComponent> ent, ref WGDockingTubeRepairDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || !ent.Comp.Torn)
            return;

        args.Handled = true;
        ent.Comp.Torn = false;
        Dress(ent);
        _popup.PopupEntity(Loc.GetString("wg-docking-tube-repaired"), ent, args.User);
    }

    private void OnRejuvenate(Entity<WGDockingTubeComponent> ent, ref RejuvenateEvent args)
    {
        ent.Comp.Torn = ent.Comp.State == WGDockingTubeState.Leaking;
        Dress(ent);
    }

    private void OnUnanchorAttempt(Entity<WGDockingTubeComponent> ent, ref UnanchorAttemptEvent args)
    {
        if (ent.Comp.State == WGDockingTubeState.Stowed)
            return;

        args.Cancel();
        _popup.PopupEntity(Loc.GetString("wg-docking-tube-refuse-unanchor"), ent, args.User);
    }

    /// <summary>The panel stays shut while the passage is out, so nobody takes the housing apart behind it.</summary>
    private void OnPanelAttempt(Entity<WGDockingTubeComponent> ent, ref AttemptChangePanelEvent args)
    {
        if (args.Cancelled || args.Open || ent.Comp.State == WGDockingTubeState.Stowed)
            return;

        args.Cancelled = true;
        if (args.User is { } user)
            _popup.PopupEntity(Loc.GetString("wg-docking-tube-refuse-panel-out"), ent, user);
    }

    /// <summary>
    /// Only someone aboard, or who manages the ship, links a button or signaller to it: its outer side is in reach from
    /// space and from a ship docked to it.
    /// </summary>
    private void OnLinkAttempt(Entity<WGDockingTubeComponent> ent, ref LinkAttemptEvent args)
    {
        if (args.User is { } user && !IsAboard(user, ent) && !(Transform(ent).GridUid is { } grid && _access.CanManage(user, grid)))
            args.Cancel();
    }

    /// <summary>Has it stepped after a delay, but never before its last step has run its time.</summary>
    private void Activate(Entity<WGDockingTubeComponent> ent, TimeSpan delay)
    {
        var next = _timing.CurTime + delay;
        if (ent.Comp.NextStep < next)
            ent.Comp.NextStep = next;

        EnsureComp<WGDockingTubeActiveComponent>(ent);
    }

    private bool IsDocked(WGDockingTubeComponent comp)
    {
        return comp.FittedPort is { } port && TryComp<DockingComponent>(port, out var docking) && docking.Docked;
    }

    private bool IsShut(EntityUid door)
    {
        return !TryComp<DoorComponent>(door, out var comp) || comp.State is DoorState.Closed or DoorState.Denying or DoorState.Welded;
    }

    /// <summary>Has a door shut if it isn't. False when it can't: someone stands in it, or it is still opening.</summary>
    private bool TryShut(EntityUid door)
    {
        if (IsShut(door) || !TryComp<DoorComponent>(door, out var comp) || comp.State == DoorState.Closing)
            return true;

        return comp.State == DoorState.Open && _doors.TryClose(door, comp);
    }

    private void Say(EntityUid tube, string message)
    {
        _popup.PopupEntity(message, tube, PopupType.Medium);
    }

    /// <summary>Says why something wasn't done: to the user, or to everyone near when nobody in particular asked. Always false.</summary>
    private bool Refuse(Entity<WGDockingTubeComponent> ent, EntityUid? user, string reason)
    {
        if (user is { } asking)
            _popup.PopupEntity(reason, ent, asking, PopupType.MediumCaution);
        else
            _popup.PopupEntity(reason, ent, PopupType.MediumCaution);

        _audio.PlayPvs(_styles.GetStyle(ent).DenySound, ent);
        return false;
    }
}
