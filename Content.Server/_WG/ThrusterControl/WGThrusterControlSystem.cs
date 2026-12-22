using System.Linq;
using System.Numerics;
using Content.Server._CE.ZLevels.Core;
using Content.Server._WG.Planets.Flight;
using Content.Server.Administration.Logs;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Events;
using Content.Server.Shuttles.Systems;
using Content.Shared._WG.ThrusterControl;
using Content.Shared.Access.Systems;
using Content.Shared.ActionBlocker;
using Content.Shared.Database;
using Content.Shared.DeviceLinking;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Timing;

namespace Content.Server._WG.ThrusterControl;

/// <summary>The helm's Engines page: lists the engines of the ship a console flies and switches them for its pilot.</summary>
public sealed partial class WGThrusterControlSystem : EntitySystem
{
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private CEZLevelsSystem _zLevels = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private ShuttleConsoleLockSystem _locks = default!;
    [Dependency] private ThrusterSystem _thrusters = default!;
    [Dependency] private WGThrusterIndexSystem _index = default!;

    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(0.5);

    /// <summary>How often an open page gets its list again without a change, for a client that lost it, as after a reconnect.</summary>
    private static readonly TimeSpan ResendInterval = TimeSpan.FromSeconds(5);

    /// <summary>The most switch messages a console takes per <see cref="SwitchWindow"/>; the rest are dropped.</summary>
    public const int SwitchesPerWindow = 20;

    public static readonly TimeSpan SwitchWindow = TimeSpan.FromSeconds(5);

    /// <summary>The switch messages each console took since the start of its window.</summary>
    private readonly Dictionary<EntityUid, (TimeSpan Start, int Taken)> _switches = new();

    private TimeSpan _nextRefresh;

    /// <summary>What each open helm was last sent, and to whom.</summary>
    private readonly Dictionary<EntityUid, Sent> _sent = new();

    /// <param name="Again">The viewers were new, and a client can drop what arrives as its window is created.</param>
    private sealed record Sent(WGEngineEntry[] Engines, HashSet<EntityUid> Viewers, bool Again, TimeSpan At);

    public override void Initialize()
    {
        base.Initialize();

        Subs.BuiEvents<ShuttleConsoleComponent>(ShuttleConsoleUiKey.Key, subs =>
        {
            subs.Event<WGEngineSwitchMessage>(OnSwitch);
        });
        SubscribeLocalEvent<DeviceLinkSinkComponent, ComponentStartup>(OnSinkStartup);
    }

    /// <summary>Drops the ports an engine kept in an old save, and with them any link to it.</summary>
    private void OnSinkStartup(Entity<DeviceLinkSinkComponent> ent, ref ComponentStartup args)
    {
        if (HasComp<ThrusterComponent>(ent))
            RemCompDeferred<DeviceLinkSinkComponent>(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_timing.CurTime < _nextRefresh)
            return;

        _nextRefresh = _timing.CurTime + RefreshInterval;
        var open = new HashSet<EntityUid>();
        var query = EntityQueryEnumerator<ShuttleConsoleComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            if (!_ui.IsUiOpen(uid, ShuttleConsoleUiKey.Key))
                continue;

            open.Add(uid);
            var viewers = _ui.GetActors(uid, ShuttleConsoleUiKey.Key).ToHashSet();
            var engines = GetEngines(uid);
            _sent.TryGetValue(uid, out var last);
            var newcomers = last == null || !last.Viewers.SetEquals(viewers);
            if (!newcomers && !last!.Again && _timing.CurTime < last.At + ResendInterval && last.Engines.AsSpan().SequenceEqual(engines))
                continue;

            _sent[uid] = new Sent(engines, viewers, newcomers, _timing.CurTime);
            _ui.ServerSendUiMessage(uid, ShuttleConsoleUiKey.Key, new WGEngineListMessage(engines));
        }

        foreach (var uid in _sent.Keys.Where(uid => !open.Contains(uid)).ToArray())
        {
            _sent.Remove(uid);
        }

        foreach (var uid in _switches.Where(taken => _timing.CurTime >= taken.Value.Start + SwitchWindow).Select(taken => taken.Key).ToArray())
        {
            _switches.Remove(uid);
        }
    }

    /// <summary>The engines a console controls, by bank and then from bow to stern. Empty when it controls no ship.</summary>
    public WGEngineEntry[] GetEngines(EntityUid console)
    {
        if (FlownConsole(console) is not { } flown || Transform(flown).GridUid is not { } ship)
            return Array.Empty<WGEngineEntry>();

        var helm = Transform(flown).LocalPosition;
        var engines = new List<WGEngineEntry>();
        foreach (var (uid, thruster) in Engines(flown))
        {
            var (position, rotation) = PoseOnShip(uid, ship);
            var offset = position - helm;
            var paid = thruster.Enabled && TryComp<ApcPowerReceiverComponent>(uid, out var receiver) && receiver.NeedsPower;
            engines.Add(new WGEngineEntry(GetNetEntity(uid),
                Name(uid),
                new Vector2i((int) MathF.Round(offset.X), (int) MathF.Round(offset.Y)),
                Bank(rotation, thruster),
                _thrusters.WgEngineState(uid, thruster),
                paid ? MathF.Round(thruster.OriginalLoad) : 0f,
                MathF.Round(thruster.Thrust)));
        }

        return engines
            .OrderBy(engine => engine.Bank)
            .ThenByDescending(engine => engine.Offset.Y)
            .ThenBy(engine => engine.Offset.X)
            .ThenBy(engine => engine.Engine.Id)
            .ToArray();
    }

    private void OnSwitch(Entity<ShuttleConsoleComponent> ent, ref WGEngineSwitchMessage args)
    {
        if (!MayFly(args.Actor, ent) || FlownConsole(ent) is not { } flown || Transform(flown).GridUid is not { } ship || !TakeSwitch(ent))
            return;

        EntityUid? only = null;
        if (args.Engine != null && !TryGetEntity(args.Engine, out only))
            return;

        var switched = 0;
        foreach (var (uid, thruster) in Engines(flown))
        {
            if (only != null && uid != only || args.Bank is { } bank && Bank(PoseOnShip(uid, ship).Rotation, thruster) != bank)
                continue;

            if (_thrusters.WgSetThrusterEnabled(uid, args.Enabled, thruster))
                switched++;
        }

        if (switched == 0)
            return;

        _nextRefresh = TimeSpan.Zero;
        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(args.Actor):player} switched {switched} engine(s) of {ToPrettyString(Transform(flown).GridUid):ship} {(args.Enabled ? "on" : "off")} from {ToPrettyString(ent.Owner):console}");
    }

    /// <summary>Counts a switch message; false once the console has had its share, as switching a whole ship is costly.</summary>
    private bool TakeSwitch(EntityUid console)
    {
        if (!_switches.TryGetValue(console, out var window) || _timing.CurTime >= window.Start + SwitchWindow)
            window = (_timing.CurTime, 0);

        if (window.Taken >= SwitchesPerWindow)
            return false;

        _switches[console] = (window.Start, window.Taken + 1);
        return true;
    }

    /// <summary>Whether someone is flying from a console and still may.</summary>
    private bool MayFly(EntityUid actor, EntityUid console)
    {
        return TryComp<PilotComponent>(actor, out var pilot)
               && pilot.Console == console
               && _blocker.CanInteract(actor, console)
               && _access.IsAllowed(actor, console);
    }

    /// <summary>The console whose ship this one flies: itself, or the one a drone console works. Null when either is out of action.</summary>
    private EntityUid? FlownConsole(EntityUid console)
    {
        if (!Works(console))
            return null;

        var selected = new ConsoleShuttleEvent { Console = console };
        RaiseLocalEvent(console, ref selected);
        return selected.Console is { } flown && (flown == console || Works(flown)) ? flown : null;
    }

    private bool Works(EntityUid console)
    {
        return !TerminatingOrDeleted(console)
               && Transform(console).Anchored
               && this.IsPowered(console, EntityManager)
               && !(TryComp<ShuttleConsoleLockComponent>(console, out var consoleLock) && _locks.GetEffectiveLockState(console, consoleLock));
    }

    /// <summary>The engines anchored to a console's ship and to the decks joined to it; a docked hull keeps its own.</summary>
    private List<Entity<ThrusterComponent>> Engines(EntityUid flown)
    {
        var engines = new List<Entity<ThrusterComponent>>();
        if (Transform(flown).GridUid is not { } ship)
            return engines;

        AddEngines(ship, engines);
        if (!_zLevels.TryGetGridNetwork(ship, out var decks))
            return engines;

        foreach (var deck in decks.Comp.Grids)
        {
            if (deck != ship)
                AddEngines(deck, engines);
        }

        return engines;
    }

    private void AddEngines(EntityUid grid, List<Entity<ThrusterComponent>> engines)
    {
        if (_index.ThrustersOn(grid) is not { } thrusters)
            return;

        foreach (var uid in thrusters)
        {
            if (TryComp<ThrusterComponent>(uid, out var thruster) && Transform(uid).Anchored)
                engines.Add((uid, thruster));
        }
    }

    /// <summary>Where an engine is and which way it points, seen from the ship; a deck joined to it has a pose of its own.</summary>
    private (Vector2 Position, Angle Rotation) PoseOnShip(EntityUid uid, EntityUid ship)
    {
        var xform = Transform(uid);
        if (xform.GridUid == ship)
            return (xform.LocalPosition, xform.LocalRotation);

        // Snapped, so that rounding in a moving ship's pose doesn't change the list each time it is read.
        var position = Vector2.Transform(_transform.GetWorldPosition(xform), _transform.GetInvWorldMatrix(ship));
        return (new Vector2(MathF.Round(position.X * 4f) / 4f, MathF.Round(position.Y * 4f) / 4f),
            _transform.GetWorldRotation(xform) - _transform.GetWorldRotation(ship));
    }

    private static WGEngineBank Bank(Angle rotation, ThrusterComponent thruster)
    {
        return thruster.Type == ThrusterType.Angular
            ? WGEngineBank.Turn
            : (WGEngineBank) ((int) rotation.GetCardinalDir() / 2);
    }
}
