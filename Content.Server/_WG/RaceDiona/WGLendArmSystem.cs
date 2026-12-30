using System.Linq;
using Content.Server._WG.Augments;
using Content.Server._WG.BodyRig;
using Content.Server._WG.Dormancy;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.Synthetics;
using Content.Server._WG.Wolfmed.Wounds;
using Content.Server.Administration.Logs;
using Content.Server.Body.Components;
using Content.Server.GameTicking;
using Content.Shared._Shitmed.Body.Events;
using Content.Shared._Shitmed.Body.Part;
using Content.Shared._Shitmed.Cybernetics;
using Content.Shared._Shitmed.Medical.Surgery.Steps;
using Content.Shared._WG.Augments;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.PlayerAsk;
using Content.Shared._WG.RaceDiona;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared._WG.Wolfmed.Compat;
using Content.Shared.Actions;
using Content.Shared.Alert;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Rejuvenate;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceDiona;

/// <summary>
/// Lend an arm: a Diona pulls off one of its arms and it takes hold on someone's stump, where the nymph in it still answers to
/// the Diona. This makes, ends and mends the loan. What the arm does on its wearer is in WGLendArmSystem.Tricks.
/// </summary>
/// <remarks>The arm is one and the same entity all along: on the Diona, on the wearer, or inside the nymph that carries it home.</remarks>
public sealed partial class WGLendArmSystem : EntitySystem
{
    [Dependency] private BodyRigSystem _bodyRig = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedBodySystem _parts = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHumanoidAppearanceSystem _humanoid = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCrowdSystem _crowd = default!;
    [Dependency] private WGDionaBodySystem _body = default!;
    [Dependency] private WGDormancySystem _dormancy = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;
    [Dependency] private WGSyntheticLimbSystem _limbs = default!;
    [Dependency] private WolfmedBodySystem _detach = default!;
    [Dependency] private WolfmedNecrosisSystem _necrosis = default!;

    private static readonly ProtoId<AlertPrototype> AskAlert = "WGArmAsk";

    /// <summary>How near a nymph has to be to become an arm again, in tiles.</summary>
    private const float ClimbRange = 1.6f;

    private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(1);
    private TimeSpan _nextCheck;

    /// <summary>Set while this system takes an arm off or puts one on, which is no accident.</summary>
    private bool _moving;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGArmLenderComponent, GetVerbsEvent<InnateVerb>>(OnOfferVerbs);
        SubscribeLocalEvent<WGArmLenderComponent, GetVerbsEvent<Verb>>(OnLenderVerbs);
        SubscribeLocalEvent<WGArmLenderComponent, WGAskAcceptedEvent>(OnAccepted);
        SubscribeLocalEvent<WGArmLenderComponent, WGLendArmDoAfterEvent>(OnLent);
        SubscribeLocalEvent<WGArmLenderComponent, RejuvenateEvent>(OnRejuvenate);
        SubscribeLocalEvent<WGArmLenderComponent, ComponentShutdown>(OnLenderShutdown);
        SubscribeLocalEvent<WGLentArmComponent, EntityTerminatingEvent>(OnArmGone);
        SubscribeLocalEvent<WGArmWearerComponent, BodyPartRemovedEvent>(OnPartRemoved);
        SubscribeLocalEvent<WGArmWearerComponent, WGOperationAttemptEvent>(OnOperation);
        SubscribeLocalEvent<WGArmWearerComponent, BeforeGibbedEvent>(OnWearerGibbed);
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevel);
        SubscribeLocalEvent<WGArmWearerComponent, GetVerbsEvent<Verb>>(OnWearerVerbs);
        SubscribeLocalEvent<WGArmWearerComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGArmNymphComponent, GetVerbsEvent<Verb>>(OnNymphVerbs);
        InitializeTricks();
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _nextCheck)
            return;

        _nextCheck = now + CheckEvery;
        // Set aside bodies too: an arm on one put away in cryosleep comes home.
        var due = new List<Entity<WGLentArmComponent>>();
        var arms = AllEntityQuery<WGLentArmComponent>();
        while (arms.MoveNext(out var uid, out var arm))
        {
            due.Add((uid, arm));
        }

        foreach (var arm in due)
        {
            if (!TerminatingOrDeleted(arm))
                Look(arm, now);
        }

        var lenders = EntityQueryEnumerator<WGArmLenderComponent>();
        while (lenders.MoveNext(out var uid, out var lender))
        {
            if (lender.Regrowing != null && now >= lender.NextRegrow)
                Regrow((uid, lender), now);
        }
    }

    private void Look(Entity<WGLentArmComponent> arm, TimeSpan now)
    {
        if (arm.Comp.Held != null && now >= arm.Comp.HoldsUntil)
            Release(arm);

        var lender = arm.Comp.Lender;
        if (TerminatingOrDeleted(lender) || Paused(lender) || _mobState.IsDead(lender))
        {
            arm.Comp.WithersAt ??= now + (CompOrNull<WGArmLenderComponent>(lender)?.WitherTime ?? TimeSpan.FromMinutes(10));
            if (now >= arm.Comp.WithersAt)
            {
                Wither(arm);
                return;
            }
        }
        else
            arm.Comp.WithersAt = null;

        if (arm.Comp.Loose || arm.Comp.Wearer is { } wearer && Paused(wearer))
        {
            BecomeNymph(arm);
            return;
        }

        if (arm.Comp.Nymph is { } nymph)
            GoHome(arm, nymph);
    }

    #region Offering

    private void OnOfferVerbs(Entity<WGArmLenderComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.User != ent.Owner || args.Target == ent.Owner || FindArm(ent, args.Target) == null)
            return;

        var target = args.Target;
        args.Verbs.Add(new InnateVerb
        {
            Text = Loc.GetString("wg-diona-arm-verb-offer"),
            Message = Loc.GetString("wg-diona-arm-verb-offer-message"),
            Act = () => TryOffer(ent, target),
        });
    }

    /// <summary>An arm of a Diona's that would fit where someone lost theirs, and where it goes. It keeps at least one for itself.</summary>
    private (Entity<BodyPartComponent> Arm, EntityUid Parent, string Slot)? FindArm(Entity<WGArmLenderComponent> ent, EntityUid target)
    {
        if (ent.Comp.Lent != null || ent.Comp.Regrowing != null || !HasComp<HumanoidAppearanceComponent>(target) || HasComp<WGArmWearerComponent>(target))
            return null;

        var own = _parts.GetBodyChildrenOfType(ent, BodyPartType.Arm).Where(part => !HasComp<WGLentArmComponent>(part.Id)).ToList();
        if (own.Count < 2)
            return null;

        foreach (var (id, part) in own)
        {
            if (!IsPlain(ent, (id, part)))
                continue;

            // The place has to have held an arm: nobody grows a new one.
            if (_limbs.TryFindSocket(target, (id, part), out var parent, out var slot)
                && (TryComp<BodyRigSocketsComponent>(parent, out _) || TryComp<BodyPartComponent>(parent, out var on) && on.Children.ContainsKey(slot)))
                return ((id, part), parent, slot);
        }

        return null;
    }

    /// <summary>Only wood of its own has a nymph in it: no other arm, and none with anything put in it, from the shoulder to the fingers.</summary>
    private bool IsPlain(Entity<WGArmLenderComponent> ent, Entity<BodyPartComponent> arm)
    {
        var side = arm.Comp.Symmetry;
        return _parts.GetBodyPartChildren(arm, arm.Comp).All(part =>
            Prototype(part.Id)?.ID is { } id
            && (ent.Comp.NewArms.TryGetValue(side, out var wood) && wood.Id == id || ent.Comp.NewHands.TryGetValue(side, out wood) && wood.Id == id)
            && !HasComp<CyberneticsComponent>(part.Id) && !HasComp<WGAugmentPaidComponent>(part.Id)
            && part.Component.OnAdd is not { Count: > 0 } && CompOrNull<WGPartUpgradeKeysComponent>(part.Id)?.Keys.Count is null or 0);
    }

    /// <summary>Nothing is put in an arm that is on loan, nor on the end of it: it would go home with the arm.</summary>
    private void OnOperation(Entity<WGArmWearerComponent> ent, ref WGOperationAttemptEvent args)
    {
        var worked = args.Part;
        if ((args.Step == null || HasComp<SurgeryAddPartStepComponent>(args.Step)) && _parts.GetBodyPartChildren(ent.Comp.Arm).Any(part => part.Id == worked))
        {
            args.Cancelled = true;
            _popup.PopupEntity(Loc.GetString("wg-diona-refuse-operation"), ent, args.User);
        }
    }

    private bool CanLend(Entity<WGArmLenderComponent> ent, EntityUid target)
    {
        if (!_body.CanAct(ent))
            return false;

        if (FindArm(ent, target) != null && !_mobState.IsDead(target))
            return true;

        _popup.PopupEntity(Loc.GetString("wg-diona-arm-refuse-fit"), target, ent);
        return false;
    }

    /// <summary>Asks someone whether they want the arm. The question says what it can do to them.</summary>
    public bool TryOffer(Entity<WGArmLenderComponent> ent, EntityUid target)
    {
        if (!CanLend(ent, target))
            return false;

        if (!HasComp<ActorComponent>(target) || !_ask.TryAsk(ent, target, AskAlert, ent.Comp.AskTime))
        {
            _popup.PopupEntity(Loc.GetString("wg-diona-arm-refuse-asked"), target, ent);
            return false;
        }

        ent.Comp.Asked = target;
        _popup.PopupEntity(Loc.GetString("wg-diona-arm-ask", ("user", Identity.Entity(ent, EntityManager))), target, target, PopupType.Medium);
        _popup.PopupEntity(Loc.GetString("wg-diona-arm-ask-self"), target, ent);
        return true;
    }

    private void OnAccepted(Entity<WGArmLenderComponent> ent, ref WGAskAcceptedEvent args)
    {
        if (args.Alert != AskAlert || args.Asked != ent.Comp.Asked)
            return;

        ent.Comp.Asked = null;
        if (CanLend(ent, args.Asked))
            StartLending(ent, args.Asked);
    }

    private void StartLending(Entity<WGArmLenderComponent> ent, EntityUid target)
    {
        if (_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.LendTime, new WGLendArmDoAfterEvent(), ent, target: target)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                MultiplyDelay = false,
            }))
            _popup.PopupEntity(Loc.GetString("wg-diona-arm-start", ("user", Identity.Entity(ent, EntityManager))), ent, PopupType.Medium);
    }

    private void OnLent(Entity<WGArmLenderComponent> ent, ref WGLendArmDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } target)
            return;

        args.Handled = true;
        if (CanLend(ent, target))
            Lend(ent, target);
    }

    /// <summary>Moves an arm from a Diona to someone at once. False if none fits.</summary>
    public bool Lend(Entity<WGArmLenderComponent> ent, EntityUid target)
    {
        if (FindArm(ent, target) is not { } found)
            return false;

        var arm = found.Arm;
        // Read off the Diona while the arm is still on it.
        ent.Comp.Markings.Clear();
        foreach (var (part, _) in _parts.GetBodyPartChildren(arm, arm.Comp))
        {
            foreach (var (layer, markings) in EnsureComp<BodyPartAppearanceComponent>(part).Markings)
            {
                ent.Comp.Markings[layer] = markings.Select(marking => new Marking(marking.MarkingId, marking.MarkingColors.ToList())).ToList();
            }
        }

        ent.Comp.Before = LooksOf(ent, arm);
        if (!TakeOff(ent, arm))
            return false;

        var before = LooksOf(target, arm);
        var lent = EnsureComp<WGLentArmComponent>(arm);
        lent.Lender = ent;
        lent.Side = arm.Comp.Symmetry;
        ent.Comp.Lent = arm;
        if (!PutOn(target, arm, found.Parent, found.Slot))
        {
            BecomeNymph((arm, lent));
            return false;
        }

        lent.Wearer = target;
        var wearer = EnsureComp<WGArmWearerComponent>(target);
        wearer.Arm = arm;
        wearer.Before = before;
        foreach (var action in ent.Comp.Actions)
        {
            if (_actions.AddAction(ent, action) is { } added)
                ent.Comp.ActionEntities.Add(added);
        }

        _popup.PopupEntity(Loc.GetString("wg-diona-arm-lent", ("user", Identity.Entity(ent, EntityManager)), ("target", Identity.Entity(target, EntityManager))),
            target, PopupType.Medium);
        _adminLog.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(ent):player} lent {ToPrettyString(arm):entity} to {ToPrettyString(target):target}");
        return true;
    }

    #endregion

    #region Taking off and putting on

    private bool TakeOff(EntityUid body, Entity<BodyPartComponent> arm)
    {
        var hung = HungFrom(arm);
        _moving = true;
        var off = _detach.TryDetachPart(arm);
        if (off)
            PutTogether(hung);
        _moving = false;
        if (off)
            Show(body, arm, false);

        return off;
    }

    /// <summary>The hand on an arm, and whatever else hangs from it. A part comes after the one it hangs from.</summary>
    private List<(EntityUid On, string Slot, EntityUid Part)> HungFrom(Entity<BodyPartComponent> arm)
    {
        var hung = new List<(EntityUid On, string Slot, EntityUid Part)>();
        foreach (var (id, _) in _parts.GetBodyPartChildren(arm, arm.Comp).ToList())
        {
            if (id != arm.Owner && _parts.GetParentPartAndSlotOrNull(id) is { } place)
                hung.Add((place.Parent, place.Slot, id));
        }

        return hung;
    }

    /// <summary>Puts the hand back on an arm. The body system drops whatever hangs from a part that comes off.</summary>
    private void PutTogether(List<(EntityUid On, string Slot, EntityUid Part)> hung)
    {
        foreach (var (on, slot, part) in hung)
        {
            if (!TerminatingOrDeleted(on) && !TerminatingOrDeleted(part) && TryComp<BodyPartComponent>(part, out var comp) && comp.Body == null
                && _parts.GetParentPartOrNull(part) == null)
                _parts.AttachPart(on, slot, part, part: comp);
        }
    }

    private bool PutOn(EntityUid body, Entity<BodyPartComponent> arm, EntityUid parent, string slot)
    {
        // The nymph kept it alive, however long it was on its way.
        foreach (var (part, _) in _parts.GetBodyPartChildren(arm, arm.Comp).ToList())
        {
            _necrosis.KeptAlive(part);
        }

        if (!Comp<BodyPartComponent>(parent).Children.ContainsKey(slot))
            _parts.TryCreatePartSlot(parent, slot, arm.Comp.PartType, out _);

        // A body only takes note of the part that is put on it, so the hand goes on by itself after the arm.
        var hung = HungFrom(arm);
        foreach (var (on, slotId, part) in hung)
        {
            if (_containers.TryGetContainer(on, SharedBodySystem.GetPartSlotContainerId(slotId), out var socket))
                _containers.Remove(part, socket, force: true, destination: _transform.GetMoverCoordinates(body));
        }

        _moving = true;
        var stock = _bodyRig.HoldStock(body, arm);
        var attachedArm = _parts.AttachPart(parent, slot, arm, part: arm.Comp);
        PutTogether(hung);
        if (attachedArm)
            _bodyRig.GiveStock(arm, stock);
        else
            stock?.Active = false;
        _moving = false;
        if (!attachedArm)
            return false;

        // Both were switched off when they came off.
        var enable = new BodyPartEnableChangedEvent(true);
        RaiseLocalEvent(arm, ref enable);
        foreach (var (_, _, part) in hung)
        {
            RaiseLocalEvent(part, ref enable);
        }

        var attached = new BodyPartAttachedEvent(arm);
        RaiseLocalEvent(body, ref attached);
        Show(body, arm, true);
        return true;
    }

    /// <summary>Shows or hides the arm and the hand on a body's sprite, as they look themselves.</summary>
    private void Show(EntityUid body, Entity<BodyPartComponent> arm, bool visible)
    {
        if (!TryComp<HumanoidAppearanceComponent>(body, out var humanoid))
            return;

        foreach (var (part, comp) in _parts.GetBodyPartChildren(arm, arm.Comp))
        {
            if (comp.ToHumanoidLayers() is not { } layer)
                continue;

            if (visible && TryComp<BodyPartAppearanceComponent>(part, out var look))
            {
                if (look.ID is { } id)
                    _humanoid.SetBaseLayerId(body, layer, id, false, humanoid);
                _humanoid.SetBaseLayerColor(body, layer, look.Color, false, humanoid);
            }

            _humanoid.SetLayerVisibility((body, humanoid), layer, visible, null);
        }

        Dirty(body, humanoid);
    }

    /// <summary>What a body's own arm and hand on that side look like, to give back once the wooden ones are gone.</summary>
    private Dictionary<HumanoidVisualLayers, CustomBaseLayerInfo?> LooksOf(EntityUid body, Entity<BodyPartComponent> arm)
    {
        var looks = new Dictionary<HumanoidVisualLayers, CustomBaseLayerInfo?>();
        if (!TryComp<HumanoidAppearanceComponent>(body, out var humanoid))
            return looks;

        foreach (var (_, comp) in _parts.GetBodyPartChildren(arm, arm.Comp))
        {
            if (comp.ToHumanoidLayers() is { } layer)
                looks[layer] = humanoid.CustomBaseLayers.TryGetValue(layer, out var look) ? look : null;
        }

        return looks;
    }

    /// <summary>Whoever wore the arm doesn't any more: the look of their own comes back, for when they get another.</summary>
    private void StopWearing(EntityUid wearer)
    {
        if (TerminatingOrDeleted(wearer) || !TryComp<WGArmWearerComponent>(wearer, out var comp))
            return;

        GiveLooksBack(wearer, comp.Before);
        RemComp<WGArmWearerComponent>(wearer);
    }

    /// <summary>Puts back how a body's arm looks. A Diona's own takes its colour from the body again, whatever the season.</summary>
    private void GiveLooksBack(EntityUid body, Dictionary<HumanoidVisualLayers, CustomBaseLayerInfo?> looks)
    {
        if (!TryComp<HumanoidAppearanceComponent>(body, out var humanoid))
            return;

        foreach (var (layer, look) in looks)
        {
            if (look is { } own)
                humanoid.CustomBaseLayers[layer] = own;
            else
                humanoid.CustomBaseLayers.Remove(layer);
        }

        Dirty(body, humanoid);
    }

    /// <summary>Anything but this system took the arm off: a surgeon, a blast, the wearer's end.</summary>
    private void OnPartRemoved(Entity<WGArmWearerComponent> ent, ref BodyPartRemovedEvent args)
    {
        if (_moving || !TryComp<WGLentArmComponent>(ent.Comp.Arm, out var arm) || arm.Loose)
            return;

        // Only the hand cut off leaves the arm on.
        if (args.Part.Owner != ent.Comp.Arm)
            return;

        arm.Loose = true;
        arm.Hung = HungFrom(args.Part);
    }

    /// <summary>Ahead of the blast, which would take the hand off the arm for good.</summary>
    private void OnWearerGibbed(Entity<WGArmWearerComponent> ent, ref BeforeGibbedEvent args)
    {
        if (TryComp<WGLentArmComponent>(ent.Comp.Arm, out var arm))
            End((ent.Comp.Arm, arm));
    }

    #endregion

    #region Ending

    private void OnLenderVerbs(Entity<WGArmLenderComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (args.User != ent.Owner || ent.Comp.Lent is not { } arm || !TryComp<WGLentArmComponent>(arm, out var lent) || lent.Wearer == null)
            return;

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("wg-diona-arm-verb-end-lender"),
            Act = () => End((arm, lent)),
        });
    }

    private void OnWearerVerbs(Entity<WGArmWearerComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!TryComp<WGLentArmComponent>(ent.Comp.Arm, out var arm))
            return;

        var lent = new Entity<WGLentArmComponent>(ent.Comp.Arm, arm);
        if (args.User == arm.Lender && args.CanAccess)
        {
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("wg-diona-arm-verb-end-lender"),
                Act = () => End(lent),
            });
        }

        if (args.User != ent.Owner)
            return;

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("wg-diona-arm-verb-end-wearer"),
            Act = () => End(lent),
        });

        if (!args.CanInteract)
            return;

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("wg-diona-arm-verb-slap"),
            Message = Loc.GetString("wg-diona-arm-verb-slap-message"),
            Act = () => Slap(ent),
        });
    }

    private void OnExamined(Entity<WGArmWearerComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange)
            args.PushMarkup(Loc.GetString("wg-diona-arm-examine", ("user", Identity.Entity(ent, EntityManager))));
    }

    /// <summary>Ends a loan: the arm lets go, and a nymph carries it home.</summary>
    public void End(Entity<WGLentArmComponent> arm)
    {
        if (arm.Comp.Wearer != null && !TerminatingOrDeleted(arm))
            BecomeNymph(arm);
    }

    /// <summary>Takes the arm off whoever has it, and puts it in a nymph.</summary>
    private void BecomeNymph(Entity<WGLentArmComponent> arm)
    {
        // It is one already.
        if (arm.Comp.Nymph != null)
        {
            arm.Comp.Loose = false;
            return;
        }

        Release(arm);
        arm.Comp.Loose = false;
        PutTogether(arm.Comp.Hung);
        arm.Comp.Hung.Clear();
        var lender = arm.Comp.Lender;
        var where = Transform(arm).Coordinates;
        if (arm.Comp.Wearer is { } wearer)
        {
            arm.Comp.Wearer = null;
            // Someone put away for good leaves it no way home.
            if (!TerminatingOrDeleted(wearer))
                where = Transform(Paused(wearer) && !TerminatingOrDeleted(lender) ? lender : wearer).Coordinates;
            if (TryComp<BodyPartComponent>(arm, out var part) && part.Body == wearer)
                TakeOff(wearer, (arm, part));
            StopWearing(wearer);
        }

        RemoveActions(lender);
        var nymph = SpawnAtPosition(CompOrNull<WGArmLenderComponent>(lender)?.Nymph ?? "WGArmNymph", where);
        var comp = Comp<WGArmNymphComponent>(nymph);
        comp.Arm = arm;
        arm.Comp.Nymph = nymph;
        _body.Colour(nymph, lender);
        _crowd.MakePart(nymph);
        _containers.Insert(arm.Owner, _containers.EnsureContainer<ContainerSlot>(nymph, WGArmNymphComponent.Container), force: true);
        _popup.PopupEntity(Loc.GetString("wg-diona-arm-off"), nymph, PopupType.Medium);
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(arm):entity} of {ToPrettyString(lender):player} came off and is in {ToPrettyString(nymph):target}");
    }

    /// <summary>At the end of the round every arm is where it belongs, before bodies are looked over and saved.</summary>
    private void OnRunLevel(GameRunLevelChangedEvent args)
    {
        if (args.New != GameRunLevel.PostRound)
            return;

        var arms = new List<Entity<WGLentArmComponent>>();
        var query = AllEntityQuery<WGLentArmComponent>();
        while (query.MoveNext(out var uid, out var arm))
        {
            arms.Add((uid, arm));
        }

        foreach (var arm in arms)
        {
            BecomeNymph(arm);
            if (arm.Comp.Nymph is not { } nymph || !TryComp<WGArmNymphComponent>(nymph, out var comp) || !TryComp<WGArmLenderComponent>(arm.Comp.Lender, out var lender)
                || TerminatingOrDeleted(arm.Comp.Lender))
                continue;

            TakeBack((arm.Comp.Lender, lender), (nymph, comp), false, true);
        }
    }

    private void RemoveActions(EntityUid lender)
    {
        if (!TryComp<WGArmLenderComponent>(lender, out var comp))
            return;

        foreach (var action in comp.ActionEntities)
        {
            _actions.RemoveAction(lender, action);
        }

        comp.ActionEntities.Clear();
    }

    private void GoHome(Entity<WGLentArmComponent> arm, EntityUid nymph)
    {
        if (TerminatingOrDeleted(nymph) || _mobState.IsDead(nymph))
        {
            QueueDel(arm);
            return;
        }

        if (!TryComp<WGArmNymphComponent>(nymph, out var comp) || !TryComp<WGArmLenderComponent>(arm.Comp.Lender, out var lender)
            || !_mobState.IsAlive(arm.Comp.Lender))
            return;

        if (TakeBack((arm.Comp.Lender, lender), (nymph, comp), false) || comp.Walking
            || !_transform.InRange(Transform(nymph).Coordinates, Transform(arm.Comp.Lender).Coordinates, comp.WalkRange))
            return;

        comp.Walking = true;
        _crowd.ComeRightUp(nymph);
        _crowd.WalkTo(nymph, arm.Comp.Lender);
    }

    private void OnNymphVerbs(Entity<WGArmNymphComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !TryComp<WGArmLenderComponent>(args.User, out var lender) || lender.Lent != ent.Comp.Arm)
            return;

        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("wg-diona-arm-verb-take"),
            Act = () => TakeBack((user, lender), ent, true),
        });
    }

    /// <summary>A nymph that reached its Diona is an arm of it again.</summary>
    public bool TakeBack(Entity<WGArmLenderComponent> ent, Entity<WGArmNymphComponent> nymph, bool tell, bool anywhere = false)
    {
        var arm = nymph.Comp.Arm;
        if (!_mobState.IsAlive(ent) || !_mobState.IsAlive(nymph)
            || !anywhere && (_containers.IsEntityInContainer(nymph) || _containers.IsEntityInContainer(ent)
                             || !_transform.InRange(Transform(ent).Coordinates, Transform(nymph).Coordinates, ClimbRange))
            || !TryComp<BodyPartComponent>(arm, out var part) || ent.Comp.Lent != arm)
            return false;

        if (!_limbs.TryFindSocket(ent, (arm, part), out var parent, out var slot) || !PutOn(ent, (arm, part), parent, slot))
        {
            if (tell)
                _popup.PopupEntity(Loc.GetString("wg-diona-arm-refuse-place"), ent, ent);
            return false;
        }

        GiveLooksBack(ent, ent.Comp.Before);
        ent.Comp.Lent = null;
        RemComp<WGLentArmComponent>(arm);
        _popup.PopupEntity(Loc.GetString("wg-diona-arm-home", ("user", Identity.Entity(ent, EntityManager))), ent, PopupType.Medium);
        _body.DropGear(nymph);
        QueueDel(nymph);
        return true;
    }

    /// <summary>The arm of a Diona that is no more: it falls off as dead wood.</summary>
    private void Wither(Entity<WGLentArmComponent> arm)
    {
        Release(arm);
        if (arm.Comp.Wearer is { } wearer && TryComp<BodyPartComponent>(arm, out var part) && part.Body == wearer)
        {
            _popup.PopupEntity(Loc.GetString("wg-diona-arm-withered"), wearer, PopupType.MediumCaution);
            TakeOff(wearer, (arm, part));
        }

        if (arm.Comp.Nymph is { } nymph && !TerminatingOrDeleted(nymph))
        {
            _body.DropGear(nymph);
            QueueDel(nymph);
        }

        QueueDel(arm);
    }

    /// <summary>Whatever became of the arm, its Diona has to grow another.</summary>
    private void OnArmGone(Entity<WGLentArmComponent> ent, ref EntityTerminatingEvent args)
    {
        Release(ent);
        if (ent.Comp.Wearer is { } wearer)
            StopWearing(wearer);

        if (TerminatingOrDeleted(ent.Comp.Lender) || !TryComp<WGArmLenderComponent>(ent.Comp.Lender, out var lender) || lender.Lent != ent.Owner)
            return;

        RemoveActions(ent.Comp.Lender);
        lender.Lent = null;
        lender.Regrowing = ent.Comp.Side;
        lender.Regrown = TimeSpan.Zero;
        lender.NextRegrow = _timing.CurTime + lender.RegrowInterval;
        _popup.PopupEntity(Loc.GetString("wg-diona-arm-lost"), ent.Comp.Lender, ent.Comp.Lender, PopupType.LargeCaution);
    }

    private void OnLenderShutdown(Entity<WGArmLenderComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            RemoveActions(ent);
    }

    #endregion

    #region Growing another

    private void OnRejuvenate(Entity<WGArmLenderComponent> ent, ref RejuvenateEvent args)
    {
        if (ent.Comp.Regrowing != null)
            GrowArm(ent);
    }

    private void Regrow(Entity<WGArmLenderComponent> ent, TimeSpan now)
    {
        ent.Comp.NextRegrow = now + ent.Comp.RegrowInterval;
        if (!_mobState.IsAlive(ent) || !_body.InBrightLight(ent))
            return;

        var mend = new WGNaturalMendAttemptEvent();
        RaiseLocalEvent(ent, ref mend);
        if (mend.Cancelled)
            return;

        ent.Comp.Regrown += ent.Comp.RegrowInterval;
        if (ent.Comp.Regrown >= ent.Comp.RegrowTime)
            GrowArm(ent);
    }

    private void GrowArm(Entity<WGArmLenderComponent> ent)
    {
        if (ent.Comp.Regrowing is not { } side)
            return;

        ent.Comp.Regrowing = null;
        if (!ent.Comp.NewArms.TryGetValue(side, out var newArm))
            return;

        var arm = SpawnAttachedTo(newArm, Transform(ent).Coordinates);
        // A surgeon may have given it another meanwhile.
        if (!TryComp<BodyPartComponent>(arm, out var part) || !_limbs.TryFindSocket(ent, (arm, part), out var parent, out var slot)
            || !PutOn(ent, (arm, part), parent, slot))
        {
            Del(arm);
            return;
        }

        if (ent.Comp.NewHands.TryGetValue(side, out var newHand) && _parts.GetBodyPartChildren(arm, part).All(child => child.Component.PartType != BodyPartType.Hand))
        {
            var hand = SpawnAttachedTo(newHand, Transform(ent).Coordinates);
            if (!TryComp<BodyPartComponent>(hand, out var handPart)
                || !_parts.TryCreatePartSlotAndAttach(arm, $"{side.ToString().ToLowerInvariant()} hand", hand, BodyPartType.Hand, child: handPart))
                Del(hand);
        }

        // New parts read their look off the body, whose own arm this is.
        foreach (var (child, _) in _parts.GetBodyPartChildren(arm, part))
        {
            var look = EnsureComp<BodyPartAppearanceComponent>(child);
            look.Markings = ent.Comp.Markings.Where(pair => pair.Key == look.Type).ToDictionary(pair => pair.Key, pair => pair.Value);
            Dirty(child, look);
        }

        Show(ent, (arm, part), true);
        GiveLooksBack(ent, ent.Comp.Before);
        foreach (var marking in ent.Comp.Markings.Values.SelectMany(list => list))
        {
            _humanoid.AddMarking(ent, marking.MarkingId, marking.MarkingColors.ToList(), sync: true, forced: true);
        }

        _popup.PopupEntity(Loc.GetString("wg-diona-arm-regrown"), ent, ent, PopupType.Medium);
    }

    #endregion
}
