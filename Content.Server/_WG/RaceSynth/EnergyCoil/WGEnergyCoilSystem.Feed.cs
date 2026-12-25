using Content.Server._Mono.FireControl;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.Shuttles.Components;
using Content.Shared._Mono.FireControl;
using Content.Shared._WG.RaceSynth.EnergyCoil;
using Content.Shared.IdentityManagement;
using Content.Shared.Polymorph;
using Content.Shared.Popups;
using Content.Shared.Power.Components;
using Content.Shared.Turrets;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Containers;

namespace Content.Server._WG.RaceSynth.EnergyCoil;

/// <summary>
/// Running a machine with no power by keeping a hand on it. The coil pays the machine's own draw every second, and the
/// machine stops as the hand leaves.
/// </summary>
public sealed partial class WGEnergyCoilSystem
{
    private static readonly TimeSpan BillInterval = TimeSpan.FromSeconds(1);

    private readonly List<Entity<WGCoilFeedingComponent>> _feeders = new();

    private void InitializeFeed()
    {
        SubscribeLocalEvent<WGCoilBodyComponent, WGCoilFeedDoAfterEvent>(OnFeedDoAfter);
        SubscribeLocalEvent<WGCoilFeedingComponent, ComponentShutdown>(OnFeedingShutdown);
        SubscribeLocalEvent<WGCoilFeedingComponent, EntityPausedEvent>(OnFeederPaused);
        SubscribeLocalEvent<WGCoilFeedingComponent, PolymorphedEvent>(OnFeederPolymorphed);
        SubscribeLocalEvent<WGCoilFeedingComponent, EntGotInsertedIntoContainerMessage>(OnFeederPutAway);
    }

    /// <summary>A machine that wants power from an APC and has none.</summary>
    private bool IsDeadMachine(EntityUid target) =>
        TryComp(target, out ApcPowerReceiverComponent? machine) && !machine.Powered && machine.NeedsPower;

    /// <summary>Why a machine can't be run by hand, or null when it can.</summary>
    public LocId? FeedRefusal(Entity<WGEnergyCoilComponent> coil, EntityUid target)
    {
        if (!TryComp(target, out ApcPowerReceiverComponent? machine) || !machine.NeedsPower)
            return "wg-coil-feed-no-machine";

        if (machine.WgHandPowered)
            return "wg-coil-feed-taken";

        if (machine.PowerDisabled)
            return "wg-coil-feed-off";

        if (machine.Powered)
            return "wg-coil-feed-powered";

        // A charger, or a machine that fills a battery, would pass the charge on at its own rate and not at the coil's. A
        // console's own small buffer is different: PowerNetSystem leaves it alone while a hand runs the console.
        if (HasComp<ChargerComponent>(target) || HasComp<BatteryComponent>(target) && !HasComp<ApcPowerReceiverBatteryComponent>(target))
            return "wg-coil-feed-battery";

        if (HasComp<ThrusterComponent>(target) || HasComp<FireControllableComponent>(target) ||
            HasComp<FireControlServerComponent>(target) || HasComp<FireControlConsoleComponent>(target) ||
            HasComp<GunComponent>(target) || HasComp<DeployableTurretComponent>(target))
            return "wg-coil-feed-ship";

        var load = RatedLoad(target, machine);
        if (load > coil.Comp.MaxLoad)
            return "wg-coil-feed-too-big";

        return coil.Comp.Charge < Bill(coil, load) ? "wg-coil-empty" : null;
    }

    /// <summary>
    /// What a machine draws a second. One with a buffer battery only asks the grid for a trickle once the buffer is full,
    /// so it is billed for the draw it was built with.
    /// </summary>
    private float RatedLoad(EntityUid target, ApcPowerReceiverComponent machine)
    {
        if (!HasComp<ApcPowerReceiverBatteryComponent>(target) || Prototype(target) is not { } prototype ||
            !prototype.TryComp(out ApcPowerReceiverComponent? rated, Factory))
            return machine.Load;

        return MathF.Max(machine.Load, rated.Load);
    }

    /// <summary>What the coil pays for one second of a load.</summary>
    private static float Bill(Entity<WGEnergyCoilComponent> coil, float load) =>
        MathF.Max(load, coil.Comp.MinLoad) * (float) BillInterval.TotalSeconds;

    /// <summary>Puts a hand on a dead machine and runs it. False, with the reason shown, when it stays dead.</summary>
    public bool TryStartFeed(Entity<WGCoilBodyComponent> ent, EntityUid target)
    {
        if (_ready.Refuses(ent) || !TryGetCoil(ent, out var coil) || HasComp<WGCoilFeedingComponent>(ent))
            return false;

        if (FeedRefusal(coil, target) is { } refusal)
        {
            _ready.Tell(ent, refusal);
            return false;
        }

        if (!_hands.TryGetActiveHand(ent.Owner, out var hand) || !hand.IsEmpty)
        {
            _ready.Tell(ent, "wg-coil-feed-hand");
            return false;
        }

        if (!TryComp(target, out ApcPowerReceiverComponent? machine))
            return false;

        var bill = Bill(coil, RatedLoad(target, machine));
        var time = TimeSpan.FromSeconds(Math.Clamp(coil.Comp.Charge / bill, 1f, 3600f));
        if (!_doAfter.TryStartDoAfter(Touch(ent, target, time, new WGCoilFeedDoAfterEvent()), out var job))
            return false;

        var feeding = AddComp<WGCoilFeedingComponent>(ent);
        feeding.Machine = target;
        feeding.Hand = hand.Name;
        feeding.Job = job;
        feeding.NextBill = _timing.CurTime + BillInterval;

        // Each second is paid for before it is used.
        SetCharge(ent, coil, coil.Comp.Charge - bill);
        _powerNet.WgSetHandPowered((target, machine), true);
        _popup.PopupEntity(Loc.GetString("wg-coil-feed-start",
            ("user", Identity.Entity(ent, EntityManager)), ("machine", target)), target, PopupType.Medium);
        return true;
    }

    /// <summary>The hand has left the machine, or the bar has run out.</summary>
    private void OnFeedDoAfter(Entity<WGCoilBodyComponent> ent, ref WGCoilFeedDoAfterEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (!args.Cancelled && TryComp(ent, out WGCoilFeedingComponent? feeding) && TryGetCoil(ent, out var coil) &&
            TryComp(feeding.Machine, out ApcPowerReceiverComponent? machine) && coil.Comp.Charge >= Bill(coil, RatedLoad(feeding.Machine, machine)))
        {
            // The machine drew less than it did at the start, so there is charge left.
            args.Repeat = true;
            return;
        }

        StopFeeding(ent);
    }

    /// <summary>Lets go of the machine the body runs, if it runs one.</summary>
    public void StopFeeding(EntityUid body, LocId? reason = null)
    {
        // Its shutdown cancels the timed action, which comes back here while the component is still on the body.
        if (!TryComp(body, out WGCoilFeedingComponent? feeding) || feeding.LifeStage > ComponentLifeStage.Running)
            return;

        RemComp(body, feeding);
        if (reason is { } text && !TerminatingOrDeleted(body))
            _ready.Tell(body, text, PopupType.MediumCaution);
    }

    /// <summary>A paused body is neither billed nor checked, so a polymorph or a stored body has to let go as it goes.</summary>
    private void OnFeederPaused(Entity<WGCoilFeedingComponent> ent, ref EntityPausedEvent args) => StopFeeding(ent);

    private void OnFeederPolymorphed(Entity<WGCoilFeedingComponent> ent, ref PolymorphedEvent args) => StopFeeding(ent);

    private void OnFeederPutAway(Entity<WGCoilFeedingComponent> ent, ref EntGotInsertedIntoContainerMessage args) => StopFeeding(ent);

    private void OnFeedingShutdown(Entity<WGCoilFeedingComponent> ent, ref ComponentShutdown args)
    {
        if (TryComp(ent.Comp.Machine, out ApcPowerReceiverComponent? machine))
            _powerNet.WgSetHandPowered((ent.Comp.Machine, machine), false);

        if (!TerminatingOrDeleted(ent) && _doAfter.IsRunning(ent.Comp.Job))
            _doAfter.Cancel(ent.Comp.Job);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        _feeders.Clear();
        var query = EntityQueryEnumerator<WGCoilFeedingComponent>();
        while (query.MoveNext(out var uid, out var feeding))
            _feeders.Add((uid, feeding));

        foreach (var feeder in _feeders)
            UpdateFeeder(feeder);
    }

    private void UpdateFeeder(Entity<WGCoilFeedingComponent> ent)
    {
        if (!_doAfter.IsRunning(ent.Comp.Job) || !TryComp(ent, out WGCoilBodyComponent? body) ||
            !TryGetCoil((ent, body), out var coil) || !TryComp(ent.Comp.Machine, out ApcPowerReceiverComponent? machine))
        {
            StopFeeding(ent);
            return;
        }

        // The timed action only minds which hand is active, not that something was picked up into it.
        if (!_hands.TryGetHand(ent, ent.Comp.Hand, out var hand) || !hand.IsEmpty)
        {
            StopFeeding(ent, "wg-coil-feed-hand");
            return;
        }

        if (_timing.CurTime < ent.Comp.NextBill)
            return;

        ent.Comp.NextBill += BillInterval;
        var load = RatedLoad(ent.Comp.Machine, machine);
        var bill = Bill(coil, load);
        if (_ready.Reason(ent) != null || machine.PowerDisabled)
            StopFeeding(ent);
        else if (PowerNetSystem.WgHasGridPower(machine))
            StopFeeding(ent, "wg-coil-feed-powered");
        else if (load > coil.Comp.MaxLoad)
            StopFeeding(ent, "wg-coil-feed-too-big");
        else if (coil.Comp.Charge < bill)
            StopFeeding(ent, "wg-coil-feed-spent");
        else
            SetCharge(ent, coil, coil.Comp.Charge - bill);
    }
}