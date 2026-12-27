using Content.Server._WG.Wolfmed.Hud;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Popups;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.Synthetics;
using Content.Shared._WG.WindowAccess;
using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Tools.Systems;
using Robust.Server.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Synthetics;

/// <summary>
/// The chassis panel: every synthetic-biotype body gets the action that opens it, and a mechanic links in with a
/// multitool. Builds the panel's state and runs its controls (isolate, detach, reboot, overclock); the bay and
/// component controls on the same window are <c>WGChassisBaySystem</c>'s.
/// </summary>
public sealed partial class WGChassisPanelSystem : SharedWGSyntheticsSystem
{
    public static readonly EntProtoId ActionId = "WGActionChassisPanel";

    /// <summary>Client BUI class the panel's key is registered with at runtime.</summary>
    public const string BoundUserInterface = "WGChassisPanelBoundUserInterface";

    private static readonly TimeSpan StateInterval = TimeSpan.FromSeconds(0.5);
    private static readonly TimeSpan LinkDelay = TimeSpan.FromSeconds(2);
    private const string LinkQuality = "Pulsing";

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedToolSystem _tools = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private WGChassisIsolationSystem _isolation = default!;
    [Dependency] private WGWindowAccessSystem _access = default!;
    [Dependency] private WolfmedShutdownSystem _shutdown = default!;
    [Dependency] private WolfmedSyntheticHudSystem _hud = default!;

    private TimeSpan _nextState;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<HumanoidAppearanceComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGBiotypeAppliedEvent>(OnBiotypeApplied);
        SubscribeLocalEvent<WGChassisPanelActionsComponent, WGOpenChassisPanelActionEvent>(OnOpenAction);
        SubscribeLocalEvent<WGChassisComponent, AfterInteractUsingEvent>(OnAfterInteractUsing);
        SubscribeLocalEvent<WGChassisComponent, WGChassisPanelLinkDoAfterEvent>(OnLinkDoAfter);

        Subs.BuiEvents<WGChassisComponent>(WGChassisPanelUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnUiOpened);
            subs.Event<BoundUIClosedEvent>(OnUiClosed);
            subs.Event<WGChassisIsolatePartMessage>(OnIsolateMessage);
            subs.Event<WGChassisDetachPartMessage>(OnDetachMessage);
            subs.Event<WGChassisRebootMessage>(OnRebootMessage);
            subs.Event<WGChassisOverclockMessage>(OnOverclockMessage);
            subs.Event<WGChassisMuteSoftwareMessage>(OnMuteSoftwareMessage);
            subs.Event<WGChassisMuteBatteryMessage>(OnMuteBatteryMessage);
        });
    }

    private void OnMapInit(Entity<HumanoidAppearanceComponent> ent, ref MapInitEvent args)
    {
        if (IsSynthetic(ent))
            Grant(ent);
    }

    /// <summary>A conversion after spawn: the marker is not written yet when this is raised, so the event's biotype decides.</summary>
    private void OnBiotypeApplied(ref WGBiotypeAppliedEvent args)
    {
        if (TerminatingOrDeleted(args.Mob) || LifeStage(args.Mob) < EntityLifeStage.MapInitialized)
            return;

        if (args.Biotype == WGBiotype.Synthetic)
            Grant(args.Mob);
        else
            Revoke(args.Mob);
    }

    /// <summary>Gives a synthetic body its chassis, the panel action and the panel's UI key. Safe to repeat.</summary>
    public void Grant(EntityUid body)
    {
        EnsureComp<WGChassisComponent>(body);
        var actions = EnsureComp<WGChassisPanelActionsComponent>(body);
        if (actions.Action is not { } existing || !Exists(existing))
        {
            actions.Action = null;
            _actions.AddAction(body, ref actions.Action, ActionId);
        }

        if (!_ui.HasUi(body, WGChassisPanelUiKey.Key))
            // No input validation: a Downed body cannot "interact", and the panel is the one thing it must still reach.
            // So OnUiOpened and every control ask MayUse who the actor is.
            _ui.SetUi(body, WGChassisPanelUiKey.Key, new InterfaceData(BoundUserInterface, requireInputValidation: false));
    }

    /// <summary>Takes the chassis and the action off a body that is no longer synthetic.</summary>
    public void Revoke(EntityUid body)
    {
        if (TryComp(body, out WGChassisPanelActionsComponent? actions))
        {
            _actions.RemoveAction(body, actions.Action);
            RemComp<WGChassisPanelActionsComponent>(body);
        }

        if (!HasComp<WGChassisComponent>(body))
            return;

        _ui.CloseUi(body, WGChassisPanelUiKey.Key);
        RemComp<WGChassisRebootComponent>(body);
        RemComp<WGChassisOverclockComponent>(body);
        RemComp<WGChassisComponent>(body);
        _speed.RefreshMovementSpeedModifiers(body);
    }

    private void OnOpenAction(Entity<WGChassisPanelActionsComponent> ent, ref WGOpenChassisPanelActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (!IsSynthetic(ent) || !HasComp<WGChassisComponent>(ent))
        {
            _popup.PopupEntity(Loc.GetString("wg-synthetics-not-synthetic"), ent, ent);
            return;
        }

        if (_mobState.IsDead(ent))
        {
            _popup.PopupEntity(Loc.GetString("wg-chassis-panel-refuse-dead"), ent, ent);
            return;
        }

        if (_shutdown.IsShutDown(ent))
        {
            _popup.PopupEntity(Loc.GetString("wg-chassis-panel-refuse-shutdown"), ent, ent);
            return;
        }

        _ui.OpenUi(ent.Owner, WGChassisPanelUiKey.Key, ent.Owner);
    }

    /// <summary>A multitool on someone else's chassis links into its panel after a short do-after.</summary>
    private void OnAfterInteractUsing(Entity<WGChassisComponent> ent, ref AfterInteractUsingEvent args)
    {
        if (args.Handled || !args.CanReach || args.User == ent.Owner || !_tools.HasQuality(args.Used, LinkQuality))
            return;

        args.Handled = TryStartLink(ent, args.User, args.Used);
    }

    /// <summary>Starts a mechanic's link into this chassis's panel.</summary>
    public bool TryStartLink(EntityUid body, EntityUid user, EntityUid tool)
    {
        if (!IsSynthetic(body))
        {
            _popup.PopupEntity(Loc.GetString("wg-synthetics-not-synthetic"), body, user);
            return true;
        }

        _popup.PopupEntity(Loc.GetString("wg-chassis-link-start-user", ("target", body)), body, user);
        _popup.PopupEntity(Loc.GetString("wg-chassis-link-start-target", ("user", user)), body, body,
            PopupType.Medium);

        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, LinkDelay,
            new WGChassisPanelLinkDoAfterEvent(), body, body, tool)
        {
            NeedHand = true,
            BreakOnMove = true,
            BreakOnDamage = true,
        });
    }

    private void OnLinkDoAfter(Entity<WGChassisComponent> ent, ref WGChassisPanelLinkDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        Link(ent, args.User);
    }

    /// <summary>Opens this chassis's panel for a mechanic, and tells the owner.</summary>
    public void Link(EntityUid body, EntityUid user)
    {
        Grant(body);
        EnsureComp<WGChassisPanelLinksComponent>(body).Mechanics.Add(user);
        _ui.OpenUi(body, WGChassisPanelUiKey.Key, user);
        _popup.PopupEntity(Loc.GetString("wg-chassis-link-done-target", ("user", user)), body, body,
            PopupType.MediumCaution);
    }

    private void OnUiOpened(Entity<WGChassisComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (_access.Admit(ent, args.UiKey, args.Actor, MayUse(ent, args.Actor)))
            PushState(ent);
    }

    /// <summary>A mechanic's link lasts as long as their window; walking away closes it.</summary>
    private void OnUiClosed(Entity<WGChassisComponent> ent, ref BoundUIClosedEvent args)
    {
        if (TryComp(ent, out WGChassisPanelLinksComponent? links))
            links.Mechanics.Remove(args.Actor);
    }

    /// <summary>Whether somebody may see and work this panel: the body itself, or a mechanic linked into it.</summary>
    public bool MayUse(EntityUid body, EntityUid user) =>
        user == body || TryComp(body, out WGChassisPanelLinksComponent? links) && links.Mechanics.Contains(user);

    /// <summary>Sends the panel's state to everyone who has it open.</summary>
    public void PushState(EntityUid body)
    {
        if (!_ui.IsUiOpen(body, WGChassisPanelUiKey.Key))
            return;

        _ui.SetUiState(body, WGChassisPanelUiKey.Key, BuildState(body));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;

        UpdateReboots(now);

        if (now < _nextState)
            return;

        _nextState = now + StateInterval;
        UpdateOverclock(now);

        var query = EntityQueryEnumerator<WGChassisComponent, UserInterfaceComponent>();
        while (query.MoveNext(out var uid, out _, out var ui))
        {
            if (_ui.IsUiOpen((uid, ui), WGChassisPanelUiKey.Key))
                _ui.SetUiState((uid, ui), WGChassisPanelUiKey.Key, BuildState(uid));
        }
    }
}

/// <summary>The panel action a synthetic body was given, so it can be taken back.</summary>
[RegisterComponent]
public sealed partial class WGChassisPanelActionsComponent : Component
{
    [DataField]
    public EntityUid? Action;
}

/// <summary>The mechanics whose multitool link into this body's panel is in place.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGChassisPanelLinksComponent : Component
{
    [ViewVariables]
    public readonly HashSet<EntityUid> Mechanics = new();
}
