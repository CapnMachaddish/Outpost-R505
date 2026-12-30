using System.Numerics;
using Content.Server.Actions;
using Content.Server.Carrying;
using Content.Server.Hands.Systems;
using Content.Shared._WG.RaceOni.Breath;
using Content.Shared._WG.RaceOni.Feats;
using Content.Shared._WG.RaceOni.HoldOn;
using Content.Shared.ActionBlocker;
using Content.Shared.Alert;
using Content.Shared.CombatMode;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceOni.HoldOn;

/// <summary>
/// An Oni takes hold of the deck and up to three others hang on to them. While the Oni can pay for it, a crash, a jump or
/// rushing air moves none of them. Both sides are checked every tick, each for itself, so nobody is left rooted when the
/// other is gone.
/// </summary>
public sealed partial class WGHoldOnSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedVirtualItemSystem _virtual = default!;
    [Dependency] private WGOniBreathSystem _breath = default!;
    [Dependency] private WGOniFeatSystem _feats = default!;
    [Dependency] private WGOniStrengthSystem _strength = default!;

    /// <summary>How far someone can be pushed before their grip is gone, in tiles.</summary>
    private const float Slack = 0.5f;

    /// <summary>The alert to clear when the Oni who gave it is gone.</summary>
    private static readonly ProtoId<AlertPrototype> DefaultCling = "WGOniClinging";

    private static readonly ResPath Sign = new("/Textures/_WG/FontAwesome/Solid/people-group.svg.192dpi.png");
    private static readonly Color SignColor = Color.FromHex("#8fc7ff");
    private static readonly SpriteSpecifier VerbIcon = new SpriteSpecifier.Texture(Sign);

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGOniAnchorComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGOniAnchorComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGOniAnchorComponent, WGOniHoldOnActionEvent>(OnAction);
        SubscribeLocalEvent<WGOniAnchorComponent, WGOniHoldOnDoAfterEvent>(OnSet);
        SubscribeLocalEvent<WGOniAnchoredComponent, WGOniFeatTouchedEvent>(OnTouched);
        SubscribeLocalEvent<WGOniAnchoredComponent, GetVerbsEvent<InteractionVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGOniAnchoredComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGOniAnchoredComponent, WGOniLetGoAlertEvent>(OnHostAlert);
        SubscribeLocalEvent<WGOniAnchoredComponent, VirtualItemDeletedEvent>(OnHostHand);
        SubscribeLocalEvent<WGOniAnchoredComponent, DisarmedEvent>(OnHostShoved, before: new[] { typeof(HandsSystem) });
        SubscribeLocalEvent<WGOniAnchoredComponent, PlayerDetachedEvent>(OnHostDetached);
        SubscribeLocalEvent<WGOniClingingComponent, WGOniLetGoAlertEvent>(OnClingerAlert);
        SubscribeLocalEvent<WGOniClingingComponent, VirtualItemDeletedEvent>(OnClingerHand);
        SubscribeLocalEvent<WGOniClingingComponent, DisarmedEvent>(OnClingerShoved, before: new[] { typeof(HandsSystem) });
        SubscribeLocalEvent<WGOniClingingComponent, PlayerDetachedEvent>(OnClingerDetached);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var hosts = EntityQueryEnumerator<WGOniAnchoredComponent>();
        while (hosts.MoveNext(out var uid, out var comp))
        {
            if (!CanStay((uid, comp)))
                LetGo((uid, comp));
        }

        var clinging = EntityQueryEnumerator<WGOniClingingComponent>();
        while (clinging.MoveNext(out var uid, out var comp))
        {
            if (!CanCling(uid, comp.Host, Slack))
                Release((uid, comp));
        }
    }

    private void OnMapInit(Entity<WGOniAnchorComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGOniAnchorComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent, ent.Comp.ActionEntity);
        if (TryComp<WGOniAnchoredComponent>(ent, out var anchored))
            LetGo((ent.Owner, anchored));
    }

    #region Taking hold

    private void OnAction(Entity<WGOniAnchorComponent> ent, ref WGOniHoldOnActionEvent args)
    {
        if (args.Handled)
            return;

        if (TryComp<WGOniAnchoredComponent>(ent, out var anchored))
        {
            LetGo((ent.Owner, anchored));
            args.Handled = true;
            return;
        }

        args.Handled = TryStart(ent);
    }

    /// <summary>Begins to take hold of the deck, or says why not. Everyone near sees it, so they know whom to run to.</summary>
    public bool TryStart(Entity<WGOniAnchorComponent> ent)
    {
        if (Refusal(ent) is { } reason)
        {
            _popup.PopupEntity(Loc.GetString(reason), ent, ent);
            return false;
        }

        var args = new DoAfterArgs(EntityManager, ent, ent.Comp.SetTime, new WGOniHoldOnDoAfterEvent(), ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            MultiplyDelay = false,
        };

        if (!_doAfter.TryStartDoAfter(args))
            return false;

        _popup.PopupEntity(Loc.GetString("wg-oni-hold-start", ("user", Identity.Entity(ent, EntityManager))), ent, PopupType.Medium);
        return true;
    }

    private void OnSet(Entity<WGOniAnchorComponent> ent, ref WGOniHoldOnDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        TryAnchor(ent);
    }

    /// <summary>Takes hold of the deck at once, checking everything again.</summary>
    public bool TryAnchor(Entity<WGOniAnchorComponent> ent)
    {
        if (Refusal(ent) is { } reason)
        {
            _popup.PopupEntity(Loc.GetString(reason), ent, ent);
            return false;
        }

        if (!_feats.TryBegin(ent, rooted: true, inviting: true, sign: Sign, color: SignColor))
            return false;

        if (!_virtual.TrySpawnVirtualItemInHand(ent, ent) || !_virtual.TrySpawnVirtualItemInHand(ent, ent))
        {
            _virtual.DeleteInHandsMatching(ent, ent);
            _feats.End(ent);
            return false;
        }

        var anchored = AddComp<WGOniAnchoredComponent>(ent);
        anchored.Spot = _transform.GetMoverCoordinates(ent);
        _physics.SetLinearVelocity(ent, Vector2.Zero);
        _alerts.ShowAlert(ent, ent.Comp.HoldAlert);
        _audio.PlayPvs(ent.Comp.SetSound, ent);
        _popup.PopupEntity(Loc.GetString("wg-oni-hold-set", ("user", Identity.Entity(ent, EntityManager))), ent, PopupType.Medium);
        return true;
    }

    private string? Refusal(EntityUid uid)
    {
        if (!_strength.CanBegin(uid, 0f, out var reason))
            return reason;

        if (HasComp<WGOniFeatComponent>(uid) || _strength.IsHeldByOthers(uid))
            return "wg-oni-refuse-busy";

        return Transform(uid).GridUid is { } grid && Transform(uid).ParentUid == grid ? null : "wg-oni-hold-no-deck";
    }

    private bool CanStay(Entity<WGOniAnchoredComponent> ent)
    {
        var xform = Transform(ent);
        return _strength.CanKeep(ent) && !_strength.IsHeldByOthers(ent) && xform.ParentUid == ent.Comp.Spot.EntityId
               && (xform.LocalPosition - ent.Comp.Spot.Position).Length() <= Slack;
    }

    /// <summary>An Oni lets go of the deck, and everyone who hung on is on their own.</summary>
    public void LetGo(Entity<WGOniAnchoredComponent> ent, string reason = "wg-oni-hold-dropped")
    {
        // This goes first, so the empty hands don't come back here.
        var clinging = ent.Comp.Clinging.ToArray();
        RemComp<WGOniAnchoredComponent>(ent);
        foreach (var uid in clinging)
        {
            if (TryComp<WGOniClingingComponent>(uid, out var held) && held.Host == ent.Owner)
                Release((uid, held));
        }

        if (TerminatingOrDeleted(ent))
            return;

        _feats.End(ent);
        _virtual.DeleteInHandsMatching(ent, ent);
        if (TryComp<WGOniAnchorComponent>(ent, out var anchor))
            _alerts.ClearAlert(ent, anchor.HoldAlert);

        _popup.PopupEntity(Loc.GetString(reason, ("user", Identity.Entity(ent, EntityManager))), ent, PopupType.Medium);
    }

    #endregion

    #region Hanging on

    private void OnTouched(Entity<WGOniAnchoredComponent> ent, ref WGOniFeatTouchedEvent args)
    {
        TryCling(ent, args.User);
    }

    private void OnGetVerbs(Entity<WGOniAnchoredComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || args.User == ent.Owner)
            return;

        var user = args.User;
        if (TryComp<WGOniClingingComponent>(user, out var held) && held.Host == ent.Owner)
        {
            args.Verbs.Add(new InteractionVerb
            {
                Act = () => Release((user, held)),
                Text = Loc.GetString("wg-oni-hold-verb-release"),
                Icon = VerbIcon,
            });
            return;
        }

        args.Verbs.Add(new InteractionVerb
        {
            Act = () => TryCling(ent, user),
            Text = Loc.GetString("wg-oni-hold-verb"),
            Message = Loc.GetString("wg-oni-hold-verb-desc"),
            Icon = VerbIcon,
        });
    }

    /// <summary>Someone takes hold of an Oni who has the deck, or is told why they can't.</summary>
    public bool TryCling(Entity<WGOniAnchoredComponent> ent, EntityUid user)
    {
        if (!TryComp<WGOniAnchorComponent>(ent, out var anchor))
            return false;

        string? reason = null;
        if (ent.Comp.Clinging.Count >= anchor.Places)
            reason = "wg-oni-hold-full";
        else if (HasComp<WGOniFeatComponent>(user) || !HasComp<MobStateComponent>(user) || HasComp<CarryingComponent>(user) || !CanCling(user, ent))
            reason = "wg-oni-hold-cannot";
        else if (!TryComp<HandsComponent>(user, out var hands) || hands.CountFreeHands() < 1)
            reason = "wg-oni-hold-no-hand";

        if (reason != null || !_feats.TryBegin(user, rooted: true, partner: ent))
        {
            _popup.PopupEntity(Loc.GetString(reason ?? "wg-oni-hold-cannot"), user, user);
            return false;
        }

        if (!_virtual.TrySpawnVirtualItemInHand(ent, user))
        {
            _feats.End(user);
            return false;
        }

        AddComp<WGOniClingingComponent>(user).Host = ent;
        ent.Comp.Clinging.Add(user);
        _physics.SetLinearVelocity(user, Vector2.Zero);
        _alerts.ShowAlert(user, anchor.ClingAlert);
        _popup.PopupEntity(Loc.GetString("wg-oni-hold-clung", ("user", Identity.Entity(user, EntityManager)), ("target", Identity.Entity(ent, EntityManager)),
            ("left", anchor.Places - ent.Comp.Clinging.Count)), user, PopupType.Medium);
        return true;
    }

    /// <summary>Whether someone can take or keep hold of an Oni: awake, free, beside them and on the same deck.</summary>
    private bool CanCling(EntityUid uid, EntityUid host, float slack = 0f)
    {
        if (TerminatingOrDeleted(host) || Paused(host) || !HasComp<WGOniAnchoredComponent>(host) || !TryComp<WGOniAnchorComponent>(host, out var anchor)
            || !_mobState.IsAlive(uid) || !_blocker.CanInteract(uid, null) || _strength.IsHeldByOthers(uid) || Transform(uid).ParentUid != Transform(host).ParentUid)
            return false;

        return _interaction.InRangeUnobstructed(uid, host, anchor.Reach + slack);
    }

    /// <summary>Someone lets go of the Oni they hung on to.</summary>
    public void Release(Entity<WGOniClingingComponent> ent)
    {
        var host = ent.Comp.Host;
        if (TryComp<WGOniAnchoredComponent>(host, out var anchored))
            anchored.Clinging.Remove(ent);

        // This goes first, so the empty hand doesn't come back here.
        RemComp<WGOniClingingComponent>(ent);
        if (TerminatingOrDeleted(ent))
            return;

        _feats.End(ent);
        _virtual.DeleteInHandsMatching(ent, host);
        _alerts.ClearAlert(ent, CompOrNull<WGOniAnchorComponent>(host)?.ClingAlert ?? DefaultCling);
        _popup.PopupEntity(Loc.GetString("wg-oni-hold-released"), ent, ent);
    }

    #endregion

    #region Jolts

    /// <summary>
    /// Whether a body stays put through this, because it has hold of the deck or of an Oni who has. The first of a group
    /// that a jolt reaches pays for all of it. If the Oni can't pay, they all lose their grip.
    /// </summary>
    public bool TryEndure(EntityUid uid, WGShipJolt jolt)
    {
        var host = TryComp<WGOniClingingComponent>(uid, out var clinging) ? clinging.Host : uid;
        if (!TryComp<WGOniAnchoredComponent>(host, out var anchored) || !TryComp<WGOniAnchorComponent>(host, out var anchor))
            return false;

        var now = _timing.CurTime;
        if (jolt == WGShipJolt.Bump || now < (jolt == WGShipJolt.Wind ? anchored.WindPaid : anchored.CrashPaid))
            return true;

        // A breath pays for a whole jolt, once stamina can't.
        if (!_strength.Strain(host, anchor.JoltStamina * (1 + anchored.Clinging.Count)) && !_breath.TrySpend(host))
        {
            LetGo((host, anchored), "wg-oni-hold-spent");
            return false;
        }

        if (jolt == WGShipJolt.Wind)
            anchored.WindPaid = now + anchor.WindTime;
        else
            anchored.CrashPaid = now + anchor.CrashTime;

        _audio.PlayPvs(anchor.JoltSound, host);
        _popup.PopupEntity(Loc.GetString("wg-oni-hold-endured", ("user", Identity.Entity(host, EntityManager)), ("count", anchored.Clinging.Count)),
            host, PopupType.Medium);
        return true;
    }

    #endregion

    #region Letting go

    private void OnHostAlert(Entity<WGOniAnchoredComponent> ent, ref WGOniLetGoAlertEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        LetGo(ent);
    }

    private void OnClingerAlert(Entity<WGOniClingingComponent> ent, ref WGOniLetGoAlertEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        Release(ent);
    }

    /// <summary>A hand let go of the deck. The hands of those who hang on report here as well, and are left out.</summary>
    private void OnHostHand(Entity<WGOniAnchoredComponent> ent, ref VirtualItemDeletedEvent args)
    {
        if (args.User == ent.Owner && args.BlockingEntity == ent.Owner)
            LetGo(ent);
    }

    private void OnClingerHand(Entity<WGOniClingingComponent> ent, ref VirtualItemDeletedEvent args)
    {
        if (args.User == ent.Owner && args.BlockingEntity == ent.Comp.Host)
            Release(ent);
    }

    private void OnHostShoved(Entity<WGOniAnchoredComponent> ent, ref DisarmedEvent args)
    {
        if (!args.Handled)
            LetGo(ent);
    }

    private void OnClingerShoved(Entity<WGOniClingingComponent> ent, ref DisarmedEvent args)
    {
        if (!args.Handled)
            Release(ent);
    }

    private void OnHostDetached(Entity<WGOniAnchoredComponent> ent, ref PlayerDetachedEvent args)
    {
        LetGo(ent);
    }

    private void OnClingerDetached(Entity<WGOniClingingComponent> ent, ref PlayerDetachedEvent args)
    {
        Release(ent);
    }

    private void OnExamined(Entity<WGOniAnchoredComponent> ent, ref ExaminedEvent args)
    {
        var left = (CompOrNull<WGOniAnchorComponent>(ent)?.Places ?? 0) - ent.Comp.Clinging.Count;
        args.PushMarkup(Loc.GetString("wg-oni-hold-examine", ("user", Identity.Entity(ent, EntityManager)), ("left", left)));
    }

    #endregion
}
