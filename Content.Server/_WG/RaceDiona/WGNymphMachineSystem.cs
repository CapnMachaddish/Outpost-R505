using System.Linq;
using Content.Server.Administration.Logs;
using Content.Server.Arcade.BlockGame;
using Content.Server.Arcade.SpaceVillain;
using Content.Server.Disposal.Unit;
using Content.Shared._WG.MameArcade;
using Content.Shared._WG.RaceDiona;
using Content.Shared.Actions;
using Content.Shared.Audio.Jukebox;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.Disposal.Components;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Jittering;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Speech;
using Content.Shared.Stunnable;
using Content.Shared.Toilet.Components;
using Content.Shared.VendingMachines;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceDiona;

/// <summary>
/// Something in the machine: a nymph that was sent out climbs into a vending machine, a jukebox, an arcade cabinet, a toilet
/// or a disposal unit and talks as the machine, until someone shakes it out. It never touches what the machine holds or sells.
/// </summary>
public sealed partial class WGNymphMachineSystem : EntitySystem
{
    [Dependency] private DisposalUnitSystem _disposals = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedJitteringSystem _jitter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMachineClimberComponent, GetVerbsEvent<InnateVerb>>(OnClimberVerbs);
        SubscribeLocalEvent<WGMachineClimberComponent, WGClimbMachineDoAfterEvent>(OnClimbed);

        SubscribeLocalEvent<WGInMachineComponent, ComponentShutdown>(OnOut);
        SubscribeLocalEvent<WGInMachineComponent, EntGotRemovedFromContainerMessage>(OnRemoved);
        SubscribeLocalEvent<WGInMachineComponent, TransformSpeakerNameEvent>(OnSpeakerName);
        SubscribeLocalEvent<WGInMachineComponent, InteractionAttemptEvent>(OnInteract);
        SubscribeLocalEvent<WGInMachineComponent, WGRattleMachineActionEvent>(OnRattle);
        SubscribeLocalEvent<WGInMachineComponent, WGLeaveMachineActionEvent>(OnLeave);
        // Before the nymph drops it at its feet, which would be inside the machine.
        SubscribeLocalEvent<WGInMachineComponent, WGNymphDropActionEvent>(OnPushOut, before: [typeof(WGSentNymphSystem)]);
        SubscribeLocalEvent<WGInMachineComponent, MobStateChangedEvent>(OnMobState, before: [typeof(WGSentNymphSystem)]);

        SubscribeLocalEvent<WGHauntedMachineComponent, GetVerbsEvent<Verb>>(OnMachineVerbs);
        SubscribeLocalEvent<WGHauntedMachineComponent, WGShakeMachineDoAfterEvent>(OnShaken);
        SubscribeLocalEvent<WGHauntedMachineComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGHauntedMachineComponent, EntityTerminatingEvent>(OnMachineGone);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var machines = EntityQueryEnumerator<WGHauntedMachineComponent>();
        while (machines.MoveNext(out var uid, out var machine))
        {
            if (machine.StillAt is not { } still || now < still)
                continue;

            machine.StillAt = null;
            RemComp<JitteringComponent>(uid);
        }
    }

    #region Climbing in

    /// <summary>Whether a machine is one that a nymph fits in and that talks back when spoken to, or should.</summary>
    public bool IsHollow(EntityUid machine)
    {
        return HasComp<VendingMachineComponent>(machine) || HasComp<JukeboxComponent>(machine) || HasComp<ToiletComponent>(machine)
               || HasComp<DisposalUnitComponent>(machine) || HasComp<BlockGameArcadeComponent>(machine)
               || HasComp<SpaceVillainArcadeComponent>(machine) || HasComp<WGMameArcadeComponent>(machine);
    }

    private void OnClimberVerbs(Entity<WGMachineClimberComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.User != ent.Owner || !IsHollow(args.Target))
            return;

        var machine = args.Target;
        args.Verbs.Add(new InnateVerb
        {
            Text = Loc.GetString("wg-diona-machine-verb-climb"),
            Message = Loc.GetString("wg-diona-machine-verb-climb-message"),
            Act = () => TryClimb(ent, machine),
        });
    }

    /// <summary>Starts climbing into a machine, or tells the nymph why it can't.</summary>
    public bool TryClimb(Entity<WGMachineClimberComponent> ent, EntityUid machine)
    {
        if (!CanClimb(ent, machine))
            return false;

        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.ClimbTime, new WGClimbMachineDoAfterEvent(), ent, target: machine)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                MultiplyDelay = false,
            }))
            return false;

        _popup.PopupEntity(Loc.GetString("wg-diona-machine-climb-start", ("machine", machine)), machine, PopupType.Medium);
        return true;
    }

    private bool CanClimb(EntityUid nymph, EntityUid machine)
    {
        if (TerminatingOrDeleted(machine) || !IsHollow(machine) || !_mobState.IsAlive(nymph) || _containers.IsEntityInContainer(nymph)
            || !Transform(machine).Anchored || HasComp<WGHauntedMachineComponent>(machine))
        {
            _popup.PopupEntity(Loc.GetString("wg-diona-machine-refuse"), nymph, nymph);
            return false;
        }

        // One that is filling up again flushes by itself once it is done.
        if (!TryComp<DisposalUnitComponent>(machine, out var unit)
            || unit.NextFlush == null && !unit.Engaged && _disposals.GetState(machine, unit) == DisposalsPressureState.Ready)
            return true;

        _popup.PopupEntity(Loc.GetString("wg-diona-machine-refuse-flush"), nymph, nymph);
        return false;
    }

    private void OnClimbed(Entity<WGMachineClimberComponent> ent, ref WGClimbMachineDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } machine)
            return;

        args.Handled = true;
        if (!CanClimb(ent, machine))
            return;

        // In a toilet or a disposal unit it lies where everything else does, and goes where everything else goes.
        TryComp<DisposalUnitComponent>(machine, out var unit);
        var hollow = unit?.Container ?? (BaseContainer) _containers.EnsureContainer<ContainerSlot>(machine, WGHauntedMachineComponent.Hollow);
        var door = Transform(ent).Coordinates;
        if (!_containers.Insert(ent.Owner, hollow))
            return;

        var inside = EnsureComp<WGInMachineComponent>(ent);
        inside.Machine = machine;
        inside.Door = door;
        _actions.AddAction(ent, ref inside.RattleActionEntity, ent.Comp.RattleAction);
        _actions.AddAction(ent, ref inside.LeaveActionEntity, ent.Comp.LeaveAction);
        EnsureComp<WGHauntedMachineComponent>(machine).Nymph = ent;
        if (unit != null)
            _disposals.UpdateVisualState(machine, unit);

        _audio.PlayPvs(ent.Comp.ClimbSound, machine);
        _popup.PopupEntity(Loc.GetString("wg-diona-machine-climbed", ("machine", machine)), machine, PopupType.Medium);
        _popup.PopupEntity(Loc.GetString("wg-diona-machine-inside", ("machine", machine)), ent, ent, PopupType.Medium);
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(ent):player} climbed into {ToPrettyString(machine):entity}");
    }

    #endregion

    #region Inside

    /// <summary>What it says is said by the machine, with a mark that something is in there.</summary>
    private void OnSpeakerName(Entity<WGInMachineComponent> ent, ref TransformSpeakerNameEvent args)
    {
        if (TerminatingOrDeleted(ent.Comp.Machine))
            return;

        args.VoiceName = Loc.GetString("wg-diona-machine-voice", ("machine", Name(ent.Comp.Machine)));
        args.WgDisguised = true;
        if (TryComp<SpeechComponent>(ent.Comp.Machine, out var speech))
            args.SpeechVerb = speech.SpeechVerb;
    }

    /// <summary>It sits in the works and touches nothing: no stock, no buttons, no settings.</summary>
    private void OnInteract(Entity<WGInMachineComponent> ent, ref InteractionAttemptEvent args)
    {
        args.Cancelled = true;
    }

    private void OnRattle(Entity<WGInMachineComponent> ent, ref WGRattleMachineActionEvent args)
    {
        if (args.Handled || !TryComp<WGHauntedMachineComponent>(ent.Comp.Machine, out var machine) || !TryComp<WGMachineClimberComponent>(ent, out var climber))
            return;

        args.Handled = true;
        machine.StillAt = _timing.CurTime + climber.RattleTime;
        _jitter.AddJitter(ent.Comp.Machine, 4f, 8f);
        _audio.PlayPvs(climber.RattleSound, ent.Comp.Machine);
        _popup.PopupEntity(Loc.GetString("wg-diona-machine-rattle", ("machine", ent.Comp.Machine)), ent.Comp.Machine);
    }

    private void OnPushOut(Entity<WGInMachineComponent> ent, ref WGNymphDropActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (!_containers.TryGetContainer(ent, WGSentNymphComponent.Mouth, out var mouth) || mouth.ContainedEntities.Count == 0)
        {
            _popup.PopupEntity(Loc.GetString("wg-diona-machine-refuse-empty"), ent, ent);
            return;
        }

        foreach (var item in mouth.ContainedEntities.ToArray())
        {
            if (!_containers.Remove(item, mouth, destination: DoorOf(ent)))
                continue;

            _popup.PopupEntity(Loc.GetString("wg-diona-machine-push-out", ("machine", ent.Comp.Machine), ("item", item)), ent.Comp.Machine);
            _adminLog.Add(LogType.Action, LogImpact.Low,
                $"{ToPrettyString(ent):player} pushed {ToPrettyString(item):entity} out of {ToPrettyString(ent.Comp.Machine):entity}");
        }
    }

    /// <summary>Where things come out: where it climbed in, if that is still in front of the machine, or else right by it.</summary>
    private EntityCoordinates DoorOf(Entity<WGInMachineComponent> ent)
    {
        var machine = ent.Comp.Machine;
        return ent.Comp.Door.IsValid(EntityManager) && ent.Comp.Door.EntityId == Transform(machine).ParentUid
                                                    && _interaction.InRangeUnobstructed(machine, ent.Comp.Door, 2f)
            ? ent.Comp.Door
            : Transform(machine).Coordinates;
    }

    #endregion

    #region Out again

    private void OnLeave(Entity<WGInMachineComponent> ent, ref WGLeaveMachineActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        TryGetOut(ent, DoorOf(ent));
    }

    private void OnMobState(Entity<WGInMachineComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive)
            TryGetOut(ent, DoorOf(ent));
    }

    /// <summary>Takes a nymph out of its machine and puts it down somewhere. The rest follows from its leaving the container.</summary>
    private bool TryGetOut(Entity<WGInMachineComponent> ent, EntityCoordinates where)
    {
        if (TerminatingOrDeleted(ent) || !_containers.TryGetContainingContainer((ent, null, null), out var hollow) || hollow.Owner != ent.Comp.Machine)
            return false;

        var machine = ent.Comp.Machine;
        if (!_containers.Remove(ent.Owner, hollow, destination: where))
            return false;

        if (TerminatingOrDeleted(machine))
            return true;

        // It is no reason to flush any more, unless something else is in there.
        if (TryComp<DisposalUnitComponent>(machine, out var unit) && unit.Container.ContainedEntities.Count == 0)
            _disposals.Disengage(machine, unit);

        _popup.PopupEntity(Loc.GetString("wg-diona-machine-out", ("machine", machine)), machine, PopupType.Medium);
        return true;
    }

    /// <summary>Out by any way at all: shaken, ejected, flushed, deleted.</summary>
    private void OnRemoved(Entity<WGInMachineComponent> ent, ref EntGotRemovedFromContainerMessage args)
    {
        if (args.Container.Owner == ent.Comp.Machine)
            RemComp<WGInMachineComponent>(ent);
    }

    private void OnOut(Entity<WGInMachineComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent, ent.Comp.RattleActionEntity);
        _actions.RemoveAction(ent, ent.Comp.LeaveActionEntity);
        var machine = ent.Comp.Machine;
        if (TerminatingOrDeleted(machine) || !TryComp<WGHauntedMachineComponent>(machine, out var haunted) || haunted.Nymph != ent.Owner)
            return;

        if (haunted.StillAt != null)
            RemComp<JitteringComponent>(machine);

        RemComp<WGHauntedMachineComponent>(machine);
    }

    private void OnMachineVerbs(Entity<WGHauntedMachineComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null || args.User == ent.Comp.Nymph)
            return;

        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("wg-diona-machine-verb-shake"),
            Message = Loc.GetString("wg-diona-machine-verb-shake-message"),
            Act = () => TryShake(user, ent),
        });
    }

    /// <summary>Starts shaking a machine with an empty hand.</summary>
    public bool TryShake(EntityUid user, Entity<WGHauntedMachineComponent> machine)
    {
        if (!TryComp<WGMachineClimberComponent>(machine.Comp.Nymph, out var climber))
            return false;

        if (_hands.GetActiveHand(user) == null || _hands.GetActiveItem(user) != null)
        {
            _popup.PopupEntity(Loc.GetString("wg-diona-machine-refuse-hand"), machine, user);
            return false;
        }

        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, climber.ShakeTime, new WGShakeMachineDoAfterEvent(), machine, target: machine)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = true,
            }))
            return false;

        machine.Comp.StillAt = _timing.CurTime + climber.ShakeTime;
        _jitter.AddJitter(machine, 6f, 8f);
        _audio.PlayPvs(climber.RattleSound, machine);
        _popup.PopupEntity(Loc.GetString("wg-diona-machine-shake", ("user", Identity.Entity(user, EntityManager)), ("machine", machine.Owner)), machine, PopupType.Medium);
        return true;
    }

    private void OnShaken(Entity<WGHauntedMachineComponent> ent, ref WGShakeMachineDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        var nymph = ent.Comp.Nymph;
        if (!TryComp<WGInMachineComponent>(nymph, out var inside) || !TryComp<WGMachineClimberComponent>(nymph, out var climber)
            || !TryGetOut((nymph, inside), LandingOf((nymph, inside), args.User)))
            return;

        _stun.TryParalyze(nymph, climber.Daze, true);
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(args.User):player} shook {ToPrettyString(nymph):entity} out of {ToPrettyString(ent):entity}");
    }

    /// <summary>At the feet of whoever shook the machine, or in front of it if they did that with their vines from across the room.</summary>
    private EntityCoordinates LandingOf(Entity<WGInMachineComponent> nymph, EntityUid user)
    {
        return _transform.InRange(Transform(user).Coordinates, Transform(nymph.Comp.Machine).Coordinates, SharedInteractionSystem.InteractionRange + 0.5f)
            ? _transform.GetMoverCoordinates(user)
            : DoorOf(nymph);
    }

    private void OnExamined(Entity<WGHauntedMachineComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange)
            args.PushMarkup(Loc.GetString("wg-diona-machine-examine"));
    }

    /// <summary>A machine that is taken apart or blown up lets the nymph go. When its whole ship goes, so does everyone aboard.</summary>
    private void OnMachineGone(Entity<WGHauntedMachineComponent> ent, ref EntityTerminatingEvent args)
    {
        if (!TerminatingOrDeleted(Transform(ent).ParentUid) && TryComp<WGInMachineComponent>(ent.Comp.Nymph, out var inside))
            TryGetOut((ent.Comp.Nymph, inside), Transform(ent).Coordinates);
    }

    #endregion
}