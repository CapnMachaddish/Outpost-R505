using Content.Server._CorvaxNext.Silicons.Borgs;
using Content.Server._NF.Shipyard.Systems;
using Content.Server._WG.AiCores;
using Content.Server._WG.Cyborgs;
using Content.Server.Mind;
using Content.Shared._CorvaxNext.Silicons.Borgs.Components;
using Content.Shared._WG.CoreUpload;
using Content.Shared.Bed.Cryostorage;
using Content.Shared.Body.Organ;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.Radio.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Standing;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.CoreUpload;

public sealed partial class WGCoreUploadSystem
{
    private static readonly TimeSpan Check = TimeSpan.FromSeconds(1);

    /// <summary>The systems that would otherwise deal with the player of a core that goes.</summary>
    private static readonly Type[] BeforeLoss = { typeof(MindSystem), typeof(WGAiCoreLossSystem) };

    /// <summary>How much hunger or thirst is let run up before it is made good, so that it isn't sent every second.</summary>
    private const float Appetite = 1f;

    [Dependency] private AiRemoteControlSystem _remotes = default!;
    [Dependency] private HungerSystem _hunger = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ShipyardSystem _shipyard = default!;
    [Dependency] private ThirstSystem _thirst = default!;
    [Dependency] private WGAiCoreLossSystem _coreLoss = default!;
    [Dependency] private WGBorgRadioKeysServerSystem _radioKeys = default!;

    private readonly List<Entity<WGCoreMindComponent>> _minds = new();
    private TimeSpan _nextCheck;

    private void InitializeHome()
    {
        SubscribeLocalEvent<WGCoreMindComponent, WGReturnToBodyActionEvent>(OnReturnAction);
        SubscribeLocalEvent<WGCoreMindComponent, WGCoreReturnDoAfterEvent>(OnReturnDoAfter);
        SubscribeLocalEvent<WGCoreMindComponent, EntGotRemovedFromContainerMessage>(OnBrainTaken);
        SubscribeLocalEvent<WGCoreMindComponent, EntityTerminatingEvent>(OnBrainLost, before: BeforeLoss);
        SubscribeLocalEvent<WGCoreMindComponent, ComponentShutdown>(OnMindShutdown);

        SubscribeLocalEvent<WGCoreOccupiedComponent, AnchorStateChangedEvent>(OnCoreUnbolted);
        SubscribeLocalEvent<WGCoreOccupiedComponent, EntityTerminatingEvent>(OnCoreLost, before: BeforeLoss);

        SubscribeLocalEvent<WGEmptyBodyComponent, ExaminedEvent>(OnBodyExamined);
        SubscribeLocalEvent<WGEmptyBodyComponent, StandAttemptEvent>(OnBodyStand);
        SubscribeLocalEvent<WGEmptyBodyComponent, ContainerGettingInsertedAttemptEvent>(OnBodyInserted);
        SubscribeLocalEvent<WGEmptyBodyComponent, MobStateChangedEvent>(OnBodyState);
        SubscribeLocalEvent<WGEmptyBodyComponent, MindAddedMessage>(OnBodyTaken);
        SubscribeLocalEvent<WGEmptyBodyComponent, EntityTerminatingEvent>(OnBodyLost, before: BeforeLoss);
        SubscribeLocalEvent<WGEmptyBodyComponent, ComponentShutdown>(OnBodyShutdown);
    }

    /// <summary>
    /// Once a second, lets go of the body of a mind that left the core some other way, as by ghosting, and of a body with another brain in it.
    /// </summary>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextCheck)
            return;

        _nextCheck = _timing.CurTime + Check;
        _minds.Clear();
        var query = AllEntityQuery<WGCoreMindComponent>();
        while (query.MoveNext(out var uid, out var comp))
            _minds.Add((uid, comp));

        foreach (var ent in _minds)
        {
            if (!IsAway(ent))
                RemComp(ent, ent.Comp);
            else if (ent.Comp.Body is { } body && !TerminatingOrDeleted(body))
            {
                if (!HasBrain(body, ent.Comp.BodyBrain) && BrainOf(body) != null)
                    GiveUpBody(ent, body);
                else
                    KeepFed(body);
            }
        }
    }

    /// <summary>
    /// A body of flesh gets no hungrier or thirstier than its mind left it, as nobody is there to feed it. It breathes, bleeds, heals and
    /// dies like any other.
    /// </summary>
    private void KeepFed(EntityUid body)
    {
        if (!TryComp(body, out WGEmptyBodyComponent? empty) || _mobState.IsDead(body))
            return;

        if (empty.Hunger is { } fed && TryComp<HungerComponent>(body, out var hunger) && _hunger.GetHunger(hunger) < fed - Appetite)
            _hunger.SetHunger(body, fed, hunger);

        if (empty.Thirst is { } watered && TryComp<ThirstComponent>(body, out var thirst) && thirst.CurrentThirst < watered - Appetite)
            _thirst.SetThirst(body, thirst, watered);
    }

    /// <summary>Whether the mind is still the AI's, in the core or out in a cyborg.</summary>
    private bool IsAway(Entity<WGCoreMindComponent> ent)
    {
        return CompOrNull<MindComponent>(ent.Comp.Mind)?.OwnedEntity is { } now
               && (now == ent.Owner || CompOrNull<AiRemoteControllerComponent>(now)?.AiHolder == ent.Owner);
    }

    #region Going back

    /// <summary>Whether a mind can wake up in this body: it lives, and still has its brain.</summary>
    private bool CanLiveIn(EntityUid? body)
    {
        return body is { } uid && !TerminatingOrDeleted(uid) && TryComp(uid, out WGEmptyBodyComponent? empty) && !_mobState.IsDead(uid)
               && TryComp(empty.Brain, out WGCoreMindComponent? mind) && HasBrain(uid, mind.BodyBrain);
    }

    /// <summary>Whether the brain that was in a body when its mind left is still there.</summary>
    private bool HasBrain(EntityUid body, EntityUid? brain)
    {
        if (TryComp<BorgChassisComponent>(body, out var chassis))
            return chassis.BrainEntity != null && chassis.BrainEntity == brain;

        return brain == null || CompOrNull<OrganComponent>(brain.Value)?.Body == body;
    }

    private void OnReturnAction(Entity<WGCoreMindComponent> ent, ref WGReturnToBodyActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        TryStartReturn(ent);
    }

    /// <summary>How long going back into the body takes.</summary>
    public TimeSpan ReturnTime(Entity<WGCoreMindComponent> ent)
    {
        return CompOrNull<WGCoreHostComponent>(ent.Comp.Core)?.ReturnTime ?? TimeSpan.FromSeconds(10);
    }

    /// <summary>Begins to go back into the body, or says why it can't.</summary>
    public bool TryStartReturn(Entity<WGCoreMindComponent> ent)
    {
        if (ReturnRefusal(ent) is { } refusal)
        {
            _popup.PopupCursor(Loc.GetString(refusal), ent, PopupType.Medium);
            return false;
        }

        EnsureComp<DoAfterComponent>(ent);
        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ReturnTime(ent), new WGCoreReturnDoAfterEvent(), ent)
        {
            NeedHand = false,
            RequireCanInteract = false,
            BreakOnMove = false,
            BreakOnDamage = false,
            MultiplyDelay = false,
        });
    }

    private LocId? ReturnRefusal(Entity<WGCoreMindComponent> ent)
    {
        if (ent.Comp.Body is not { } body || TerminatingOrDeleted(body))
            return "wg-core-refuse-body-gone";

        if (!CanLiveIn(body))
            return "wg-core-refuse-no-body";

        return _links.CanReach(ent, body) ? null : "wg-core-refuse-reach";
    }

    private void OnReturnDoAfter(Entity<WGCoreMindComponent> ent, ref WGCoreReturnDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        if (ReturnRefusal(ent) is { } refusal)
            _popup.PopupCursor(Loc.GetString(refusal), ent, PopupType.Medium);
        else
            ComeHome(ent, "wg-core-home");
    }

    /// <summary>Whether someone in a core has a body to go back to instead of leaving the round.</summary>
    public bool HasLivingBody(EntityUid brain)
    {
        return TryComp(brain, out WGCoreMindComponent? comp) && IsAway((brain, comp)) && CanLiveIn(comp.Body);
    }

    /// <summary>Whether someone in a core can go back to their body from where they are.</summary>
    public bool CanReturn(Entity<WGCoreMindComponent> ent)
    {
        return IsAway(ent) && ReturnRefusal(ent) == null;
    }

    /// <summary>Puts someone in a core back into their living body at once, wherever it is. False when there is none.</summary>
    public bool TryComeHome(EntityUid brain, LocId text)
    {
        return HasLivingBody(brain) && ComeHome((brain, Comp<WGCoreMindComponent>(brain)), text);
    }

    /// <summary>Moves the mind out of the core into what is left of its body. The rest is put back by the components' shutdown.</summary>
    private bool ComeHome(Entity<WGCoreMindComponent> ent, LocId text)
    {
        if (!IsAway(ent) || Home(ent.Comp) is not { } home || !TryComp<MindComponent>(ent.Comp.Mind, out var mind))
            return false;

        var mindId = ent.Comp.Mind;
        LeaveCyborg(ent, mind);
        _adminLog.Add(LogType.Mind, LogImpact.Medium,
            $"{ToPrettyString(ent):player} left the AI core {ToPrettyString(ent.Comp.Core):core} for the body {ToPrettyString(home):entity}");

        if (!TerminatingOrDeleted(ent))
            RemComp(ent, ent.Comp);
        else if (ent.Comp.Body is { } body)
            RemComp<WGEmptyBodyComponent>(body);

        _mind.TransferTo(mindId, home, ghostCheckOverride: true, mind: mind);
        _popup.PopupEntity(Loc.GetString(text), home, home, PopupType.Medium);
        return true;
    }

    /// <summary>Lets go of the cyborg an AI is out in: back through its core while that stands, or as a core that is destroyed does.</summary>
    private void LeaveCyborg(Entity<WGCoreMindComponent> ent, MindComponent mind)
    {
        if (mind.OwnedEntity is not { } now || now == ent.Owner)
            return;

        if (!TerminatingOrDeleted(ent) && !TerminatingOrDeleted(ent.Comp.Core))
        {
            _remotes.ReturnMindIntoAi(now);
            _radioKeys.RestoreAfterAi(now);
        }

        if (mind.OwnedEntity != ent.Owner)
            _coreLoss.LetGo(ent);
    }

    /// <summary>
    /// Where a mind belongs that loses its core: its body, dead or alive, or the brain that was cut out of it. A dead body is what its
    /// player would be in had they never left, and can be brought back.
    /// </summary>
    private EntityUid? Home(WGCoreMindComponent comp)
    {
        if (comp.Body is { } body && !TerminatingOrDeleted(body) && HasBrain(body, comp.BodyBrain))
            return body;

        if (comp.BodyBrain is not { } brain || TerminatingOrDeleted(brain))
            return null;

        // The brain may sit in another body by now. Nobody else is put out of theirs.
        var holder = CompOrNull<OrganComponent>(brain)?.Body;
        if (holder == null && _containers.TryGetContainingContainer(brain, out var slot) && HasComp<BorgChassisComponent>(slot.Owner))
            holder = slot.Owner;

        var home = holder ?? brain;
        return TerminatingOrDeleted(home) || HasComp<WGEmptyBodyComponent>(home) || _mind.TryGetMind(home, out _, out _) ? null : home;
    }

    #endregion

    #region Losing the core

    private void OnBrainLost(Entity<WGCoreMindComponent> ent, ref EntityTerminatingEvent args) => Throw(ent);

    /// <summary>The core goes before the brain in it does.</summary>
    private void OnCoreLost(Entity<WGCoreOccupiedComponent> ent, ref EntityTerminatingEvent args)
    {
        if (TryComp(ent.Comp.Brain, out WGCoreMindComponent? comp))
            Throw((ent.Comp.Brain, comp));
    }

    /// <summary>
    /// The core or the ship under it is destroyed. A mind with nowhere to go becomes a ghost, as any AI's does. One that is out in a
    /// cyborg keeps that, unless its own body lives.
    /// </summary>
    private void Throw(Entity<WGCoreMindComponent> ent)
    {
        if (CompOrNull<MindComponent>(ent.Comp.Mind)?.OwnedEntity == ent.Owner)
            ComeHome(ent, "wg-core-home-lost");
        else
            TryComeHome(ent, "wg-core-home-lost");
    }

    /// <summary>An intellicard takes the brain out. A mind with a living body slips away; another is on the card, as any AI is.</summary>
    private void OnBrainTaken(Entity<WGCoreMindComponent> ent, ref EntGotRemovedFromContainerMessage args)
    {
        // One that is selling its ship waits outside to be paid first (WGAiSellUpSystem).
        if (args.Container.Owner != ent.Comp.Core || TerminatingOrDeleted(ent) || TerminatingOrDeleted(ent.Comp.Core) || _shipyard.SellingAi == ent.Owner)
            return;

        if (!TryComeHome(ent, "wg-core-home-lost"))
            Vacate(ent, ent.Comp.Core);
    }

    /// <summary>Marks a core as free, unless another brain has moved in since.</summary>
    private void Vacate(EntityUid brain, EntityUid core)
    {
        if (TryComp(core, out WGCoreOccupiedComponent? occupied) && occupied.Brain == brain)
            RemComp(core, occupied);
    }

    private void OnCoreUnbolted(Entity<WGCoreOccupiedComponent> ent, ref AnchorStateChangedEvent args)
    {
        if (!args.Anchored && !args.Detaching && !args.Reanchoring && !TerminatingOrDeleted(ent))
            TryComeHome(ent.Comp.Brain, "wg-core-home-lost");
    }

    /// <summary>Gives the brain back its name, laws, languages and radio channels, opens the core again and lets go of the body.</summary>
    private void OnMindShutdown(Entity<WGCoreMindComponent> ent, ref ComponentShutdown args)
    {
        var comp = ent.Comp;
        if (comp.Body is { } body && !TerminatingOrDeleted(body))
            RemComp<WGEmptyBodyComponent>(body);

        if (!TerminatingOrDeleted(comp.Core))
            Vacate(ent, comp.Core);

        if (TerminatingOrDeleted(ent))
            return;

        _actions.RemoveAction(ent, comp.Action);
        _metaData.SetEntityName(ent, comp.Name);
        if (!TerminatingOrDeleted(comp.Core) && TryGetBrain(comp.Core, out var held) && held == ent.Owner)
            _metaData.SetEntityName(comp.Core, comp.Name);

        foreach (var language in comp.Spoken)
            _languages.RemoveLanguage(ent.Owner, language, removeUnderstood: false);

        foreach (var language in comp.Understood)
            _languages.RemoveLanguage(ent.Owner, language, removeSpoken: false);

        if (TryComp<IntrinsicRadioTransmitterComponent>(ent, out var transmitter))
            transmitter.Channels.ExceptWith(comp.KeysSent);

        if (TryComp<ActiveRadioComponent>(ent, out var receiver))
            receiver.Channels.ExceptWith(comp.KeysHeard);

        RemComp<WGCoreKeysComponent>(ent);

        // Laws from a board used meanwhile stay, as they would for the next ghost.
        if (comp.Laws is { } laws && _laws.GetLaws(ent).Laws.Count == 0)
            _laws.SetLaws(laws, ent, silent: true);
    }

    #endregion

    #region The body

    private void OnBodyExamined(Entity<WGEmptyBodyComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange)
            args.PushMarkup(Loc.GetString("wg-core-body-examine", ("body", ent.Owner)));
    }

    private void OnBodyStand(Entity<WGEmptyBodyComponent> ent, ref StandAttemptEvent args)
    {
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }

    /// <summary>Cryostorage would put the body on a paused map, out of its mind's reach.</summary>
    private void OnBodyInserted(Entity<WGEmptyBodyComponent> ent, ref ContainerGettingInsertedAttemptEvent args)
    {
        if (HasComp<CryostorageComponent>(args.Container.Owner))
            args.Cancel();
    }

    private void OnBodyState(Entity<WGEmptyBodyComponent> ent, ref MobStateChangedEvent args)
    {
        if (!TryComp(ent.Comp.Brain, out WGCoreMindComponent? comp))
            return;

        var dead = args.NewMobState == MobState.Dead;
        if (dead == comp.ToldDead)
            return;

        comp.ToldDead = dead;
        TellMind(comp, dead ? "wg-core-body-dead" : "wg-core-body-back");
    }

    private void OnBodyLost(Entity<WGEmptyBodyComponent> ent, ref EntityTerminatingEvent args)
    {
        if (!TryComp(ent.Comp.Brain, out WGCoreMindComponent? comp) || TerminatingOrDeleted(ent.Comp.Brain))
            return;

        LoseBody((ent.Comp.Brain, comp), "wg-core-body-gone");
    }

    /// <summary>Someone else's mind came into the body, as with a brain that was put in or by an admin.</summary>
    private void OnBodyTaken(Entity<WGEmptyBodyComponent> ent, ref MindAddedMessage args)
    {
        if (TryComp(ent.Comp.Brain, out WGCoreMindComponent? comp) && comp.Body == ent.Owner)
            GiveUpBody((ent.Comp.Brain, comp), ent);
        else
            RemComp(ent, ent.Comp);
    }

    /// <summary>The body belongs to another brain or mind now, and is a body like any other. The mind in the core keeps its own brain.</summary>
    private void GiveUpBody(Entity<WGCoreMindComponent> ent, EntityUid body)
    {
        LoseBody(ent, "wg-core-body-taken");
        RemComp<WGEmptyBodyComponent>(body);
    }

    private void LoseBody(Entity<WGCoreMindComponent> ent, LocId text)
    {
        ent.Comp.Body = null;
        _actions.RemoveAction(ent.Owner, ent.Comp.Action);
        ent.Comp.Action = null;
        TellMind(ent.Comp, text);
        _adminLog.Add(LogType.Mind, LogImpact.Medium, $"{ToPrettyString(ent.Owner):player} lost the body they had left for an AI core");
    }

    /// <summary>Tells the player in chat as well, as they look somewhere else.</summary>
    private void TellMind(WGCoreMindComponent comp, LocId text)
    {
        if (CompOrNull<MindComponent>(comp.Mind)?.CurrentEntity is not { } now || !TryComp<ActorComponent>(now, out var actor))
            return;

        _popup.PopupCursor(Loc.GetString(text), now, PopupType.LargeCaution);
        _chat.DispatchServerMessage(actor.PlayerSession, Loc.GetString(text));
    }

    private void OnBodyShutdown(Entity<WGEmptyBodyComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        _mind.WgShowExamineInfo(ent.Owner, ent.Comp.ShowedMind);
        if (ent.Comp.Linked)
            RemComp<WGAiRemoteLinkComponent>(ent);

        // A mind that comes back switches the cyborg on again.
        if (HasComp<BorgChassisComponent>(ent) && !_mind.TryGetMind(ent, out _, out _))
            _powerCell.SetDrawEnabled(ent.Owner, false);

        if (ent.Comp.Downed && !_buckle.IsBuckled(ent))
            _standing.Stand(ent);
    }

    #endregion
}
