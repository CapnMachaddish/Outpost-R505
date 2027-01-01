using System.Linq;
using Content.Server.Construction.Components;
using Content.Server.Power.EntitySystems;
using Content.Server._WG.ShipAi;
using Content.Shared._WG.Cyborgs;
using Content.Shared.ActionBlocker;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Power.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.UserInterface;
using Robust.Server.GameObjects;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cyborgs;

/// <summary>
/// An AI's menu of the consoles on its own grid that it could click at that moment, and of its ship's latest alarms
/// (<see cref="WGAiAlarmSystem"/>). Picking a console clicks it for the AI, so the console's own rules answer.
/// </summary>
public sealed partial class WGAiSystemsMenuSystem : EntitySystem
{
    /// <summary>Least time between two looks at the ship's consoles for one AI, as each asks what its cameras see.</summary>
    private static readonly TimeSpan LookInterval = TimeSpan.FromSeconds(1);

    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStationAiSystem _stationAi = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private WGAiAlarmSystem _alarms = default!;
    [Dependency] private WGAiShipNameSystem _shipNames = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<StationAiHeldComponent, WGAiSystemsActionEvent>(OnAction);
        SubscribeLocalEvent<StationAiHeldComponent, WGAiViewAlarmActionEvent>(OnViewLatest);
        Subs.BuiEvents<StationAiHeldComponent>(WGAiSystemsUiKey.Key, subs =>
        {
            subs.Event<WGAiOpenConsoleMessage>(OnOpenConsole);
            subs.Event<WGAiViewAlarmMessage>(OnViewAlarm);
            subs.Event<WGAiMuteAlarmsMessage>(OnMute);
            subs.Event<WGAiRefreshSystemsMessage>(OnRefresh);
            subs.Event<WGAiRenameShipMessage>(OnRenameShip);
        });
    }

    private void OnAction(Entity<StationAiHeldComponent> ent, ref WGAiSystemsActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (_ui.IsUiOpen(ent.Owner, WGAiSystemsUiKey.Key, ent))
        {
            _ui.CloseUi(ent.Owner, WGAiSystemsUiKey.Key, ent);
            return;
        }

        Update(ent);
        _ui.OpenUi(ent.Owner, WGAiSystemsUiKey.Key, ent);
    }

    private void OnViewLatest(Entity<StationAiHeldComponent> ent, ref WGAiViewAlarmActionEvent args)
    {
        args.Handled = true;
        if (!_alarms.ViewLatest(ent))
            TellWhyNoView(ent);
    }

    private void OnRenameShip(Entity<StationAiHeldComponent> ent, ref WGAiRenameShipMessage args)
    {
        if (args.Actor != ent.Owner)
            return;

        var renamed = _shipNames.TryRename(ent, args.Name, out var answer);
        _popup.PopupCursor(answer, ent, renamed ? PopupType.Medium : PopupType.MediumCaution);
        UpdateAlarms(ent);
    }

    private void OnRefresh(Entity<StationAiHeldComponent> ent, ref WGAiRefreshSystemsMessage args)
    {
        if (args.Actor == ent.Owner)
            Update(ent);
    }

    private void OnMute(Entity<StationAiHeldComponent> ent, ref WGAiMuteAlarmsMessage args)
    {
        if (args.Actor != ent.Owner)
            return;

        _alarms.SetMuted(ent, args.Muted);
        UpdateAlarms(ent);
    }

    private void OnViewAlarm(Entity<StationAiHeldComponent> ent, ref WGAiViewAlarmMessage args)
    {
        if (args.Actor == ent.Owner && !_alarms.View(ent, args.Id))
            TellWhyNoView(ent);
    }

    private void TellWhyNoView(EntityUid ai)
    {
        _popup.PopupCursor(Loc.GetString(_alarms.WhyNoView(ai)), ai, PopupType.MediumCaution);
    }

    private void OnOpenConsole(Entity<StationAiHeldComponent> ent, ref WGAiOpenConsoleMessage args)
    {
        if (args.Actor != ent.Owner || !TryGetEntity(args.Console, out var console))
            return;

        if (!TryOpen(ent, console.Value))
            Update(ent);
    }

    /// <summary>Clicks a console for an AI if it still could. A console already open stays open.</summary>
    public bool TryOpen(EntityUid ai, EntityUid console)
    {
        if (!CanClick(ai, console, out var key))
            return false;

        return _ui.IsUiOpen(console, key, ai) || _interaction.InteractionActivate(ai, console);
    }

    /// <summary>The consoles on an AI's own grid that it could click now, by name.</summary>
    public List<EntityUid> Consoles(EntityUid ai)
    {
        var found = new List<EntityUid>();
        if (Transform(ai).GridUid is not { } ship)
            return found;

        _stationAi.WGAskMany(() =>
        {
            var query = EntityQueryEnumerator<ComputerComponent, StationAiWhitelistComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out _, out _, out var xform))
            {
                if (xform.GridUid == ship && CanClick(ai, uid, out _))
                    found.Add(uid);
            }
        });

        return found.OrderBy(uid => Name(uid), StringComparer.CurrentCultureIgnoreCase).ThenBy(uid => uid).ToList();
    }

    /// <summary>
    /// Whether an AI could click a console now: a window to open, power if the window needs it, a whole AI wire, and for one
    /// that doesn't report to it (<c>SharedWGAiSightSystem</c>) a camera that shows it. The camera comes last, as it costs the most.
    /// </summary>
    private bool CanClick(EntityUid ai, EntityUid console, out Enum key)
    {
        key = default!;
        if (!HasComp<ComputerComponent>(console)
            || !TryComp<StationAiWhitelistComponent>(console, out var machine)
            || !machine.Enabled
            || !TryComp<ActivatableUIComponent>(console, out var activatable)
            || activatable.Key is not { } window
            || activatable.AdminOnly
            || activatable.VerbOnly
            || activatable.InHandsOnly
            || activatable.RequiredItems != null
            || HasComp<ActivatableUIRequiresPowerComponent>(console) && !_power.IsPowered(console)
            || !_blocker.CanInteract(ai, console)
            || !_interaction.InRangeAndAccessible(ai, console))
            return false;

        key = window;
        return true;
    }

    private void Update(EntityUid ai)
    {
        var now = _timing.CurTime;
        var alarms = EnsureComp<WGAiAlarmsComponent>(ai);
        if (now < alarms.NextLook)
            return;

        alarms.NextLook = now + LookInterval;
        var state = new WGAiSystemsState();
        foreach (var console in Consoles(ai))
        {
            state.Consoles.Add(new WGAiConsoleEntry(GetNetEntity(console), Name(console)));
        }

        SetState(ai, state);
    }

    /// <summary>Brings the menu's alarms up to date without looking at the consoles again.</summary>
    public void UpdateAlarms(EntityUid ai)
    {
        if (_ui.TryGetUiState<WGAiSystemsState>(ai, WGAiSystemsUiKey.Key, out var old))
            SetState(ai, new WGAiSystemsState { Consoles = old.Consoles });
    }

    private void SetState(EntityUid ai, WGAiSystemsState state)
    {
        _alarms.Fill(ai, state);
        state.ShipName = _shipNames.TryGetOwnShip(ai, out var ship) ? ship.Comp.ShuttleName : null;
        _ui.SetUiState(ai, WGAiSystemsUiKey.Key, state);
    }
}
