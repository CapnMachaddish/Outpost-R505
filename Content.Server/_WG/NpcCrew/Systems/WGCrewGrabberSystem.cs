using Content.Server._WG.Numob;
using System.Linq;
using Content.Server._WG.NpcCrew.Components;
using Content.Server.NPC.HTN;
using Content.Server.Power.EntitySystems;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.CombatMode;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Power.Components;
using Content.Shared.Stunnable;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._WG.NpcCrew.Systems;

/// <summary>Where a crewman's job of taking someone alive stands.</summary>
public enum WGCrewGrabState : byte
{
    /// <summary>No job, or it can't go on.</summary>
    None,

    /// <summary>The target is on their feet.</summary>
    Standing,

    /// <summary>The target is down, or has been swung at long enough.</summary>
    Subdued,

    /// <summary>The target is cuffed and nobody has them in tow.</summary>
    Cuffed,

    /// <summary>It has the target in tow.</summary>
    Towing,

    /// <summary>The target is in the chair, or a mate has them in tow.</summary>
    Done,
}

/// <summary>
/// Crew who take someone alive. The <c>WGCrewGrabCompound</c> tree picks each step from the target's state, not a
/// saved stage, so a pull that breaks or cuffs slipped mid-drag put the crewman back on the right step by themselves.
/// </summary>
public sealed partial class WGCrewGrabberSystem : EntitySystem, IMobJob
{
    private static readonly IReadOnlyCollection<string> JobStages = MobJobSystem.StagesOf<WGCrewGrabState>();

    int IMobJob.Priority => 90;
    string IMobJob.JobName => "Grab";
    MobJobCategory IMobJob.Category => MobJobCategory.Duty;
    IReadOnlyCollection<string> IMobJob.Stages => JobStages;
    string IMobJob.Stage(EntityUid mob) => State(mob).ToString();
    int IMobJob.Revision(EntityUid mob) => CompOrNull<WGCrewGrabberComponent>(mob)?.Target.Id ?? 0;

    bool IMobJob.Goal(EntityUid mob, out EntityCoordinates goal, out float? range)
    {
        range = GrabRange;
        goal = default;
        if (!TryComp<WGCrewGrabberComponent>(mob, out var grabber) || !Valid(mob, grabber) || State(mob) == WGCrewGrabState.Done)
            return false;
        goal = Transform(State(mob) == WGCrewGrabState.Towing ? grabber.Chair : grabber.Target).Coordinates;
        return true;
    }

    bool IMobJob.CanActInPlace(EntityUid mob, string stage) => stage is nameof(WGCrewGrabState.Done);

    HTNOperatorStatus IMobJob.Act(EntityUid mob, string stage)
    {
        switch (stage)
        {
            // Swings while they stand within reach, until they go down or step away.
            case nameof(WGCrewGrabState.Standing):
                if (State(mob) != WGCrewGrabState.Standing || !InReach(mob, false))
                    break;

                Swing(mob);
                return HTNOperatorStatus.Continuing;
            // Cuffs while they are down within reach, trying again when the cuffs don't go on.
            case nameof(WGCrewGrabState.Subdued):
                if (State(mob) != WGCrewGrabState.Subdued || !InReach(mob, false))
                    break;

                Cuff(mob);
                return HTNOperatorStatus.Continuing;
            case nameof(WGCrewGrabState.Cuffed):
                if (InReach(mob, false))
                    Tow(mob);

                break;
            case nameof(WGCrewGrabState.Towing):
                if (State(mob) != WGCrewGrabState.Towing || !InReach(mob, true))
                    break;

                return MobJobSystem.Until(Strap(mob));
            case nameof(WGCrewGrabState.Done):
                StandDown(mob);
                break;
        }

        return HTNOperatorStatus.Finished;
    }

    [Dependency] private BatterySystem _battery = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private ItemToggleSystem _toggle = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private SharedCuffableSystem _cuffable = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMeleeWeaponSystem _melee = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private MobInventorySystem _mobInventory = default!;
    [Dependency] private MobNavigationSystem _navigation = default!;

    /// <summary>How close a grabber must stand to act.</summary>
    private const float GrabRange = 1.5f;

    /// <summary>Swings before a grabber tries the cuffs on someone still standing.</summary>
    private const int SwingsBeforeCuffing = 8;

    private static readonly TimeSpan BuckleRetry = TimeSpan.FromSeconds(1);

    /// <summary>Handcuffs take about this long, with a margin; stunned targets go quicker.</summary>
    private static readonly TimeSpan CuffRetry = TimeSpan.FromSeconds(4);

    private static readonly string[] CuffSlots = { "pocket1", "pocket2" };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCrewNonLethalComponent, MeleeAttackEvent>(OnMeleeAttack);
    }

    /// <summary>Their batons never run flat, wielded by them: one looted off a body is an ordinary baton.</summary>
    private void OnMeleeAttack(Entity<WGCrewNonLethalComponent> ent, ref MeleeAttackEvent args)
    {
        if (!TryComp<BatteryComponent>(args.Weapon, out var battery))
            return;

        _battery.SetCharge(args.Weapon, battery.MaxCharge, battery);
        _toggle.TryActivate(args.Weapon, predicted: false);
    }

    /// <summary>Sends a crewman after someone.</summary>
    public void Order(EntityUid mob, EntityUid target, EntityUid chair)
    {
        var grabber = EnsureComp<WGCrewGrabberComponent>(mob);
        grabber.Target = target;
        grabber.Chair = chair;
        grabber.Swings = 0;
        grabber.NextTry = TimeSpan.Zero;
    }

    /// <summary>Calls a crewman off: lets go of anyone it drags and puts its baton away.</summary>
    public void StandDown(EntityUid mob)
    {
        if (!TryComp<WGCrewGrabberComponent>(mob, out var grabber))
            return;

        if (TryComp<PullableComponent>(grabber.Target, out var pullable) && pullable.Puller == mob)
            _pulling.TryStopPull(grabber.Target, pullable, mob);

        RemComp<WGCrewGrabberComponent>(mob);
        _combat.SetInCombatMode(mob, false);
        _mobInventory.TryHolster(mob);
        PocketCuffs(mob);
    }

    public bool IsCuffed(EntityUid target)
    {
        return TryComp<CuffableComponent>(target, out var cuffs) && cuffs.CuffedHandCount > 0;
    }

    /// <summary>Where a grab job stands, read off the target as it is now.</summary>
    public WGCrewGrabState State(EntityUid mob)
    {
        if (!TryComp<WGCrewGrabberComponent>(mob, out var grabber) || !Valid(mob, grabber))
            return WGCrewGrabState.None;

        var target = grabber.Target;
        if (CompOrNull<BuckleComponent>(target)?.BuckledTo == grabber.Chair
            || CompOrNull<PullableComponent>(target)?.Puller is { } puller && puller != mob)
            return WGCrewGrabState.Done;
        if (Drags(mob, grabber))
            return WGCrewGrabState.Towing;
        if (IsCuffed(target))
            return WGCrewGrabState.Cuffed;
        return IsDown(target) || grabber.Swings >= SwingsBeforeCuffing ? WGCrewGrabState.Subdued : WGCrewGrabState.Standing;
    }

    /// <summary>Where it walks for the job: the chair, or else the target, through the docking ports if need be.</summary>
    public bool Goal(EntityUid mob, bool chair, out EntityCoordinates coordinates)
    {
        coordinates = default;
        if (!TryComp<WGCrewGrabberComponent>(mob, out var grabber) || !Valid(mob, grabber))
            return false;

        coordinates = _navigation.Waypoint(mob, Transform(chair ? grabber.Chair : grabber.Target).Coordinates, GrabRange);
        return true;
    }

    /// <summary>Whether it stands close enough to the target, or with <paramref name="chair"/> to the chair, to act.</summary>
    public bool InReach(EntityUid mob, bool chair)
    {
        if (!TryComp<WGCrewGrabberComponent>(mob, out var grabber))
            return false;
        if (!chair)
            return _interaction.InRangeUnobstructed(mob, grabber.Target, GrabRange);

        return _transform.InRange(Transform(mob).Coordinates, Transform(grabber.Chair).Coordinates, GrabRange)
            && _interaction.InRangeUnobstructed(mob, grabber.Chair, GrabRange);
    }

    private bool Valid(EntityUid mob, WGCrewGrabberComponent grabber)
    {
        return _mobs.IsAlive(mob) && !TerminatingOrDeleted(grabber.Target) && !TerminatingOrDeleted(grabber.Chair)
               && !_mobs.IsDead(grabber.Target);
    }

    private bool Drags(EntityUid mob, WGCrewGrabberComponent grabber)
    {
        return CompOrNull<PullableComponent>(grabber.Target)?.Puller == mob;
    }

    private bool IsDown(EntityUid target)
    {
        return HasComp<StunnedComponent>(target) || CompOrNull<StaminaComponent>(target)?.Critical == true || _mobs.IsCritical(target);
    }

    /// <summary>Puts its weapon away and takes the cuffed target in tow.</summary>
    public void Tow(EntityUid mob)
    {
        if (!TryComp<WGCrewGrabberComponent>(mob, out var grabber))
            return;

        _mobInventory.TryHolster(mob);
        _pulling.TryStartPull(mob, grabber.Target);
    }

    /// <summary>
    /// At the chair: lets go and straps the prisoner in, then stands down. False while it waits to try again.
    /// </summary>
    public bool Strap(EntityUid mob)
    {
        if (!TryComp<WGCrewGrabberComponent>(mob, out var grabber))
            return true;
        if (_timing.CurTime < grabber.NextTry)
            return false;

        grabber.NextTry = _timing.CurTime + BuckleRetry;
        if (TryComp<PullableComponent>(grabber.Target, out var pullable))
            _pulling.TryStopPull(grabber.Target, pullable, mob);

        // The prisoner trails a pace behind and the chair may be out of their reach: they are sat down on it, or
        // it'd let go and take them up again for good. Failing that, the next look starts the pull over.
        _transform.SetCoordinates(grabber.Target, Transform(grabber.Chair).Coordinates);
        if (_buckle.TryBuckle(grabber.Target, mob, grabber.Chair, popup: false))
            StandDown(mob);

        return true;
    }

    /// <summary>One baton swing at the target, weapon drawn.</summary>
    public void Swing(EntityUid mob)
    {
        if (!TryComp<WGCrewGrabberComponent>(mob, out var grabber) || !_mobInventory.TryDraw(mob)
            || _hands.GetActiveItem(mob) is not { } held || !TryComp<MeleeWeaponComponent>(held, out var melee))
            return;

        _combat.SetInCombatMode(mob, true);
        // A swing still on its cooldown returns false and doesn't count.
        if (_melee.AttemptLightAttack(mob, held, melee, grabber.Target))
            grabber.Swings++;
    }

    /// <summary>Starts cuffing the target, unless a try is still running.</summary>
    public void Cuff(EntityUid mob)
    {
        if (!TryComp<WGCrewGrabberComponent>(mob, out var grabber) || _timing.CurTime < grabber.NextTry)
            return;

        grabber.NextTry = _timing.CurTime + CuffRetry;
        if (TakeCuffs(mob) is { } cuffs && _hands.TrySelect(mob, cuffs))
            _cuffable.TryCuffing(mob, grabber.Target, cuffs);
    }

    /// <summary>Cuffs it took out and didn't use go back in a free pocket, leaving its hands free for its other work.</summary>
    private void PocketCuffs(EntityUid mob)
    {
        foreach (var held in _hands.EnumerateHeld(mob).ToArray())
        {
            if (!HasComp<HandcuffComponent>(held))
                continue;

            foreach (var slot in CuffSlots)
            {
                if (_inventory.TryGetSlotEntity(mob, slot, out _) || !_hands.TryDrop(mob, held, checkActionBlocker: false))
                    continue;

                _inventory.TryEquip(mob, held, slot, silent: true, force: true);
                break;
            }
        }
    }

    /// <summary>A pair of cuffs in hand, out of a pocket if need be. The baton goes back to make room.</summary>
    private EntityUid? TakeCuffs(EntityUid mob)
    {
        foreach (var held in _hands.EnumerateHeld(mob))
        {
            if (HasComp<HandcuffComponent>(held))
                return held;
        }

        foreach (var slot in CuffSlots)
        {
            if (!_inventory.TryGetSlotEntity(mob, slot, out var item) || !HasComp<HandcuffComponent>(item))
                continue;

            // Pockets don't hand things straight over as a belt does.
            if (!_inventory.TryUnequip(mob, slot, silent: true, force: true))
                continue;

            _mobInventory.TryHolster(mob);
            if (_hands.TryPickupAnyHand(mob, item.Value, checkActionBlocker: false, animateUser: false, animate: false))
                return item;

            _inventory.TryEquip(mob, item.Value, slot, silent: true, force: true);
        }

        return null;
    }
}
