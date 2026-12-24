using Content.Server._WG.Cooking;
using Content.Server._WG.Perch;
using Content.Server._WG.PlayerAsk;
using Content.Shared._WG.CharacterSize;
using Content.Shared._WG.Perch;
using Content.Shared._WG.RaceFelinid;
using Content.Shared.Actions;
using Content.Shared.Alert;
using Content.Shared.Bed.Sleep;
using Content.Shared.Buckle.Components;
using Content.Shared.CombatMode;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.Nyanotrasen.Item.PseudoItem;
using Content.Shared.Popups;
using Content.Shared.Vehicle.Components;
using Content.Shared.Verbs;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceFelinid.Nap;

/// <summary>
/// A Felinid's catnap. It is real sleep, which any touch ends. In a lap that was offered, by a lit hearth or in a bag it
/// makes the sleeper comfortable, and the owner of the lap too, up to what a hearth gives and no further.
/// </summary>
public sealed partial class WGCatnapSystem : EntitySystem
{
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SleepingSystem _sleeping = default!;
    [Dependency] private WGFelinidBodySystem _body = default!;
    [Dependency] private WGMealSystem _meals = default!;
    [Dependency] private WGPerchSystem _perch = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;

    /// <summary>How long someone has to offer their lap.</summary>
    private static readonly TimeSpan AskTime = TimeSpan.FromSeconds(20);

    /// <summary>How long a nap lasts before it starts to give comfort. Waking up starts it over.</summary>
    private static readonly TimeSpan SettleTime = TimeSpan.FromMinutes(1);

    /// <summary>How often it gives comfort after that.</summary>
    private static readonly TimeSpan ComfortEvery = TimeSpan.FromSeconds(5);

    private static readonly ProtoId<AlertPrototype> AskAlert = "WGLapAsk";
    private static readonly ProtoId<AlertPrototype> LapAlert = "WGLapCat";

    private static readonly SpriteSpecifier Icon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/paw.svg.192dpi.png"));

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCatnapComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGCatnapComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGCatnapComponent, WGCatnapActionEvent>(OnAction);
        SubscribeLocalEvent<WGCatnapComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGCatnapComponent, WGAskAcceptedEvent>(OnAccepted);

        SubscribeLocalEvent<WGNappingComponent, SleepStateChangedEvent>(OnSleepChanged);
        SubscribeLocalEvent<WGNappingComponent, WGPerchEndedEvent>(OnPerchEnded);
        // The key that wakes someone on a perch doesn't take them off it as well.
        SubscribeLocalEvent<WGNappingComponent, MoveInputEvent>(OnMoveInput, after: [typeof(WGPerchSystem)]);
        SubscribeLocalEvent<WGNappingComponent, PullStartedMessage>(OnPulled);
        SubscribeLocalEvent<WGNappingComponent, DisarmedEvent>(OnShoved);
        SubscribeLocalEvent<WGNappingComponent, ComponentShutdown>(OnNapShutdown);

        SubscribeLocalEvent<WGLapComponent, UnbuckledEvent>(OnLapStood);
        SubscribeLocalEvent<WGLapComponent, MobStateChangedEvent>(OnLapState);
        SubscribeLocalEvent<WGLapComponent, WGLapEndAlertEvent>(OnLapAlert);
        SubscribeLocalEvent<WGLapComponent, ComponentShutdown>(OnLapShutdown);
    }

    private void OnMapInit(Entity<WGCatnapComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGCatnapComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _actions.RemoveAction(ent.Owner, ent.Comp.ActionEntity);
    }

    #region Falling asleep

    private void OnAction(Entity<WGCatnapComponent> ent, ref WGCatnapActionEvent args)
    {
        if (!args.Handled)
            args.Handled = TryNap(ent);
    }

    /// <summary>Curls up where the Felinid is, if that is a place to nap in.</summary>
    public bool TryNap(Entity<WGCatnapComponent> ent)
    {
        if (!_body.CanAct(ent, lying: true))
            return false;

        if (HasComp<WGPerchedComponent>(ent) || IsCozy(ent))
            return Sleep(ent, null);

        _popup.PopupEntity(Loc.GetString("wg-felinid-nap-nowhere"), ent, ent);
        return false;
    }

    /// <summary>Whether a nap alone gives comfort here: in a bag to sleep in, or by a lit hearth.</summary>
    private bool IsCozy(EntityUid uid)
    {
        return HasComp<AllowsSleepInsideComponent>(Transform(uid).ParentUid) || _meals.IsByHearth(uid);
    }

    private bool Sleep(EntityUid uid, EntityUid? lap)
    {
        if (!_sleeping.TrySleeping(uid))
            return false;

        var nap = EnsureComp<WGNappingComponent>(uid);
        nap.Lap = lap;
        nap.NextComfort = _timing.CurTime + SettleTime;
        _popup.PopupEntity(Loc.GetString("wg-felinid-nap-start", ("user", Identity.Entity(uid, EntityManager))), uid);
        return true;
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGNappingComponent>();
        while (query.MoveNext(out var uid, out var nap))
        {
            if (now < nap.NextComfort)
                continue;

            nap.NextComfort += ComfortEvery;
            if (nap.Lap is { } lap)
            {
                _meals.AddNapComfort(uid);
                _meals.AddNapComfort(lap);
            }
            else if (HasComp<ActorComponent>(uid) && IsCozy(uid)) // as by a hearth, only for someone who is there
                _meals.AddNapComfort(uid);
        }
    }

    #endregion

    #region Laps

    private void OnGetVerbs(Entity<WGCatnapComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        var target = args.Target;
        if (!args.CanInteract || !args.CanAccess || target == args.User || !HasComp<HumanoidAppearanceComponent>(target) || !IsSeated(target))
            return;

        args.Verbs.Add(new InnateVerb
        {
            Text = Loc.GetString("wg-felinid-lap-verb"),
            Message = Loc.GetString("wg-felinid-lap-verb-message"),
            Icon = Icon,
            Act = () => TryAskLap(ent, target),
        });
    }

    /// <summary>Whether someone sits upright on something that isn't driven, nor another person.</summary>
    private bool IsSeated(EntityUid uid)
    {
        return TryComp<BuckleComponent>(uid, out var buckle) && buckle.BuckledTo is { } seat
               && TryComp<StrapComponent>(seat, out var strap) && strap.Position != StrapPosition.Down
               && !HasComp<VehicleComponent>(seat) && !HasComp<WGShoulderRideComponent>(seat);
    }

    /// <summary>Asks someone for their lap, or says why not.</summary>
    public bool TryAskLap(Entity<WGCatnapComponent> ent, EntityUid owner)
    {
        if (!_body.CanAct(ent, lying: true))
            return false;

        var refusal = LapRefusal(ent, owner);
        if (refusal == null && !_ask.TryAsk(ent, owner, AskAlert, AskTime))
            refusal = "wg-felinid-lap-asked";
        if (refusal != null)
        {
            _popup.PopupEntity(Loc.GetString(refusal), ent, ent);
            return false;
        }

        _popup.PopupEntity(Loc.GetString("wg-felinid-lap-ask", ("user", Identity.Entity(ent, EntityManager))), ent, owner, PopupType.Medium);
        _popup.PopupEntity(Loc.GetString("wg-felinid-lap-ask-self", ("target", Identity.Entity(owner, EntityManager))), ent, ent);
        return true;
    }

    private string? LapRefusal(Entity<WGCatnapComponent> ent, EntityUid owner)
    {
        if (!_interaction.InRangeUnobstructed(ent.Owner, owner, ent.Comp.Reach))
            return "wg-felinid-refuse-far";

        if (!IsSeated(owner) || !_mobState.IsAlive(owner))
            return "wg-felinid-lap-seated";

        if (HasComp<WGPerchTakenComponent>(owner))
            return "wg-felinid-lap-taken";

        return _perch.WhyNot(ent, owner) == null ? null : "wg-felinid-lap-busy";
    }

    private void OnAccepted(Entity<WGCatnapComponent> ent, ref WGAskAcceptedEvent args)
    {
        if (args.Alert != AskAlert)
            return;

        var owner = args.Asked;
        if (!_body.CanAct(ent, popup: false, lying: true) || LapRefusal(ent, owner) != null
            || !_perch.TrySit(ent, owner, _transform.GetMoverCoordinates(ent), ent.Comp.LapRaise))
        {
            _popup.PopupEntity(Loc.GetString("wg-felinid-lap-late"), owner, owner);
            _popup.PopupEntity(Loc.GetString("wg-felinid-lap-late"), ent, ent);
            return;
        }

        if (!Sleep(ent, owner))
        {
            _perch.Leave(ent);
            return;
        }

        EnsureComp<WGLapComponent>(owner).Cat = ent;
        _alerts.ShowAlert(owner, LapAlert);
    }

    private void OnLapStood(Entity<WGLapComponent> ent, ref UnbuckledEvent args)
    {
        _perch.Leave(ent.Comp.Cat);
    }

    private void OnLapState(Entity<WGLapComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive)
            _perch.Leave(ent.Comp.Cat);
    }

    private void OnLapAlert(Entity<WGLapComponent> ent, ref WGLapEndAlertEvent args)
    {
        if (!args.Handled)
            args.Handled = _perch.Leave(ent.Comp.Cat);
    }

    private void OnLapShutdown(Entity<WGLapComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _alerts.ClearAlert(ent, LapAlert);
    }

    #endregion

    #region Waking up

    private void OnSleepChanged(Entity<WGNappingComponent> ent, ref SleepStateChangedEvent args)
    {
        if (!args.FellAsleep)
            End(ent);
    }

    /// <summary>Out of the lap or off the perch. Someone drugged sleeps on, but it is no nap any more.</summary>
    private void OnPerchEnded(Entity<WGNappingComponent> ent, ref WGPerchEndedEvent args)
    {
        if (!_sleeping.TryWaking(ent.Owner))
            RemComp<WGNappingComponent>(ent);
    }

    private void OnMoveInput(Entity<WGNappingComponent> ent, ref MoveInputEvent args)
    {
        if (args.HasDirectionalMovement)
            _sleeping.TryWaking(ent.Owner);
    }

    private void OnPulled(Entity<WGNappingComponent> ent, ref PullStartedMessage args)
    {
        _sleeping.TryWaking(ent.Owner);
    }

    private void OnShoved(Entity<WGNappingComponent> ent, ref DisarmedEvent args)
    {
        _sleeping.TryWaking(ent.Owner);
    }

    /// <summary>Awake: a stretch, and down from any lap.</summary>
    private void End(Entity<WGNappingComponent> ent)
    {
        var lap = ent.Comp.Lap;
        RemComp<WGNappingComponent>(ent);
        if (lap != null)
            _perch.Leave(ent);

        if (_mobState.IsAlive(ent))
            _popup.PopupEntity(Loc.GetString("wg-felinid-nap-end", ("user", Identity.Entity(ent, EntityManager))), ent);
    }

    private void OnNapShutdown(Entity<WGNappingComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Lap is { } owner && TryComp<WGLapComponent>(owner, out var lap) && lap.Cat == ent.Owner)
            RemComp<WGLapComponent>(owner);
    }

    #endregion
}
