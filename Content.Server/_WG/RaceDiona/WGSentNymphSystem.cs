using System.Linq;
using System.Numerics;
using Content.Server._EinsteinEngines.Language;
using Content.Server._WG.Dormancy;
using Content.Server._WG.RaceVulpkanin;
using Content.Server.Administration.Logs;
using Content.Server.Body.Components;
using Content.Server.Chat.Systems;
using Content.Server.Mind;
using Content.Server.NPC.HTN;
using Content.Shared._WG.RaceDiona;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared.Access.Components;
using Content.Shared.Actions;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Buckle.Components;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Item;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.Nutrition;
using Content.Shared.PDA;
using Content.Shared.Popups;
using Content.Shared.Rejuvenate;
using Content.Shared.Species.Components;
using Content.Shared.SSDIndicator;
using Content.Shared.Stunnable;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceDiona;

/// <summary>
/// Send one out: a Diona lets its stomach or its lungs climb down as a nymph, and its player goes along as a visitor whose
/// own body stays behind, standing. Whatever is done to that body brings them back. The organ in the body stands for the
/// nymph that is out, so if the body comes apart meanwhile the two don't both become one.
/// </summary>
public sealed partial class WGSentNymphSystem : EntitySystem
{
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private LanguageSystem _language = default!;
    [Dependency] private MindSystem _mind = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedBodySystem _bodies = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedCuffableSystem _cuffs = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedItemSystem _items = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGBuriedCacheSystem _caches = default!;
    [Dependency] private WGDionaBodySystem _body = default!;
    [Dependency] private WGDormancySystem _dormancy = default!;

    private static readonly WGNymphPart[] Parts = [WGNymphPart.Stomach, WGNymphPart.Lungs];

    /// <summary>How near a nymph has to be to climb back in, in tiles.</summary>
    private const float ClimbRange = 1.6f;

    /// <summary>How long a nymph that climbed back in stays as hurt as it was.</summary>
    private static readonly TimeSpan HurtTime = TimeSpan.FromMinutes(10);

    private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(1);
    private TimeSpan _nextCheck;

    /// <summary>Bodies that lost a nymph in this tick.</summary>
    private readonly List<EntityUid> _reeling = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGNymphSenderComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGNymphSenderComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGNymphSenderComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
        SubscribeLocalEvent<WGNymphSenderComponent, WGSendNymphDoAfterEvent>(OnSent);
        SubscribeLocalEvent<WGNymphSenderComponent, WGShutEyesActionEvent>(OnShutEyes);
        SubscribeLocalEvent<WGNymphSenderComponent, DamageChangedEvent>(OnDamaged);
        SubscribeLocalEvent<WGNymphSenderComponent, IngestionAttemptEvent>(OnIngest);
        SubscribeLocalEvent<WGNymphSenderComponent, BeforeStaminaDamageEvent>(OnStamina);
        SubscribeLocalEvent<WGNymphSenderComponent, RejuvenateEvent>(OnRejuvenate);

        SubscribeLocalEvent<WGNymphAwayComponent, MobStateChangedEvent>(OnAwayMobState);
        SubscribeLocalEvent<WGNymphAwayComponent, CuffedStateChangeEvent>(OnAwayCuffed);
        SubscribeLocalEvent<WGNymphAwayComponent, PullStartedMessage>(OnAwayPulled);
        SubscribeLocalEvent<WGNymphAwayComponent, BuckledEvent>(OnAwayBuckled);
        SubscribeLocalEvent<WGNymphAwayComponent, StunnedEvent>(OnAwayStunned);
        SubscribeLocalEvent<WGNymphAwayComponent, KnockedDownEvent>(OnAwayKnockedDown);
        SubscribeLocalEvent<WGNymphAwayComponent, EntGotInsertedIntoContainerMessage>(OnAwayInserted);
        SubscribeLocalEvent<WGNymphAwayComponent, EntParentChangedMessage>(OnAwayMoved);
        SubscribeLocalEvent<WGNymphAwayComponent, BeforeGibbedEvent>(OnAwayGibbed);
        SubscribeLocalEvent<WGNymphAwayComponent, ExaminedEvent>(OnAwayExamined);
        // Ahead of the mind system, which would leave the player in whichever of the two is still there for good.
        SubscribeLocalEvent<WGNymphAwayComponent, EntityTerminatingEvent>(OnAwayTerminating, before: [typeof(MindSystem)]);
        SubscribeLocalEvent<WGSentNymphComponent, EntityTerminatingEvent>(OnNymphTerminating, before: [typeof(MindSystem)]);

        SubscribeLocalEvent<WGSentNymphComponent, MobStateChangedEvent>(OnNymphMobState);
        SubscribeLocalEvent<WGSentNymphComponent, PlayerDetachedEvent>(OnNymphDetached);
        SubscribeLocalEvent<WGSentNymphComponent, WGOpenEyesActionEvent>(OnOpenEyes);
        SubscribeLocalEvent<WGSentNymphComponent, WGNymphDropActionEvent>(OnDrop);
        SubscribeLocalEvent<WGSentNymphComponent, GetVerbsEvent<InnateVerb>>(OnNymphVerbs);
    }

    private void OnMapInit(Entity<WGNymphSenderComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.LookActionEntity, ent.Comp.LookAction);
    }

    private void OnShutdown(Entity<WGNymphSenderComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent, ent.Comp.LookActionEntity);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        Reel();
        if (now < _nextCheck)
            return;

        _nextCheck = now + CheckEvery;
        // Paused ones too: a body someone was changed out of is set aside.
        var away = AllEntityQuery<WGNymphAwayComponent>();
        while (away.MoveNext(out var uid, out var comp))
        {
            if (!TryComp<WGNymphSenderComponent>(uid, out var sender) || Paused(uid) || !InReach((uid, sender), comp.Nymph))
            {
                ComeBack(uid, "wg-diona-nymph-back-far");
                continue;
            }

            if (TryComp<WGSentNymphComponent>(comp.Nymph, out var nymph) && now >= nymph.NextChirp)
            {
                nymph.NextChirp = now + nymph.ChirpTime;
                _chat.TryEmoteWithChat(comp.Nymph, "Chirp", ignoreActionBlocker: true, forceEmote: true);
            }
        }

        var senders = EntityQueryEnumerator<WGNymphSenderComponent>();
        while (senders.MoveNext(out var uid, out var sender))
        {
            if (sender.Regrowing.Count == 0 || now < sender.NextRegrow)
                continue;

            sender.NextRegrow = now + sender.RegrowInterval;
            if (!_mobState.IsAlive(uid) || !_body.InBrightLight(uid))
                continue;

            var mend = new WGNaturalMendAttemptEvent();
            RaiseLocalEvent(uid, ref mend);
            if (mend.Cancelled)
                continue;

            // One at a time.
            var part = sender.Regrowing.Keys.Min();
            sender.Regrowing[part] += sender.RegrowInterval;
            if (sender.Regrowing[part] < sender.RegrowTime)
                continue;

            sender.Regrowing.Remove(part);
            _popup.PopupEntity(Loc.GetString("wg-diona-nymph-regrown", ("part", PartName(part))), uid, uid, PopupType.Medium);
        }
    }

    private string PartName(WGNymphPart part)
    {
        return Loc.GetString($"wg-diona-nymph-part-{part.ToString().ToLowerInvariant()}");
    }

    /// <summary>Whether a body has a part to itself: not climbed down, and not lost.</summary>
    private static bool Has(WGNymphSenderComponent sender, WGNymphPart part)
    {
        return !(sender.Out != null && sender.OutPart == part) && !sender.Regrowing.ContainsKey(part);
    }

    #region Letting go and climbing back

    private void OnGetVerbs(Entity<WGNymphSenderComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (ent.Comp.Out is { } nymph)
        {
            if ((args.User == ent.Owner || args.User == nymph) && CanClimbBack(ent, nymph))
            {
                args.Verbs.Add(new Verb
                {
                    Text = Loc.GetString(args.User == nymph ? "wg-diona-nymph-verb-climb" : "wg-diona-nymph-verb-take"),
                    Act = () => TryTakeBack(ent),
                });
            }

            return;
        }

        if (args.User != ent.Owner || !args.CanInteract)
            return;

        var category = new VerbCategory("wg-diona-nymph-verbs", null);
        foreach (var part in Parts)
        {
            if (!Has(ent.Comp, part) || !HasOrgan(ent, part))
                continue;

            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString($"wg-diona-nymph-part-{part.ToString().ToLowerInvariant()}.menu"),
                Message = Loc.GetString($"wg-diona-nymph-message-{part.ToString().ToLowerInvariant()}"),
                Category = category,
                Act = () => TrySend(ent, part),
            });
        }
    }

    /// <summary>Starts letting a nymph go, or tells the Diona why it can't.</summary>
    public bool TrySend(Entity<WGNymphSenderComponent> ent, WGNymphPart part)
    {
        if (!_body.CanAct(ent) || !CanSend(ent, part))
            return false;

        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.SendTime, new WGSendNymphDoAfterEvent(part), ent)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                MultiplyDelay = false,
                CancelDuplicate = false,
            }))
            return false;

        _popup.PopupEntity(Loc.GetString("wg-diona-nymph-send-start"), ent, ent);
        return true;
    }

    private bool IsPlayed(EntityUid nymph)
    {
        return HasComp<ActorComponent>(nymph) || HasComp<VisitingMindComponent>(nymph) || TryComp<MindContainerComponent>(nymph, out var mind) && mind.HasMind;
    }

    /// <summary>Whether the organ a nymph would come from is in the body. One cut out is a nymph already.</summary>
    private bool HasOrgan(EntityUid body, WGNymphPart part)
    {
        return _bodies.GetBodyOrgans(body).Any(organ => TryComp<NymphComponent>(organ.Id, out var nymph) && PartOf(nymph.EntityPrototype.Id) == part);
    }

    /// <summary>Whether a part can leave the body as a nymph: it is there, and no other is out.</summary>
    public bool CanLetOut(Entity<WGNymphSenderComponent> ent, WGNymphPart part)
    {
        return ent.Comp.Out == null && Has(ent.Comp, part) && HasOrgan(ent, part);
    }

    private bool CanSend(Entity<WGNymphSenderComponent> ent, WGNymphPart part)
    {
        if (CanLetOut(ent, part) && IsLeftAlone(ent))
            return true;

        _popup.PopupEntity(Loc.GetString("wg-diona-nymph-refuse-send"), ent, ent);
        return false;
    }

    /// <summary>Whether a body stands on its own feet, held by nobody and inside nothing.</summary>
    private bool IsLeftAlone(EntityUid uid)
    {
        var xform = Transform(uid);
        // Someone carried over a shoulder is parented to whoever carries them.
        return (xform.ParentUid == xform.GridUid || xform.ParentUid == xform.MapUid)
               && !_containers.IsEntityInContainer(uid) && !(TryComp<PullableComponent>(uid, out var pullable) && pullable.BeingPulled)
               && !(TryComp<BuckleComponent>(uid, out var buckle) && buckle.Buckled);
    }

    /// <summary>Makes the nymph a part climbs down as. Check <see cref="CanLetOut"/> first.</summary>
    public EntityUid LetOut(Entity<WGNymphSenderComponent> ent, WGNymphPart part)
    {
        var nymph = SpawnAtPosition(ent.Comp.Nymph, Transform(ent).Coordinates);
        var comp = Comp<WGSentNymphComponent>(nymph);
        comp.Body = ent;
        ent.Comp.Out = nymph;
        ent.Comp.OutPart = part;
        _body.Colour(nymph, ent);

        // It has no will of its own, and it is a part of someone: it can't grow a body for itself.
        RemComp<HTNComponent>(nymph);
        RemComp<ReformComponent>(nymph);
        _containers.EnsureContainer<ContainerSlot>(nymph, WGSentNymphComponent.Mouth);
        _actions.AddAction(nymph, comp.ReturnAction);
        _actions.AddAction(nymph, comp.DropAction);
        if (TryComp<LanguageKnowledgeComponent>(ent, out var knows))
        {
            var knowledge = EnsureComp<LanguageKnowledgeComponent>(nymph);
            knowledge.SpokenLanguages = new(knows.SpokenLanguages);
            knowledge.UnderstoodLanguages = new(knows.UnderstoodLanguages);
            _language.UpdateEntityLanguages(nymph);
        }

        if (ent.Comp.Hurt.Remove(part, out var hurt) && _timing.CurTime < hurt.Until)
            _damageable.TryChangeDamage(nymph, hurt.Damage, ignoreResistances: true, interruptsDoAfters: false);

        return nymph;
    }

    private void OnSent(Entity<WGNymphSenderComponent> ent, ref WGSendNymphDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        if (!_body.CanAct(ent) || !CanSend(ent, args.Part))
            return;

        var nymph = LetOut(ent, args.Part);

        _popup.PopupEntity(Loc.GetString("wg-diona-nymph-sent", ("user", Identity.Entity(ent, EntityManager))), ent, PopupType.Medium);
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(ent):player} sent out {ToPrettyString(nymph):entity}");
        var sent = new WGNymphSentEvent(nymph, args.Part);
        RaiseLocalEvent(ent, ref sent);
        if (!sent.Handled)
            TryLook(ent);
    }

    private bool CanClimbBack(Entity<WGNymphSenderComponent> ent, EntityUid nymph)
    {
        return _mobState.IsAlive(ent) && _mobState.IsAlive(nymph) && !_containers.IsEntityInContainer(nymph) && !_containers.IsEntityInContainer(ent)
               && _transform.InRange(Transform(ent).Coordinates, Transform(nymph).Coordinates, ClimbRange);
    }

    /// <summary>Takes the nymph back in, if it is close and nobody else is in it.</summary>
    public bool TryTakeBack(Entity<WGNymphSenderComponent> ent)
    {
        if (ent.Comp.Out is not { } nymph || !CanClimbBack(ent, nymph))
            return false;

        ComeBack(ent, null);
        var recall = new WGNymphRecallEvent(nymph);
        RaiseLocalEvent(ent, ref recall);
        if (IsPlayed(nymph))
        {
            _popup.PopupEntity(Loc.GetString("wg-diona-nymph-refuse-played"), ent, ent);
            return false;
        }

        if (TryComp<DamageableComponent>(nymph, out var damageable) && damageable.TotalDamage > 0)
            ent.Comp.Hurt[ent.Comp.OutPart] = (new DamageSpecifier(damageable.Damage), _timing.CurTime + HurtTime);

        DropCarried(nymph);
        _body.DropGear(nymph);
        ent.Comp.Out = null;
        _popup.PopupEntity(Loc.GetString("wg-diona-nymph-taken", ("user", Identity.Entity(ent, EntityManager))), ent);
        Del(nymph);
        return true;
    }

    /// <summary>
    /// Called for a nymph an organ has just turned into. If that organ's nymph is out already, the new one goes and the one
    /// that is out takes its place among the body's nymphs. True if it did. One that was lost counts as grown again, or its
    /// Diona could never be whole.
    /// </summary>
    public bool TakesPlaceOf(EntityUid body, EntityUid nymph)
    {
        if (!TryComp<WGNymphSenderComponent>(body, out var sender) || sender.Out is not { } sent || PartOf(MetaData(nymph).EntityPrototype?.ID) != sender.OutPart
            || !TryComp<WGGestaltNymphComponent>(sent, out var gestalt))
            return false;

        gestalt.Body = body;
        sender.Out = null;
        QueueDel(nymph);
        return true;
    }

    private static WGNymphPart? PartOf(string? nymph)
    {
        return nymph switch
        {
            "OrganDionaNymphStomach" => WGNymphPart.Stomach,
            "OrganDionaNymphLungs" => WGNymphPart.Lungs,
            _ => null,
        };
    }

    /// <summary>What a nymph takes with it when it dies: it is gone, its Diona reels, and another has to grow.</summary>
    private void Lose(EntityUid nymph, WGSentNymphComponent comp)
    {
        if (TerminatingOrDeleted(comp.Body) || !TryComp<WGNymphSenderComponent>(comp.Body, out var sender) || sender.Out != nymph)
            return;

        ComeBack(comp.Body, null);
        sender.Out = null;
        sender.Regrowing[sender.OutPart] = TimeSpan.Zero;
        sender.NextRegrow = _timing.CurTime + sender.RegrowInterval;
        _reeling.Add(comp.Body);
        _popup.PopupEntity(Loc.GetString("wg-diona-nymph-lost", ("part", PartName(sender.OutPart))), comp.Body, comp.Body, PopupType.LargeCaution);
    }

    /// <summary>
    /// Stuns whoever lost a nymph, a tick later. Falling throws what the hands hold, and that may be the very thing that is being deleted.
    /// </summary>
    private void Reel()
    {
        if (_reeling.Count == 0)
            return;

        var bodies = _reeling.ToArray();
        _reeling.Clear();
        foreach (var body in bodies)
        {
            if (!TerminatingOrDeleted(body) && TryComp<WGNymphSenderComponent>(body, out var sender))
                _stun.TryParalyze(body, sender.LossStun, true);
        }
    }

    private void OnNymphMobState(Entity<WGSentNymphComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Alive || EntityManager.IsQueuedForDeletion(ent))
            return;

        // The body it was part of is gone, so it is a nymph like any other now.
        if (TerminatingOrDeleted(ent.Comp.Body) || CompOrNull<WGNymphSenderComponent>(ent.Comp.Body)?.Out != ent.Owner)
            return;

        Lose(ent, ent.Comp);
        DropCarried(ent);
        _body.DropGear(ent);
        SpawnAtPosition(ent.Comp.Remains, Transform(ent).Coordinates);
        QueueDel(ent);
    }

    private void OnNymphTerminating(Entity<WGSentNymphComponent> ent, ref EntityTerminatingEvent args)
    {
        Lose(ent, ent.Comp);
    }

    #endregion

    #region Looking through it

    private void OnShutEyes(Entity<WGNymphSenderComponent> ent, ref WGShutEyesActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (ent.Comp.Out == null)
            _popup.PopupEntity(Loc.GetString("wg-diona-nymph-refuse-none"), ent, ent);
        else if (_body.CanAct(ent))
            TryLook(ent);
    }

    /// <summary>Puts the player in the nymph that is out, as a visitor, and leaves the body standing.</summary>
    public bool TryLook(Entity<WGNymphSenderComponent> ent)
    {
        if (ent.Comp.Out is not { } nymph || WhyNotLook(ent, nymph) is { } refusal && Refuse(ent, refusal))
            return false;

        if (!_mind.TryGetMind(ent, out var mindId, out var mind) || mind.OwnedEntity != ent.Owner || mind.VisitingEntity != null)
            return false;

        _physics.SetLinearVelocity(ent, Vector2.Zero);
        var away = EnsureComp<WGNymphAwayComponent>(ent);
        away.Nymph = nymph;
        away.Mind = mindId;
        _mind.Visit(mindId, nymph, mind);
        if (mind.VisitingEntity != nymph)
        {
            RemComp<WGNymphAwayComponent>(ent);
            return false;
        }

        // Its player hasn't left the game.
        if (TryComp<SSDIndicatorComponent>(ent, out var ssd))
        {
            ssd.IsSSD = false;
            Dirty(ent, ssd);
        }

        if (TryComp<WGSentNymphComponent>(nymph, out var comp))
            comp.NextChirp = _timing.CurTime + comp.ChirpTime;
        _popup.PopupEntity(Loc.GetString("wg-diona-nymph-look"), nymph, nymph);
        return true;
    }

    private bool Refuse(EntityUid uid, string refusal)
    {
        _popup.PopupEntity(Loc.GetString(refusal), uid, uid);
        return true;
    }

    private string? WhyNotLook(Entity<WGNymphSenderComponent> ent, EntityUid nymph)
    {
        if (_timing.CurTime < ent.Comp.LastHit + ent.Comp.HurtWait)
            return "wg-diona-nymph-refuse-hurt";

        if (!IsLeftAlone(ent))
            return "wg-diona-nymph-refuse-held";

        if (IsPlayed(nymph))
            return "wg-diona-nymph-refuse-played";

        return InReach(ent, nymph) ? null : "wg-diona-nymph-refuse-far";
    }

    /// <summary>Whether a nymph that someone else walks is still near enough to its body.</summary>
    public bool IsInReach(EntityUid body, EntityUid nymph)
    {
        return TryComp<WGNymphSenderComponent>(body, out var sender) && InReach((body, sender), nymph);
    }

    /// <summary>Whether a nymph is alive on the same map as its body, or the same world, and not too far off.</summary>
    private bool InReach(Entity<WGNymphSenderComponent> ent, EntityUid nymph)
    {
        if (TerminatingOrDeleted(nymph) || !_mobState.IsAlive(nymph) || Transform(ent).MapUid is not { } here || Transform(nymph).MapUid is not { } there
            || here != there && (_dormancy.PlanetOf(here) is not { } world || world != _dormancy.PlanetOf(there)))
            return false;

        return Vector2.Distance(_transform.GetWorldPosition(ent), _transform.GetWorldPosition(nymph)) <= ent.Comp.Range;
    }

    /// <summary>Brings a player back to their body, which opens its eyes. The nymph stays where it is.</summary>
    private void ComeBack(EntityUid body, string? reason)
    {
        if (!TryComp<WGNymphAwayComponent>(body, out var away) || away.LifeStage > ComponentLifeStage.Running)
            return;

        var nymph = away.Nymph;
        var mindId = away.Mind;
        RemComp<WGNymphAwayComponent>(body);
        // A mind that has gone elsewhere, as a ghost or by an admin's hand, is left there.
        if (TryComp<MindComponent>(mindId, out var mind) && mind.VisitingEntity == nymph)
            _mind.UnVisit(mindId, mind);

        // Leaving only marks this for removal, and until it is gone the nymph counts as visited and can't be again.
        if (!TerminatingOrDeleted(nymph) && TryComp<VisitingMindComponent>(nymph, out var visit) && visit.MindId == null)
            RemComp(nymph, visit);

        if (reason != null && !TerminatingOrDeleted(body))
            _popup.PopupEntity(Loc.GetString(reason), body, body, PopupType.MediumCaution);
    }

    private void OnOpenEyes(Entity<WGSentNymphComponent> ent, ref WGOpenEyesActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        ComeBack(ent.Comp.Body, null);
    }

    /// <summary>The player left the nymph some other way: a ghost command, a lost connection.</summary>
    private void OnNymphDetached(Entity<WGSentNymphComponent> ent, ref PlayerDetachedEvent args)
    {
        if (!TerminatingOrDeleted(ent.Comp.Body))
            ComeBack(ent.Comp.Body, null);
    }

    #endregion

    #region The body left behind

    private void OnDamaged(Entity<WGNymphSenderComponent> ent, ref DamageChangedEvent args)
    {
        if (args.DamageDelta is not { } delta || DamageSpecifier.GetPositive(delta).GetTotal() < 1)
            return;

        ent.Comp.LastHit = _timing.CurTime;
        ComeBack(ent, "wg-diona-nymph-back-hurt");
    }

    private void OnAwayMobState(Entity<WGNymphAwayComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive)
            ComeBack(ent, "wg-diona-nymph-back-hurt");
    }

    private void OnAwayCuffed(Entity<WGNymphAwayComponent> ent, ref CuffedStateChangeEvent args)
    {
        if (TryComp<CuffableComponent>(ent, out var cuffs) && _cuffs.IsCuffed((ent.Owner, cuffs)))
            ComeBack(ent, "wg-diona-nymph-back-touched");
    }

    private void OnAwayPulled(Entity<WGNymphAwayComponent> ent, ref PullStartedMessage args)
    {
        if (args.PulledUid == ent.Owner)
            ComeBack(ent, "wg-diona-nymph-back-touched");
    }

    private void OnAwayBuckled(Entity<WGNymphAwayComponent> ent, ref BuckledEvent args)
    {
        ComeBack(ent, "wg-diona-nymph-back-touched");
    }

    private void OnAwayStunned(Entity<WGNymphAwayComponent> ent, ref StunnedEvent args)
    {
        ComeBack(ent, "wg-diona-nymph-back-hurt");
    }

    private void OnAwayKnockedDown(Entity<WGNymphAwayComponent> ent, ref KnockedDownEvent args)
    {
        ComeBack(ent, "wg-diona-nymph-back-hurt");
    }

    private void OnAwayInserted(Entity<WGNymphAwayComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        ComeBack(ent, "wg-diona-nymph-back-touched");
    }

    /// <summary>Picked up and carried, or off its ship: nothing else tells of being lifted.</summary>
    private void OnAwayMoved(Entity<WGNymphAwayComponent> ent, ref EntParentChangedMessage args)
    {
        if (!TerminatingOrDeleted(ent))
            ComeBack(ent, "wg-diona-nymph-back-touched");
    }

    private void OnAwayGibbed(Entity<WGNymphAwayComponent> ent, ref BeforeGibbedEvent args)
    {
        ComeBack(ent, null);
    }

    private void OnAwayTerminating(Entity<WGNymphAwayComponent> ent, ref EntityTerminatingEvent args)
    {
        ComeBack(ent, null);
    }

    private void OnAwayExamined(Entity<WGNymphAwayComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-diona-nymph-examine-away", ("user", Identity.Entity(ent, EntityManager))));
    }

    /// <summary>No stomach, no supper.</summary>
    private void OnIngest(Entity<WGNymphSenderComponent> ent, ref IngestionAttemptEvent args)
    {
        if (args.Cancelled || Has(ent.Comp, WGNymphPart.Stomach))
            return;

        args.Cancel();
        _popup.PopupEntity(Loc.GetString("wg-diona-nymph-no-stomach"), ent, ent);
    }

    private void OnStamina(Entity<WGNymphSenderComponent> ent, ref BeforeStaminaDamageEvent args)
    {
        if (args.Value > 0f && !Has(ent.Comp, WGNymphPart.Lungs))
            args.Value *= ent.Comp.NoLungsStamina;
    }

    private void OnRejuvenate(Entity<WGNymphSenderComponent> ent, ref RejuvenateEvent args)
    {
        ent.Comp.Regrowing.Clear();
        ent.Comp.Hurt.Clear();
        ent.Comp.LastHit = TimeSpan.MinValue;
    }

    #endregion

    #region What the nymph carries

    private void OnNymphVerbs(Entity<WGSentNymphComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.User != ent.Owner || !CanCarry(ent, args.Target))
            return;

        var item = args.Target;
        args.Verbs.Add(new InnateVerb
        {
            Text = Loc.GetString("wg-diona-nymph-verb-carry"),
            Act = () => TryCarry(ent, item),
        });
    }

    private bool CanCarry(Entity<WGSentNymphComponent> ent, EntityUid item)
    {
        return !_containers.IsEntityInContainer(ent) && IsSmallAndLoose(item, ent.Comp.MaxSize);
    }

    /// <summary>Small loose things only: nobody, no part of anybody, and nothing that opens doors.</summary>
    public bool IsSmallAndLoose(EntityUid item, ProtoId<ItemSizePrototype> size)
    {
        return TryComp<ItemComponent>(item, out var comp) && _items.GetSizePrototype(comp.Size) <= _items.GetSizePrototype(size)
               && !Transform(item).Anchored && !_containers.IsEntityInContainer(item)
               && !HasComp<OrganComponent>(item) && !HasComp<BodyPartComponent>(item) && !HoldsCard(item) && !_caches.HoldsSomeone(item);
    }

    /// <summary>Whether something is an ID card or a PDA, or has one anywhere in it, as a wallet does.</summary>
    public bool HoldsCard(EntityUid item)
    {
        if (HasComp<IdCardComponent>(item) || HasComp<PdaComponent>(item))
            return true;

        var children = Transform(item).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (HoldsCard(child))
                return true;
        }

        return false;
    }

    /// <summary>Picks one small thing up from the ground.</summary>
    public bool TryCarry(Entity<WGSentNymphComponent> ent, EntityUid item)
    {
        var mouth = _containers.EnsureContainer<ContainerSlot>(ent, WGSentNymphComponent.Mouth);
        if (mouth.ContainedEntity != null)
        {
            _popup.PopupEntity(Loc.GetString("wg-diona-nymph-mouth-full"), ent, ent);
            return false;
        }

        return _mobState.IsAlive(ent) && CanCarry(ent, item) && _containers.Insert(item, mouth);
    }

    private void OnDrop(Entity<WGSentNymphComponent> ent, ref WGNymphDropActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        DropCarried(ent);
    }

    /// <summary>Lets a nymph drop what it carries. Does nothing to one that was never sent out.</summary>
    public void DropCarried(EntityUid nymph)
    {
        if (_containers.TryGetContainer(nymph, WGSentNymphComponent.Mouth, out var mouth))
            _containers.EmptyContainer(mouth);
    }

    #endregion
}
