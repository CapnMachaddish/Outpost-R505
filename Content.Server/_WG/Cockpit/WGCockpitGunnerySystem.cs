using System.Linq;
using System.Numerics;
using Content.Server._Mono.FireControl;
using Content.Server._WG.CombatConsole;
using Content.Server.Power.EntitySystems;
using Content.Server.Shuttles.Components;
using Content.Shared._Mono.FireControl;
using Content.Shared._WG.Cockpit;
using Content.Shared._WG.ShipCombat;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.ActionBlocker;
using Content.Shared.Interaction;
using Content.Shared.Shuttles.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.UserInterface;
using Robust.Server.GameObjects;
using Robust.Shared.Enums;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cockpit;

/// <summary>Links a seated cockpit pilot to a reachable, authorized gunnery console without opening another window.</summary>
public sealed partial class WGCockpitGunnerySystem : EntitySystem
{
    [Dependency] private SharedWGCockpitSystem _cockpit = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private FireControlSystem _fireControl = default!;
    [Dependency] private WGCombatConsoleSystem _combat = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedStationAiSystem _stationAi = default!;
    [Dependency] private IGameTiming _timing = default!;
    private readonly Dictionary<EntityUid, Session> _sessions = new();
    private float _accumulator;

    /// <summary>One pilot's gun link; Controlling means the pilot has GUNS open or weapons selected and may command them.</summary>
    private sealed class Session(EntityUid helm)
    {
        public readonly EntityUid Helm = helm;
        public EntityUid? Console;
        public bool Controlling;
        public bool SentState;
        public EntityUid? SentConsole;
        public FireControlConsoleBoundInterfaceState? State;
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerDetachedEvent>(args =>
        {
            if (_sessions.TryGetValue(args.Entity, out var session))
                EndSession(args.Entity, session);
        });
        Subs.BuiEvents<ShuttleConsoleComponent>(ShuttleConsoleUiKey.Key, subs =>
        {
            subs.Event<WGCockpitGunnerySessionMessage>(OnSession);
            subs.Event<WGCockpitGunneryCommandMessage>(OnCommand);
        });
    }

    private void OnSession(Entity<ShuttleConsoleComponent> ent, ref WGCockpitGunnerySessionMessage args) =>
        SetSession(args.Actor, ent, args.Active, args.Controlling);

    private void OnCommand(Entity<ShuttleConsoleComponent> ent, ref WGCockpitGunneryCommandMessage args) =>
        TryCommand(args.Actor, ent, args.Console, args.Command);

    /// <summary>
    /// Starts a validated helm session, updates the pilot's request on an existing one, or releases only the requesting
    /// helm's link. Returns whether the link may be used now.
    /// </summary>
    /// <remarks>
    /// The client sends its request only when it changes, so an existing session takes it even while the pilot is
    /// briefly ineligible; dropping it left the pilot holding guns the server would not fire.
    /// </remarks>
    public bool SetSession(EntityUid actor, EntityUid helm, bool active, bool controlling = false)
    {
        if (!active)
        {
            if (_sessions.TryGetValue(actor, out var previous) && previous.Helm == helm)
                EndSession(actor, previous);
            return true;
        }
        var existing = _sessions.TryGetValue(actor, out var session) && session.Helm == helm;
        if (existing ? !IsSubscribed(actor, helm) : !CanMaintainSession(actor, helm))
            return false;
        if (!existing)
        {
            if (session != null)
                EndSession(actor, session);
            _sessions[actor] = session = new Session(helm);
            CaptureCamera(actor, helm);
        }
        session!.Controlling = controlling;
        Refresh(actor, session);
        return CanMaintainSession(actor, helm);
    }

    /// <summary>Returns a linked console only while the complete authorization still holds.</summary>
    public EntityUid? GetConsole(EntityUid actor) =>
        _sessions.TryGetValue(actor, out var session) && session.Console is { } console &&
        CanUseHelm(actor, session.Helm) && CanUseConsole(actor, session.Helm, console)
            ? console : null;

    /// <summary>Returns the console linked through this helm only while the complete authorization still holds.</summary>
    public EntityUid? GetConsole(EntityUid actor, EntityUid helm) =>
        _sessions.TryGetValue(actor, out var session) && session.Helm == helm ? GetConsole(actor) : null;

    /// <summary>Every pilot's helm and linked console, for telemetry sent through the helm without repeating authorization.</summary>
    public IEnumerable<(EntityUid Actor, EntityUid Helm, EntityUid Console)> Links()
    {
        foreach (var (actor, session) in _sessions)
        {
            if (session.Console is { } console)
                yield return (actor, session.Helm, console);
        }
    }

    /// <summary>Rechecks the seat, live helm subscription, reach, access and server ownership for every command.</summary>
    public bool CanOperate(EntityUid actor, EntityUid console) => Operates(actor, console, remembered: false);

    private bool Operates(EntityUid actor, EntityUid console, bool remembered) =>
        _sessions.TryGetValue(actor, out var session) && session.Console == console && session.Controlling &&
        CanUseHelm(actor, session.Helm, remembered) && CanUseConsole(actor, session.Helm, console, remembered);

    /// <summary>Lets existing gunnery telemetry and NPC handoff recognize authorized cockpit operators.</summary>
    public IEnumerable<EntityUid> GetActors(EntityUid console)
    {
        foreach (var actor in _sessions.Keys)
        {
            if (Operates(actor, console, remembered: true))
                yield return actor;
        }
    }

    /// <summary>Identifies telemetry subscribers without repeating physical authorization for a shared snapshot.</summary>
    public bool HasViewers(EntityUid console) => _sessions.Values.Any(session => session.Console == console);

    /// <summary>Dispatches a whitelisted native gunnery command only to the console advertised to this pilot.</summary>
    public bool TryCommand(EntityUid actor, EntityUid helm, NetEntity expectedConsole, BoundUserInterfaceMessage command)
    {
        if (!_sessions.TryGetValue(actor, out var session) || session.Helm != helm ||
            session.Console is not { } console || GetNetEntity(console) != expectedConsole || !session.Controlling)
            return false;
        if (!_fireControl.WgCockpitCommand(console, actor, command))
            return false;
        if (command is not (FireControlConsoleFireMessage or WGTurretAimMessage))
            SendState(actor, session, false);
        return true;
    }

    /// <summary>Whether the pilot's player still has this helm open; only losing this ends a session.</summary>
    private bool IsSubscribed(EntityUid actor, EntityUid helm) =>
        TryComp<ActorComponent>(actor, out var player) && player.PlayerSession.AttachedEntity == actor &&
        player.PlayerSession.Status == SessionStatus.InGame &&
        !TerminatingOrDeleted(helm) && _ui.IsUiOpen(helm, ShuttleConsoleUiKey.Key, actor);

    private bool CanMaintainSession(EntityUid actor, EntityUid helm) =>
        IsSubscribed(actor, helm) && _cockpit.CanEnter(actor, helm);

    /// <param name="remembered">Whether a reach worked out in the last second will do. Never for a command.</param>
    private bool CanUseHelm(EntityUid actor, EntityUid helm, bool remembered = false) =>
        CanMaintainSession(actor, helm) &&
        Transform(helm).Anchored && _power.IsPowered(helm) && HasAccess(actor, helm) &&
        _blocker.CanInteract(actor, helm) && _blocker.CanComplexInteract(actor) && InReach(actor, helm, remembered);

    private bool CanUseConsole(EntityUid actor, EntityUid helm, EntityUid console, bool remembered = false) =>
        CanAccessConsole(actor, helm, console, remembered) &&
        TryComp<FireControlConsoleComponent>(console, out var control) && _combat.TryGetServer(console, control, out _, out _);

    private bool CanAccessConsole(EntityUid actor, EntityUid helm, EntityUid console, bool remembered)
    {
        if (TerminatingOrDeleted(console) || !HasComp<FireControlConsoleComponent>(console) ||
            !TryComp(helm, out TransformComponent? helmTransform) || helmTransform.GridUid is not { } grid ||
            Transform(actor).GridUid != grid || Transform(console).GridUid != grid ||
            !Transform(console).Anchored || !_power.IsPowered(console) ||
            !_ui.HasUi(console, FireControlConsoleUiKey.Key) || !_blocker.CanInteract(actor, console) ||
            !InReach(actor, console, remembered) || !HasAccess(actor, console))
            return false;
        if (TryComp<ActivatableUIComponent>(console, out var activation) &&
            (activation.AdminOnly || activation.InHandsOnly || activation.RequiredItems != null ||
             activation.SingleUser && (activation.CurrentSingleUser is { } user && user != actor ||
                _sessions.Any(other => other.Key != actor && other.Value.Controlling && other.Value.Console == console && CanUseHelm(other.Key, other.Value.Helm, remembered)))))
            return false;
        return true;
    }

    /// <summary>Rechecks the native access rules without filling the audit history on every telemetry tick.</summary>
    private bool HasAccess(EntityUid actor, EntityUid target)
    {
        if (!TryComp<AccessReaderComponent>(target, out var reader) || !reader.Enabled)
            return true;
        var items = _access.FindPotentialAccessItems(actor);
        var tags = _access.FindAccessTags(actor, items);
        _access.FindStationRecordKeys(actor, out var keys, items);
        return _access.IsAllowed(tags, keys, target, reader);
    }

    /// <summary>
    /// Uses body fixtures and line of sight without allowing remote range overrides. An AI reaches what its ship's
    /// cameras cover and what reports to it, as it does for the consoles' own windows.
    /// </summary>
    private bool InReach(EntityUid actor, EntityUid target, bool remembered)
    {
        var transform = Transform(target);
        if (HasComp<StationAiHeldComponent>(actor))
        {
            return transform.GridUid is { } ship && ship == Transform(actor).GridUid &&
                (_stationAi.WGReportsIn(actor, target) ||
                 TryComp<BroadphaseComponent>(ship, out var broadphase) && TryComp<MapGridComponent>(ship, out var grid) &&
                 _stationAi.WGSees(actor, (ship, broadphase, grid), _map.LocalToTile(ship, grid, transform.Coordinates), fastPath: true));
        }

        // The pilot sits still at a console that doesn't move, so for the window's state the ray between them is cast
        // again only when one has moved or the last is a second old. A door can close meanwhile, so commands cast theirs.
        var from = Transform(actor);
        var now = _timing.CurTime;
        if (remembered && _reach.TryGetValue((actor, target), out var known) && now < known.Until &&
            known.ActorParent == from.ParentUid && known.ActorPosition == from.LocalPosition &&
            known.TargetParent == transform.ParentUid && known.TargetPosition == transform.LocalPosition)
            return true;

        if (!_interaction.IsAccessible(actor, target) ||
            !_interaction.InRangeUnobstructed(actor, target, transform.Coordinates, transform.LocalRotation))
        {
            _reach.Remove((actor, target));
            return false;
        }

        if (_reach.Count > MaxReach)
            _reach.Clear();

        _reach[(actor, target)] = new Reach(now + ReachMemory, from.ParentUid, from.LocalPosition, transform.ParentUid,
            transform.LocalPosition);
        return true;
    }

    /// <summary>Where a pilot and a console in its reach stood when that was last worked out.</summary>
    private readonly record struct Reach(TimeSpan Until, EntityUid ActorParent, Vector2 ActorPosition, EntityUid TargetParent,
        Vector2 TargetPosition);

    private static readonly TimeSpan ReachMemory = TimeSpan.FromSeconds(1);
    private const int MaxReach = 256;
    private readonly Dictionary<(EntityUid Actor, EntityUid Target), Reach> _reach = new();

    private EntityUid? FindConsole(EntityUid actor, EntityUid helm)
    {
        // Only a console on the helm's own grid can link, so the rest are passed over before the full check.
        if (Transform(helm).GridUid is not { } grid || Transform(actor).GridUid != grid)
            return null;

        EntityUid? nearest = null;
        var best = float.MaxValue;
        var origin = _transform.GetWorldPosition(actor);
        var query = EntityQueryEnumerator<FireControlConsoleComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var control, out var transform))
        {
            if (transform.GridUid != grid || !CanAccessConsole(actor, helm, uid, remembered: true))
                continue;
            if (!_combat.TryGetServer(uid, control, out _, out _))
                _fireControl.WgCockpitDiscoverConsole(uid, control);
            if (!_combat.TryGetServer(uid, control, out _, out _))
                continue;
            var distance = Vector2.DistanceSquared(origin, _transform.GetWorldPosition(transform));
            if (distance >= best)
                continue;
            best = distance;
            nearest = uid;
        }
        return nearest;
    }

    private void Refresh(EntityUid actor, Session session)
    {
        if (!CanUseHelm(actor, session.Helm, remembered: true))
        {
            session.Console = null;
            SendState(actor, session, false);
            return;
        }
        var previous = session.Console;
        if (session.Console is not { } console || !CanUseConsole(actor, session.Helm, console, remembered: true))
            session.Console = FindConsole(actor, session.Helm);
        if (session.Console is { } acquired && previous != acquired)
        {
            _access.IsAllowed(actor, session.Helm);
            _access.IsAllowed(actor, acquired);
        }
        SendState(actor, session);
    }

    private void SendState(EntityUid actor, Session session, bool refresh = true)
    {
        var console = session.Console;
        var state = console is { } uid ? _fireControl.WgCockpitState(uid, refresh) : null;
        if (session.SentState && session.SentConsole == console && ReferenceEquals(session.State, state))
            return;
        session.SentState = true;
        session.SentConsole = console;
        session.State = state;
        _ui.ServerSendUiMessage(session.Helm, ShuttleConsoleUiKey.Key,
            new WGCockpitGunneryStateMessage(GetNetEntity(console), state), actor);
    }

    private void EndSession(EntityUid actor, Session session)
    {
        _sessions.Remove(actor);
        RestoreCamera(actor);
        if (!TerminatingOrDeleted(session.Helm))
            _ui.ServerSendUiMessage(session.Helm, ShuttleConsoleUiKey.Key, new WGCockpitGunneryStateMessage(null, null), actor);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _accumulator += frameTime;
        if (_accumulator < 0.25f)
            return;
        _accumulator = 0;
        foreach (var (actor, session) in _sessions.ToArray())
        {
            // A brief loss of the seat or piloting only withholds the guns; Refresh links them again when it returns.
            if (!IsSubscribed(actor, session.Helm))
            {
                EndSession(actor, session);
                continue;
            }
            Refresh(actor, session);
        }
    }
}
