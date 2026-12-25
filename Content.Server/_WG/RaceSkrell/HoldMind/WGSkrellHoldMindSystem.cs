using Content.Server._WG.RaceSkrell.Circle;
using Content.Server._WG.RaceSkrell.Depth;
using Content.Server._WG.RaceSkrell.Mind;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Chat.Managers;
using Content.Shared._WG.RaceSkrell.HoldMind;
using Content.Shared.Actions.Events;
using Content.Shared.Alert;
using Content.Shared.Chat;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Jittering;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Speech.EntitySystems;
using Content.Shared.Stunnable;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceSkrell.HoldMind;

/// <summary>
/// Hold the Mind: with a hand on a dying person's head, a Skrell makes their brain run out of air at a fifth of the speed.
/// It heals nothing. The clock itself is never written to, so it stands as it was however the hold ends.
/// </summary>
public sealed partial class WGSkrellHoldMindSystem : EntitySystem
{
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MovementSpeedModifierSystem _movement = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedJitteringSystem _jitter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedStutteringSystem _stutter = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGSkrellCircleSystem _circle = default!;
    [Dependency] private WGSkrellDepthSystem _depth = default!;
    [Dependency] private WGSkrellMindSystem _minds = default!;
    [Dependency] private WolfmedLifeSystem _life = default!;

    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(0.5);

    private readonly List<Entity<WGSkrellHoldingMindComponent>> _holding = new();
    private TimeSpan _nextLook;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSkrellHoldMindComponent, WGSkrellHoldMindActionEvent>(OnAction);
        SubscribeLocalEvent<WGSkrellHoldingMindComponent, WGLetMindGoAlertEvent>(OnLetGo);
        SubscribeLocalEvent<WGSkrellHoldingMindComponent, DisarmAttemptEvent>(OnShoved);
        SubscribeLocalEvent<WGSkrellHoldingMindComponent, ComponentShutdown>(OnHolderShutdown);
        SubscribeLocalEvent<WGSkrellHeldMindComponent, WolfmedBrainHoldEvent>(OnBrainHold);
        SubscribeLocalEvent<WGSkrellHeldMindComponent, MobStateChangedEvent>(OnPatientState);
        SubscribeLocalEvent<WGSkrellHeldMindComponent, EntityTerminatingEvent>(OnPatientGone);
        SubscribeLocalEvent<WGSkrellHeldMindComponent, ComponentShutdown>(OnPatientShutdown);
    }

    #region Holding on and letting go

    private void OnAction(Entity<WGSkrellHoldMindComponent> ent, ref WGSkrellHoldMindActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (HasComp<WGSkrellHoldingMindComponent>(ent))
            End(ent, "wg-hold-mind-let-go");
        else
            TryHold(ent, args.Target);
    }

    /// <summary>Takes hold of a dying person's mind, or tells the Skrell why not.</summary>
    public bool TryHold(Entity<WGSkrellHoldMindComponent> ent, EntityUid patient)
    {
        if (Refusal(ent, patient) is { } reason)
        {
            _popup.PopupEntity(reason, ent, ent);
            return false;
        }

        // A hand on the dead or on a machine begins the same way, and is only sure of it after a moment. That way it doesn't
        // tell at a click who just plays dead.
        var empty = _mobState.IsDead(patient) || _life.GetBrain(patient) == null;
        if (!empty)
        {
            var held = EnsureComp<WGSkrellHeldMindComponent>(patient);
            held.Holder = ent;
            held.Factor = ent.Comp.Factor;
        }

        var now = _timing.CurTime;
        var holding = EnsureComp<WGSkrellHoldingMindComponent>(ent);
        holding.Patient = patient;
        holding.Empty = empty;
        holding.Dying = !empty && _life.GetBrain(patient) is { } brain && _life.DrainRate(patient, brain) > 0f;
        holding.Until = now + (empty ? ent.Comp.SureTime : ent.Comp.Longest);
        _alerts.ShowAlert(ent, ent.Comp.Alert, cooldown: (now, now + ent.Comp.Longest)); // the same for the dead
        _circle.RefreshVoice(ent);
        _popup.PopupEntity(Loc.GetString("wg-hold-mind-start", ("patient", Identity.Entity(patient, EntityManager))), ent, ent);
        if (empty)
            return true;

        _circle.RefreshVoice(patient);
        Tell(patient, Loc.GetString("wg-hold-mind-patient", ("skrell", Identity.Entity(ent, EntityManager))));
        return true;
    }

    private string? Refusal(Entity<WGSkrellHoldMindComponent> ent, EntityUid patient)
    {
        if (!_minds.CanUse(ent.Owner, WGSkrellPower.HoldTheMind, out var numbers, out var reason))
            return reason;

        if (_minds.CannotTouch(ent, patient, numbers) is { } far)
            return far;

        if (patient == ent.Owner || !HasComp<MobStateComponent>(patient))
            return Loc.GetString("wg-hold-mind-no-brain");

        if (_minds.IsUpright(patient))
            return Loc.GetString("wg-hold-mind-standing", ("patient", Identity.Entity(patient, EntityManager)));

        return HasComp<WGSkrellHeldMindComponent>(patient) ? Loc.GetString("wg-hold-mind-taken") : null;
    }

    private void OnLetGo(Entity<WGSkrellHoldingMindComponent> ent, ref WGLetMindGoAlertEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        End(ent, "wg-hold-mind-let-go");
    }

    // The attempt is enough: someone too steady to fall still loses their hold.
    private void OnShoved(Entity<WGSkrellHoldingMindComponent> ent, ref DisarmAttemptEvent args)
    {
        if (args.TargetUid == ent.Owner && args.DisarmerUid != ent.Owner)
            End(ent, "wg-hold-mind-shoved");
    }

    /// <summary>Lets go for whatever reason. The rest that follows is the same after a short hold.</summary>
    private void End(EntityUid holder, string line)
    {
        if (!RemComp<WGSkrellHoldingMindComponent>(holder))
            return;

        _popup.PopupEntity(Loc.GetString(line), holder, holder, PopupType.Medium);
    }

    // Each end cleans up the other, so neither is left with half a hold.
    private void OnHolderShutdown(Entity<WGSkrellHoldingMindComponent> ent, ref ComponentShutdown args)
    {
        if (TryComp<WGSkrellHeldMindComponent>(ent.Comp.Patient, out var held) && held.Holder == ent.Owner
            && held.LifeStage <= ComponentLifeStage.Running)
        {
            Tell(ent.Comp.Patient, Loc.GetString("wg-hold-mind-patient-end"));
            RemComp(ent.Comp.Patient, held);
        }

        if (TerminatingOrDeleted(ent))
            return;

        if (TryComp<WGSkrellHoldMindComponent>(ent, out var gift))
            _alerts.ClearAlert(ent, gift.Alert);

        if (!ent.Comp.Empty)
        {
            _minds.StartWait(ent.Owner, WGSkrellPower.HoldTheMind);
            // Only someone who was really going counts, and only once they stand again.
            if (ent.Comp.Dying && !TerminatingOrDeleted(ent.Comp.Patient) && !_mobState.IsDead(ent.Comp.Patient))
                _depth.Remember(ent, ent.Comp.Patient);
        }

        _movement.RefreshMovementSpeedModifiers(ent);
        _circle.RefreshVoice(ent);
    }

    private void OnPatientShutdown(Entity<WGSkrellHeldMindComponent> ent, ref ComponentShutdown args)
    {
        if (TryComp<WGSkrellHoldingMindComponent>(ent.Comp.Holder, out var holding) && holding.LifeStage <= ComponentLifeStage.Running)
            RemComp(ent.Comp.Holder, holding);

        _circle.RefreshVoice(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _nextLook)
            return;

        _nextLook = now + LookEvery;
        _holding.Clear();
        var query = EntityQueryEnumerator<WGSkrellHoldingMindComponent>();
        while (query.MoveNext(out var uid, out var holding))
        {
            _holding.Add((uid, holding));
        }

        foreach (var ent in _holding)
        {
            if (Broken(ent, now) is { } line)
                End(ent, line);
        }
    }

    /// <summary>Why a hold can't go on, or null while it can. Takes the water for it.</summary>
    private string? Broken(Entity<WGSkrellHoldingMindComponent> ent, TimeSpan now)
    {
        var patient = ent.Comp.Patient;
        if (TerminatingOrDeleted(patient) || !ent.Comp.Empty && !HasComp<WGSkrellHeldMindComponent>(patient)
            || _minds.GetCut(ent) != null || _minds.IsDown(ent))
            return "wg-hold-mind-lost";

        if (now >= ent.Comp.Until)
            return !ent.Comp.Empty ? "wg-hold-mind-spent" : _life.GetBrain(patient) == null ? "wg-hold-mind-no-brain" : "wg-hold-mind-dead";

        if (!_hands.TryGetEmptyHand(ent, out _))
            return "wg-hold-mind-hand";

        if (_minds.GetNumbers(ent.Owner, WGSkrellPower.HoldTheMind) is not { } numbers
            || !_transform.InRange(Transform(ent).Coordinates, Transform(patient).Coordinates, numbers.Reach))
            return "wg-hold-mind-far";

        if (_minds.IsUpright(patient))
            return "wg-hold-mind-steady";

        return _minds.PayToHold(ent.Owner, WGSkrellPower.HoldTheMind, LookEvery) ? null : "wg-hold-mind-dry";
    }

    #endregion

    #region The patient

    private void OnBrainHold(Entity<WGSkrellHeldMindComponent> ent, ref WolfmedBrainHoldEvent args)
    {
        args.Slow(ent.Comp.Factor);
    }

    private void OnPatientState(Entity<WGSkrellHeldMindComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Dead)
            DiedInHold(ent.Comp.Holder);
    }

    private void OnPatientGone(Entity<WGSkrellHeldMindComponent> ent, ref EntityTerminatingEvent args)
    {
        DiedInHold(ent.Comp.Holder);
    }

    /// <summary>The mind goes out under the Skrell's hand, and takes its legs away.</summary>
    private void DiedInHold(EntityUid holder)
    {
        if (TerminatingOrDeleted(holder) || !TryComp<WGSkrellHoldMindComponent>(holder, out var gift)
            || !RemComp<WGSkrellHoldingMindComponent>(holder))
            return;

        _popup.PopupEntity(Loc.GetString("wg-hold-mind-died"), holder, holder, PopupType.LargeCaution);
        _stun.TryParalyze(holder, gift.CollapseTime, true);
        _stutter.DoStutter(holder, gift.ShakenTime, true);
        _jitter.DoJitter(holder, gift.ShakenTime, true, 2f, 3f);
    }

    /// <summary>A line in the patient's chat, since someone out cold sees nothing over their head.</summary>
    private void Tell(EntityUid patient, string line)
    {
        if (TryComp<ActorComponent>(patient, out var actor))
        {
            _chat.ChatMessageToOne(ChatChannel.CollectiveMind, line, Loc.GetString("wg-hold-mind-line", ("line", line)),
                default, false, actor.PlayerSession.Channel);
        }
    }

    #endregion
}
