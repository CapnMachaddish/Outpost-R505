using System.Linq;
using Content.Server._EinsteinEngines.Language;
using Content.Server._WG.PlayerAsk;
using Content.Server.Administration.Logs;
using Content.Server.Cargo.Components;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Mind;
using Content.Server.NPC.HTN;
using Content.Server.Speech.Components;
using Content.Shared._EinsteinEngines.Language;
using Content.Shared._EinsteinEngines.Language.Events;
using Content.Shared._NF.Bank.Components;
using Content.Shared._WG.RaceDiona;
using Content.Shared.Actions;
using Content.Shared.Actions.Events;
using Content.Shared.Alert;
using Content.Shared.Atmos.Components;
using Content.Shared.Chat;
using Content.Shared.Chemistry.Components;
using Content.Shared.Clothing.Components;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Implants.Components;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Item;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Storage;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Zombies;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceDiona;

/// <summary>
/// Three nymphs in a coat: after the body has come apart, the head climbs into a long coat with two others and they go about
/// as one badly made person. The three stay whole inside, the head's player only visits the coat, and whatever makes an end
/// of it puts all of them, the coat and what the hand held on the floor.
/// </summary>
public sealed partial class WGNymphCoatSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private HTNSystem _htn = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private LanguageSystem _language = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private MindSystem _mind = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedItemSystem _items = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private WGDionaBodySystem _body = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;
    [Dependency] private WGThrownNymphSystem _thrown = default!;

    private static readonly ProtoId<AlertPrototype> AskAlert = "WGCoatAsk";

    /// <summary>What strangers understand. A nymph by itself speaks only its own tongue.</summary>
    private static readonly ProtoId<LanguagePrototype> CommonTongue = "TauCetiBasic";

    /// <summary>How many nymphs the head needs with it.</summary>
    private const int Needed = 2;

    /// <summary>How far the coat may lie from the head, and how much further the others may have strayed by the end.</summary>
    private const float CoatRange = 1.5f;
    private const float Slack = 0.3f;

    /// <summary>How far they roll when the coat comes down, and how fast.</summary>
    private const float RollDistance = 1.2f;
    private const float RollSpeed = 4f;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCoatWearerComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGCoatWearerComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGCoatWearerComponent, WGWearCoatActionEvent>(OnWearAction);
        SubscribeLocalEvent<WGCoatWearerComponent, WGAskAcceptedEvent>(OnAccepted);
        SubscribeLocalEvent<WGCoatWearerComponent, WGWearCoatDoAfterEvent>(OnWorn);

        SubscribeLocalEvent<WGInCoatComponent, TransformSpeakerNameEvent>(OnSpeakerName);
        SubscribeLocalEvent<WGInCoatComponent, DetermineEntityLanguagesEvent>(OnLanguages);
        SubscribeLocalEvent<WGInCoatComponent, InteractionAttemptEvent>(OnInsideInteract);
        SubscribeLocalEvent<WGInCoatComponent, WGLeaveCoatActionEvent>(OnInsideLeave);
        SubscribeLocalEvent<WGInCoatComponent, MobStateChangedEvent>(OnInsideMobState);
        SubscribeLocalEvent<WGInCoatComponent, WGReformAttemptEvent>(OnInsideReform, before: [typeof(WGGestaltSystem)]);

        SubscribeLocalEvent<WGNymphCoatComponent, WGLeaveCoatActionEvent>(OnLeave);
        SubscribeLocalEvent<WGNymphCoatComponent, WGOpenLegsActionEvent>(OnOpenLegs);
        SubscribeLocalEvent<WGNymphCoatComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGNymphCoatComponent, GetVerbsEvent<InteractionVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGNymphCoatComponent, WGOpenCoatDoAfterEvent>(OnOpened);
        SubscribeLocalEvent<WGNymphCoatComponent, WGScanTargetEvent>(OnScanned);
        SubscribeLocalEvent<WGNymphCoatComponent, PickupAttemptEvent>(OnPickup);
        SubscribeLocalEvent<WGNymphCoatComponent, IsEquippingAttemptEvent>(OnEquip);
        SubscribeLocalEvent<WGNymphCoatComponent, AttackAttemptEvent>(OnAttack);
        SubscribeLocalEvent<WGNymphCoatComponent, ShotAttemptedEvent>(OnShoot);
        SubscribeLocalEvent<WGNymphCoatComponent, ThrowAttemptEvent>(OnThrow);
        SubscribeLocalEvent<WGNymphCoatComponent, UseAttemptEvent>(OnUse);
        SubscribeLocalEvent<WGNymphCoatComponent, ContainerIsInsertingAttemptEvent>(OnInserting);

        // Every way the stack can end. Update looks for fire, containers and a nymph that is gone.
        SubscribeLocalEvent<WGNymphCoatComponent, DisarmAttemptEvent>(OnShoved);
        SubscribeLocalEvent<WGNymphCoatComponent, ThrowHitByEvent>(OnThrownAt);
        SubscribeLocalEvent<WGNymphCoatComponent, DamageChangedEvent>(OnDamaged);
        SubscribeLocalEvent<WGNymphCoatComponent, KnockedDownEvent>(OnKnockedDown);
        SubscribeLocalEvent<WGNymphCoatComponent, StunnedEvent>(OnStunned);
        SubscribeLocalEvent<WGNymphCoatComponent, MobStateChangedEvent>(OnMobState);
        SubscribeLocalEvent<WGNymphCoatComponent, DidUnequipEvent>(OnUnequipped);
        SubscribeLocalEvent<WGNymphCoatComponent, PlayerDetachedEvent>(OnDetached);
        // Ahead of the mind system, which would sort out the player on its own.
        SubscribeLocalEvent<WGNymphCoatComponent, EntityTerminatingEvent>(OnTerminating, before: [typeof(MindSystem)]);

        SubscribeLocalEvent<WGWornByNymphsComponent, ContainerIsInsertingAttemptEvent>(OnPockets);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var coats = EntityQueryEnumerator<WGNymphCoatComponent>();
        while (coats.MoveNext(out var uid, out var comp))
        {
            if (comp.Apart || TerminatingOrDeleted(uid))
                continue;

            if (TryComp<FlammableComponent>(uid, out var fire) && fire.OnFire || _containers.IsEntityInContainer(uid)
                || comp.Nymphs.Any(nymph => !IsInside(uid, nymph)))
                Tip((uid, comp), true);

            if (comp.Falling)
                ComeApart((uid, comp));
        }

        var waiting = EntityQueryEnumerator<WGWaitingForCoatComponent>();
        while (waiting.MoveNext(out var uid, out var comp))
        {
            if (_timing.CurTime >= comp.Until)
                StopWaiting(uid);
        }
    }

    #region Getting in

    private void OnMapInit(Entity<WGCoatWearerComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGCoatWearerComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent, ent.Comp.ActionEntity);
    }

    private void OnWearAction(Entity<WGCoatWearerComponent> ent, ref WGWearCoatActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        TryWear(ent, args.Target);
    }

    /// <summary>
    /// Starts getting into a coat, or says why not. Nymphs that somebody plays are asked first, and a second press while they
    /// think goes ahead without them if there are two others.
    /// </summary>
    public bool TryWear(Entity<WGCoatWearerComponent> ent, EntityUid coat)
    {
        if (!CanWear(ent, coat))
            return false;

        var now = _timing.CurTime;
        FindOthers(ent, ent.Comp.Reach, out var own, out var agreed, out var silent);
        var enough = own.Count + agreed.Count >= Needed;
        if (silent.Count > 0 && now >= ent.Comp.AskedUntil)
        {
            ent.Comp.Coat = coat;
            ent.Comp.AskedUntil = now + ent.Comp.AskTime;
            foreach (var nymph in silent)
            {
                if (_ask.TryAsk(ent, nymph, AskAlert, ent.Comp.AskTime))
                    _popup.PopupEntity(Loc.GetString("wg-diona-coat-asked"), nymph, nymph, PopupType.Medium);
            }

            _popup.PopupEntity(Loc.GetString(enough ? "wg-diona-coat-ask-or-go" : "wg-diona-coat-ask"), ent, ent);
            return false;
        }

        if (enough)
            return StartWearing(ent, coat, agreed.Concat(own));

        _popup.PopupEntity(Loc.GetString("wg-diona-coat-refuse-others"), ent, ent);
        return false;
    }

    private void OnAccepted(Entity<WGCoatWearerComponent> ent, ref WGAskAcceptedEvent args)
    {
        if (args.Alert != AskAlert || !_mind.TryGetMind(args.Asked, out _, out var mind))
            return;

        // A yes is the player's, not the nymph's.
        ent.Comp.Agreed[args.Asked] = (mind.UserId, _timing.CurTime + ent.Comp.AgreeTime);
        if (!CanWear(ent, ent.Comp.Coat))
            return;

        FindOthers(ent, ent.Comp.Reach, out var own, out var agreed, out _);
        if (own.Count + agreed.Count >= Needed)
            StartWearing(ent, ent.Comp.Coat, agreed.Concat(own));
    }

    private bool StartWearing(Entity<WGCoatWearerComponent> ent, EntityUid coat, IEnumerable<EntityUid> others)
    {
        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.WearTime, new WGWearCoatDoAfterEvent(), ent, target: coat)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                MultiplyDelay = false,
                CancelDuplicate = false,
            }))
            return false;

        // One that nobody plays would wander off before the coat is on.
        foreach (var nymph in others)
        {
            if (!TryComp<HTNComponent>(nymph, out var htn))
                continue;

            var waiting = EnsureComp<WGWaitingForCoatComponent>(nymph);
            waiting.Head = ent;
            waiting.Until = _timing.CurTime + ent.Comp.WearTime + TimeSpan.FromSeconds(1);
            _htn.SetHTNEnabled((nymph, htn), false);
        }

        _popup.PopupEntity(Loc.GetString("wg-diona-coat-start", ("coat", coat)), coat, PopupType.Medium);
        return true;
    }

    /// <summary>Gives a nymph its own will back.</summary>
    private void StopWaiting(EntityUid nymph)
    {
        if (TryComp<HTNComponent>(nymph, out var htn))
            _htn.SetHTNEnabled((nymph, htn), true);

        RemCompDeferred<WGWaitingForCoatComponent>(nymph);
    }

    private bool CanWear(EntityUid head, EntityUid coat)
    {
        string? refusal = null;
        if (!_mobState.IsAlive(head) || !IsLoose(head) || HasComp<StunnedComponent>(head) || HasComp<ZombieComponent>(head))
            refusal = "wg-diona-coat-refuse-now";
        else if (TerminatingOrDeleted(coat) || !IsLongCoat(head, coat))
            refusal = "wg-diona-coat-refuse-coat";
        else if (!IsLoose(coat) || !_interaction.InRangeUnobstructed(head, coat, CoatRange + Slack))
            refusal = "wg-diona-coat-refuse-floor";

        if (refusal == null)
            return true;

        _popup.PopupEntity(Loc.GetString(refusal), head, head);
        return false;
    }

    /// <summary>Whether a coat reaches down far enough to hide three nymphs, or nearly.</summary>
    private bool IsLongCoat(EntityUid head, EntityUid coat)
    {
        return TryComp<WGCoatWearerComponent>(head, out var wearer) && HasComp<ClothingComponent>(coat) && !HasComp<ToggleableClothingComponent>(coat)
               && MetaData(coat).EntityPrototype is { } prototype
               && _prototypes.EnumerateParents(prototype, true).Any(parent => wearer.Coats.Contains(parent.ID));
    }

    /// <summary>Whether it is on the floor by itself: not carried, in a bag or in anything else.</summary>
    private bool IsLoose(EntityUid uid)
    {
        var xform = Transform(uid);
        return xform.ParentUid.IsValid() && (xform.ParentUid == xform.GridUid || xform.ParentUid == xform.MapUid);
    }

    private bool IsPlayed(EntityUid nymph)
    {
        return HasComp<ActorComponent>(nymph) || HasComp<VisitingMindComponent>(nymph) || TryComp<MindContainerComponent>(nymph, out var mind) && mind.HasMind;
    }

    /// <summary>The nymphs close by: its own that nobody plays, those whose player agreed, and those whose player hasn't.</summary>
    private void FindOthers(Entity<WGCoatWearerComponent> head, float reach, out List<EntityUid> own, out List<EntityUid> agreed, out List<EntityUid> silent)
    {
        (own, agreed, silent) = (new List<EntityUid>(), new List<EntityUid>(), new List<EntityUid>());
        if (!TryComp<WGGestaltNymphComponent>(head, out var gestalt))
            return;

        var query = EntityQueryEnumerator<WGGestaltNymphComponent>();
        while (query.MoveNext(out var uid, out var nymph))
        {
            if (uid == head.Owner || TerminatingOrDeleted(uid) || !_mobState.IsAlive(uid) || HasComp<ZombieComponent>(uid) || HasComp<StunnedComponent>(uid)
                || !IsLoose(uid) || !_interaction.InRangeUnobstructed(head.Owner, uid, reach))
                continue;

            if (!IsPlayed(uid))
            {
                // Somebody else's stomach isn't ours to stand on.
                if (nymph.Body == gestalt.Body && gestalt.Body.IsValid())
                    own.Add(uid);
                continue;
            }

            if (head.Comp.Agreed.TryGetValue(uid, out var yes) && _timing.CurTime < yes.Until && _mind.TryGetMind(uid, out _, out var mind) && mind.UserId == yes.Player)
                agreed.Add(uid);
            else if (HasComp<MindContainerComponent>(uid) && !HasComp<VisitingMindComponent>(uid))
                silent.Add(uid);
        }
    }

    private void OnWorn(Entity<WGCoatWearerComponent> ent, ref WGWearCoatDoAfterEvent args)
    {
        var waiting = EntityQueryEnumerator<WGWaitingForCoatComponent>();
        while (waiting.MoveNext(out var nymph, out var comp))
        {
            if (comp.Head == ent.Owner)
                StopWaiting(nymph);
        }

        if (args.Handled || args.Cancelled || args.Target is not { } coat)
            return;

        args.Handled = true;
        if (!CanWear(ent, coat))
            return;

        // Company first.
        FindOthers(ent, ent.Comp.Reach + Slack, out var own, out var agreed, out _);
        var others = agreed.Concat(own).Take(Needed).ToList();
        if (others.Count < Needed || !Stack(ent, coat, others))
            _popup.PopupEntity(Loc.GetString("wg-diona-coat-refuse-others"), ent, ent);
    }

    /// <summary>Makes the person out of the coat and the three, and puts the head's player in charge of it.</summary>
    private bool Stack(Entity<WGCoatWearerComponent> head, EntityUid coat, List<EntityUid> others)
    {
        if (!_mind.TryGetMind(head, out var mindId, out var mind) || mind.OwnedEntity != head.Owner || mind.VisitingEntity != null)
            return false;

        // There is no room left in the pockets, or it could carry a locker's worth.
        if (TryComp<StorageComponent>(coat, out var pockets))
            _containers.EmptyContainer(pockets.Container);

        var body = SpawnAtPosition(head.Comp.Body, Transform(head).Coordinates);
        if (!_inventory.TryEquip(body, coat, WGNymphCoatComponent.CoatSlot, silent: true, force: true))
        {
            Del(body);
            return false;
        }

        EnsureComp<WGWornByNymphsComponent>(coat);
        // The coat's own name as it was made, not what somebody wrote on it: it never passes for anyone.
        _meta.SetEntityName(body, MetaData(coat).EntityPrototype?.Name ?? Name(coat));

        var comp = Comp<WGNymphCoatComponent>(body);
        comp.Coat = coat;
        comp.Mind = mindId;
        _body.Colour(body, head);
        head.Comp.Agreed.Clear();
        head.Comp.AskedUntil = TimeSpan.Zero;
        ClimbIn((body, comp), head, WGCoatPlace.Head);
        ClimbIn((body, comp), others[0], WGCoatPlace.Middle);
        ClimbIn((body, comp), others[1], WGCoatPlace.Legs);

        _hands.AddHand(body, WGNymphCoatComponent.Sleeve, HandLocation.Right);
        Teach(body, head);
        if (HasComp<BankAccountComponent>(head))
            EnsureComp<BankAccountComponent>(body);
        EnsureComp<CargoSellBlacklistComponent>(body);
        _actions.AddAction(body, comp.LeaveAction);
        _actions.AddAction(body, comp.LegsAction);

        _mind.Visit(mindId, body, mind);
        if (mind.VisitingEntity != body)
        {
            ComeApart((body, comp));
            return false;
        }

        _popup.PopupEntity(Loc.GetString("wg-diona-coat-done"), body, PopupType.Medium);
        _popup.PopupEntity(Loc.GetString("wg-diona-coat-done-self"), body, body, PopupType.Medium);
        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(head):player} got into {ToPrettyString(coat):entity} with {ToPrettyString(others[0]):middle} and {ToPrettyString(others[1]):legs}, as {ToPrettyString(body):body}");
        return true;
    }

    private void ClimbIn(Entity<WGNymphCoatComponent> body, EntityUid nymph, WGCoatPlace place)
    {
        body.Comp.Nymphs.Add(nymph);
        if (!_containers.Insert(nymph, _containers.EnsureContainer<Container>(body, WGNymphCoatComponent.Inside)))
            return;

        var inside = EnsureComp<WGInCoatComponent>(nymph);
        inside.Body = body;
        inside.Place = place;
        if (place != WGCoatPlace.Head)
            _actions.AddAction(nymph, ref inside.LeaveActionEntity, body.Comp.LeaveAction);

        // Without this the legs can only chirp their complaints.
        if (TryComp<ReplacementAccentComponent>(nymph, out var accent))
        {
            inside.Accent = accent.Accent;
            RemComp<ReplacementAccentComponent>(nymph);
        }

        _language.UpdateEntityLanguages(nymph);
        _language.SetLanguage(nymph, CommonTongue);
        if (IsPlayed(nymph) && place != WGCoatPlace.Head)
            _popup.PopupEntity(Loc.GetString($"wg-diona-coat-you-are-{place.ToString().ToLowerInvariant()}"), nymph, nymph, PopupType.Medium);
    }

    /// <summary>The coat speaks what everyone speaks, and whatever its Diona knew.</summary>
    private void Teach(EntityUid body, EntityUid head)
    {
        var knows = EnsureComp<LanguageKnowledgeComponent>(body);
        if (TryComp<WGGestaltMemoryComponent>(head, out var memory))
        {
            var record = memory.Record;
            if (record.TransferredComponents.OfType<LanguageKnowledgeComponent>().FirstOrDefault() is { } once)
            {
                knows.SpokenLanguages = knows.SpokenLanguages.Union(once.SpokenLanguages).ToList();
                knows.UnderstoodLanguages = knows.UnderstoodLanguages.Union(once.UnderstoodLanguages).ToList();
            }
        }

        _language.UpdateEntityLanguages(body);
        _language.SetLanguage(body, CommonTongue);
    }

    #endregion

    #region Inside the coat

    private void OnSpeakerName(Entity<WGInCoatComponent> ent, ref TransformSpeakerNameEvent args)
    {
        if (TerminatingOrDeleted(ent.Comp.Body))
            return;

        args.VoiceName = Loc.GetString($"wg-diona-coat-voice-{ent.Comp.Place.ToString().ToLowerInvariant()}", ("coat", Name(ent.Comp.Body)));
        args.WgDisguised = true;
    }

    private void OnLanguages(Entity<WGInCoatComponent> ent, ref DetermineEntityLanguagesEvent args)
    {
        args.SpokenLanguages.Add(CommonTongue);
        args.UnderstoodLanguages.Add(CommonTongue);
    }

    /// <summary>There is one hand, and the head has it.</summary>
    private void OnInsideInteract(Entity<WGInCoatComponent> ent, ref InteractionAttemptEvent args)
    {
        args.Cancelled = true;
    }

    private void OnInsideLeave(Entity<WGInCoatComponent> ent, ref WGLeaveCoatActionEvent args)
    {
        if (args.Handled || !TryComp<WGNymphCoatComponent>(ent.Comp.Body, out var coat))
            return;

        args.Handled = true;
        Tip((ent.Comp.Body, coat), false);
    }

    private void OnInsideMobState(Entity<WGInCoatComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive && TryComp<WGNymphCoatComponent>(ent.Comp.Body, out var coat))
            Tip((ent.Comp.Body, coat), true);
    }

    /// <summary>Nobody grows a body in there.</summary>
    private void OnInsideReform(Entity<WGInCoatComponent> ent, ref WGReformAttemptEvent args)
    {
        args.Cancelled = true;
        _popup.PopupEntity(Loc.GetString("wg-diona-coat-refuse-reform"), ent, ent);
    }

    /// <summary>Lets ghosts take the two below the head. They leave again when the coat comes down.</summary>
    private void OnOpenLegs(Entity<WGNymphCoatComponent> ent, ref WGOpenLegsActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        var opened = false;
        foreach (var nymph in ent.Comp.Nymphs)
        {
            if (!TryComp<WGInCoatComponent>(nymph, out var inside) || inside.Open || inside.Place == WGCoatPlace.Head || IsPlayed(nymph))
                continue;

            var place = inside.Place.ToString().ToLowerInvariant();
            inside.Open = true;
            var role = EnsureComp<GhostRoleComponent>(nymph);
            role.RoleName = Loc.GetString($"wg-diona-coat-role-{place}");
            role.RoleDescription = Loc.GetString("wg-diona-coat-role-desc");
            role.RoleRules = Loc.GetString("wg-diona-coat-role-rules");
            EnsureComp<GhostTakeoverAvailableComponent>(nymph);
            opened = true;
        }

        _popup.PopupEntity(Loc.GetString(opened ? "wg-diona-coat-legs-open" : "wg-diona-coat-legs-taken"), ent, ent);
    }

    #endregion

    #region Being a person

    private void OnExamined(Entity<WGNymphCoatComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange)
            args.PushMarkup(Loc.GetString("wg-diona-coat-examine"));
    }

    private void OnGetVerbs(Entity<WGNymphCoatComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null || args.User == ent.Owner)
            return;

        var user = args.User;
        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("wg-diona-coat-verb-open"),
            Message = Loc.GetString("wg-diona-coat-verb-open-message"),
            Act = () => TryOpen(user, ent),
        });
    }

    private void TryOpen(EntityUid user, Entity<WGNymphCoatComponent> coat)
    {
        if (_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, coat.Comp.OpenTime, new WGOpenCoatDoAfterEvent(), coat, target: coat)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = true,
            }))
            _popup.PopupEntity(Loc.GetString("wg-diona-coat-opening", ("user", Identity.Entity(user, EntityManager)), ("coat", coat.Owner)), coat, PopupType.Medium);
    }

    private void OnOpened(Entity<WGNymphCoatComponent> ent, ref WGOpenCoatDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || ent.Comp.Apart)
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("wg-diona-coat-opened", ("coat", ent.Owner)), ent, PopupType.LargeCaution);
    }

    private void OnScanned(Entity<WGNymphCoatComponent> ent, ref WGScanTargetEvent args)
    {
        if (ent.Comp.Nymphs.Count > 0 && !TerminatingOrDeleted(ent.Comp.Nymphs[0]))
            args.Target = ent.Comp.Nymphs[0];
    }

    private void OnPickup(Entity<WGNymphCoatComponent> ent, ref PickupAttemptEvent args)
    {
        if (FitsHand(ent, args.Item))
            return;

        args.Cancel();
        _popup.PopupEntity(Loc.GetString("wg-diona-coat-refuse-size"), ent, ent);
    }

    private bool FitsHand(Entity<WGNymphCoatComponent> ent, EntityUid uid)
    {
        return TryComp<ItemComponent>(uid, out var item) && _items.GetSizePrototype(item.Size) <= _items.GetSizePrototype(ent.Comp.MaxSize);
    }

    /// <summary>A friend can hand it no more than it can pick up. The strip menu asks nothing else.</summary>
    private void OnInserting(Entity<WGNymphCoatComponent> ent, ref ContainerIsInsertingAttemptEvent args)
    {
        if (args.Container.ID == WGNymphCoatComponent.Sleeve && !FitsHand(ent, args.EntityUid))
            args.Cancel();
    }

    /// <summary>A hat, and no more than a hat. The coat itself is put on past this.</summary>
    private void OnEquip(Entity<WGNymphCoatComponent> ent, ref IsEquippingAttemptEvent args)
    {
        if (args.EquipTarget == ent.Owner && (args.Slot != WGNymphCoatComponent.HatSlot || !_thrown.IsSoftHat(args.Equipment, ent.Comp.MaxHat)))
            args.Cancel();
    }

    private void OnAttack(Entity<WGNymphCoatComponent> ent, ref AttackAttemptEvent args)
    {
        args.Cancel();
    }

    private void OnShoot(Entity<WGNymphCoatComponent> ent, ref ShotAttemptedEvent args)
    {
        args.Cancel();
    }

    private void OnThrow(Entity<WGNymphCoatComponent> ent, ref ThrowAttemptEvent args)
    {
        args.Cancel();
        _popup.PopupEntity(Loc.GetString("wg-diona-coat-refuse-deft"), ent, ent);
    }

    /// <summary>Needles and cuffs want a steadier hand. Going through someone's pockets is out already: it has no strip menu.</summary>
    private void OnUse(Entity<WGNymphCoatComponent> ent, ref UseAttemptEvent args)
    {
        if (!HasComp<InjectorComponent>(args.Used) && !HasComp<HyposprayComponent>(args.Used) && !HasComp<ImplanterComponent>(args.Used)
            && !HasComp<HandcuffComponent>(args.Used))
            return;

        args.Cancel();
        _popup.PopupEntity(Loc.GetString("wg-diona-coat-refuse-deft"), ent, ent);
    }

    private void OnPockets(Entity<WGWornByNymphsComponent> ent, ref ContainerIsInsertingAttemptEvent args)
    {
        if (args.Container.ID == StorageComponent.ContainerId)
            args.Cancel();
    }

    #endregion

    #region Coming apart

    private void OnLeave(Entity<WGNymphCoatComponent> ent, ref WGLeaveCoatActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        Tip(ent, false);
    }

    /// <summary>The attempt is enough. Most shoves only throw a person off balance, and this one has none.</summary>
    private void OnShoved(Entity<WGNymphCoatComponent> ent, ref DisarmAttemptEvent args)
    {
        Tip(ent, true);
    }

    private void OnThrownAt(Entity<WGNymphCoatComponent> ent, ref ThrowHitByEvent args)
    {
        Tip(ent, true);
    }

    private void OnDamaged(Entity<WGNymphCoatComponent> ent, ref DamageChangedEvent args)
    {
        if (args.DamageDelta is not { } delta || DamageSpecifier.GetPositive(delta) is not { } harm || harm.GetTotal() <= 0)
            return;

        ent.Comp.Hurt += harm;
        Tip(ent, true);
    }

    /// <summary>Slips, jumps and crashes of a ship all come to this.</summary>
    private void OnKnockedDown(Entity<WGNymphCoatComponent> ent, ref KnockedDownEvent args)
    {
        Tip(ent, true);
    }

    private void OnStunned(Entity<WGNymphCoatComponent> ent, ref StunnedEvent args)
    {
        Tip(ent, true);
    }

    private void OnMobState(Entity<WGNymphCoatComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive)
            Tip(ent, true);
    }

    private void OnUnequipped(Entity<WGNymphCoatComponent> ent, ref DidUnequipEvent args)
    {
        if (args.Slot == WGNymphCoatComponent.CoatSlot)
            Tip(ent, true);
    }

    /// <summary>The head's player went away: a lost connection, a ghost command, an admin's hand.</summary>
    private void OnDetached(Entity<WGNymphCoatComponent> ent, ref PlayerDetachedEvent args)
    {
        Tip(ent, false);
    }

    private void OnTerminating(Entity<WGNymphCoatComponent> ent, ref EntityTerminatingEvent args)
    {
        ComeApart(ent);
    }

    /// <summary>Brings the stack down in the next tick. Nothing can be moved about in the middle of a hit.</summary>
    private void Tip(Entity<WGNymphCoatComponent> ent, bool dazed)
    {
        // Taking the coat off is a part of coming apart, not another reason for it.
        if (ent.Comp.Apart)
            return;

        ent.Comp.Falling = true;
        ent.Comp.Dazed |= dazed;
    }

    private bool IsInside(EntityUid body, EntityUid nymph)
    {
        return !TerminatingOrDeleted(nymph) && _containers.TryGetContainer(body, WGNymphCoatComponent.Inside, out var inside) && inside.Contains(nymph)
               && _mobState.IsAlive(nymph);
    }

    /// <summary>The end of it, whatever the reason: player, coat, hat, what the hand held and three nymphs all come out.</summary>
    private void ComeApart(Entity<WGNymphCoatComponent> ent)
    {
        if (ent.Comp.Apart)
            return;

        ent.Comp.Apart = true;
        if (TryComp<MindComponent>(ent.Comp.Mind, out var mind) && mind.VisitingEntity == ent.Owner)
            _mind.UnVisit(ent.Comp.Mind, mind);

        // Its whole ship or world is going, and everyone on it.
        if (TerminatingOrDeleted(Transform(ent).ParentUid))
            return;

        foreach (var item in _inventory.GetHandOrInventoryEntities(ent.Owner).ToList())
        {
            _transform.DropNextTo(item, ent.Owner);
        }

        if (!TerminatingOrDeleted(ent.Comp.Coat))
            RemComp<WGWornByNymphsComponent>(ent.Comp.Coat);

        // In a locker they stay in the locker.
        var open = !_containers.IsEntityInContainer(ent);
        EntityCoordinates? where = open ? _transform.GetMoverCoordinates(ent) : null;
        if (ent.Comp.Dazed)
            _popup.PopupCoordinates(Loc.GetString("wg-diona-coat-fall", ("coat", ent.Owner)), _transform.GetMoverCoordinates(ent), PopupType.LargeCaution);

        var way = _random.NextAngle();
        var share = ent.Comp.Hurt / 3f;
        if (_containers.TryGetContainer(ent, WGNymphCoatComponent.Inside, out var inside))
        {
            foreach (var nymph in inside.ContainedEntities.ToArray())
            {
                if (TerminatingOrDeleted(nymph) || !_containers.Remove(nymph, inside, force: true, destination: where))
                    continue;

                ClimbOut(nymph);
                way += Angle.FromDegrees(120);
                if (!ent.Comp.Dazed)
                    continue;

                _stun.TryParalyze(nymph, ent.Comp.Daze, true);
                if (open)
                    _throwing.TryThrow(nymph, way.ToVec() * RollDistance, RollSpeed, playSound: false, doSpin: false);
                if (share.GetTotal() > 0)
                    _damageable.TryChangeDamage(nymph, share, ignoreResistances: true);
            }
        }

        if (!TerminatingOrDeleted(ent))
            QueueDel(ent);
    }

    /// <summary>Makes a plain nymph of one again, and sends home whoever was only there for the coat.</summary>
    private void ClimbOut(EntityUid nymph)
    {
        if (!TryComp<WGInCoatComponent>(nymph, out var inside))
            return;

        var (accent, opened) = (inside.Accent, inside.Open);
        _actions.RemoveAction(nymph, inside.LeaveActionEntity);
        RemComp<WGInCoatComponent>(nymph);
        _language.UpdateEntityLanguages(nymph);
        if (accent != null)
            EnsureComp<ReplacementAccentComponent>(nymph).Accent = accent;

        if (!opened)
            return;

        RemComp<GhostTakeoverAvailableComponent>(nymph);
        RemComp<GhostRoleComponent>(nymph);
        // The Diona needs its nymph back to be itself again.
        if (_mind.TryGetMind(nymph, out var guest, out var mind))
            _mind.TransferTo(guest, null, ghostCheckOverride: true, mind: mind);
    }

    #endregion
}