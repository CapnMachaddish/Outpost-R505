using System.Numerics;
using Content.Server._EinsteinEngines.Power.Components;
using Content.Server._WG.CharacterSize;
using Content.Server._WG.Synthetics;
using Content.Shared._EinsteinEngines.Silicon.Components;
using Content.Shared._HL.Silicons.Synths.Battery;
using Content.Shared._WG.Augments;
using Content.Shared._WG.RaceIpc;
using Content.Shared.Actions;
using Content.Shared.Atmos.Components;
using Content.Shared.Body.Part;
using Content.Shared.Clothing;
using Content.Shared.Gravity;
using Content.Shared.Inventory;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Robust.Shared.Map;

namespace Content.Server._WG.RaceIpc;

// What each habit switches on and off. Haul, and what gripping does, are in the shared WGIpcHabitSystem.
public sealed partial class WGIpcMakerSystem
{
    [Dependency] private CharacterSizeSystem _sizes = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private ItemToggleSystem _toggle = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private WGMachinePowerSystem _power = default!;

    private void InitializeHabits()
    {
        SubscribeLocalEvent<WGIpcHabitComponent, WGIpcGripActionEvent>(OnGrip);
        SubscribeLocalEvent<WGIpcHabitComponent, WGIpcLampActionEvent>(OnLamp);
        SubscribeLocalEvent<WGIpcHabitComponent, MagbootsToggledEvent>(OnMagbootsToggled);
        SubscribeLocalEvent<WGIpcHabitComponent, ComponentShutdown>(OnHabitShutdown);
        SubscribeLocalEvent<WGIpcMakerPartComponent, WGLimbRefitEvent>(OnRefit);
    }

    private void OnHabitShutdown(Entity<WGIpcHabitComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            End(ent);
    }

    private void SetHabit(Entity<WGIpcHabitComponent> ent, WGIpcHabit habit)
    {
        if (ent.Comp.Active == habit)
            return;

        End(ent);
        ent.Comp.Active = habit;
        Dirty(ent);

        switch (habit)
        {
            case WGIpcHabit.Grip:
                _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.GripAction);
                break;
            case WGIpcHabit.Lamp:
                _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.LampAction);
                break;
            case WGIpcHabit.Touch:
                WeakenHands(ent);
                break;
            case WGIpcHabit.Thrift:
                StartThrift(ent);
                break;
            case WGIpcHabit.Brace:
                SetBraced(ent, true);
                break;
        }

        _speed.RefreshMovementSpeedModifiers(ent);
    }

    /// <summary>Takes back all the habit in use now has changed.</summary>
    private void End(Entity<WGIpcHabitComponent> ent)
    {
        var old = ent.Comp.Active;
        ent.Comp.Active = WGIpcHabit.None;
        if (ent.Comp.ActionEntity is { } action)
        {
            _actions.RemoveAction(ent.Owner, action);
            QueueDel(action);
            ent.Comp.ActionEntity = null;
        }

        switch (old)
        {
            case WGIpcHabit.Grip:
                SetGrip(ent, false);
                break;
            case WGIpcHabit.Lamp:
                SetLamp(ent, false);
                break;
            case WGIpcHabit.Touch:
                EndTouch(ent);
                break;
            case WGIpcHabit.Thrift:
                EndThrift(ent);
                break;
            case WGIpcHabit.Brace:
                SetBraced(ent, false);
                break;
        }
    }

    /// <summary>What a habit needs done now and then.</summary>
    private void Upkeep(Entity<WGIpcHabitComponent> ent, float seconds)
    {
        switch (ent.Comp.Active)
        {
            case WGIpcHabit.Lamp when ent.Comp.Lamp != null
                                      && (_mobState.IsIncapacitated(ent) || !_power.TryUse(ent, ent.Comp.LampDraw * seconds)):
                SetLamp(ent, false);
                break;
            case WGIpcHabit.Touch:
                // Putting a hand back on gives it its usual limits again.
                WeakenHands(ent);
                break;
        }
    }

    #region Grip

    private void OnGrip(Entity<WGIpcHabitComponent> ent, ref WGIpcGripActionEvent args)
    {
        if (args.Handled || ent.Comp.Active != WGIpcHabit.Grip || _ready.Refuses(ent))
            return;

        args.Handled = true;
        SetGrip(ent, !ent.Comp.Gripping);
    }

    /// <summary>Makes gripping legs hold on or let go.</summary>
    public void SetGrip(Entity<WGIpcHabitComponent> ent, bool grip)
    {
        if (ent.Comp.Gripping == grip)
            return;

        ent.Comp.Gripping = grip;
        Dirty(ent);
        if (ent.Comp.ActionEntity is { } action)
            _actions.SetToggled(action, grip);

        _speed.RefreshMovementSpeedModifiers(ent);
        _gravity.RefreshWeightless(ent.Owner);
    }

    #endregion

    #region Lamp

    private void OnLamp(Entity<WGIpcHabitComponent> ent, ref WGIpcLampActionEvent args)
    {
        if (args.Handled || ent.Comp.Active != WGIpcHabit.Lamp || _ready.Refuses(ent))
            return;

        args.Handled = true;
        if (ent.Comp.Lamp == null && !_power.Has(ent, ent.Comp.LampDraw))
        {
            _ready.Tell(ent, "wg-ipc-maker-lamp-flat");
            return;
        }

        SetLamp(ent, ent.Comp.Lamp == null);
    }

    private void SetLamp(Entity<WGIpcHabitComponent> ent, bool lit)
    {
        if (ent.Comp.Lamp is { } lamp)
        {
            QueueDel(lamp);
            ent.Comp.Lamp = null;
        }

        if (lit)
            ent.Comp.Lamp = SpawnAttachedTo(ent.Comp.LampPrototype, new EntityCoordinates(ent, Vector2.Zero));

        if (ent.Comp.ActionEntity is { } action)
            _actions.SetToggled(action, lit);
    }

    #endregion

    #region Touch, Thrift and Brace

    private void WeakenHands(Entity<WGIpcHabitComponent> ent)
    {
        foreach (var (hand, _) in _body.GetBodyChildrenOfType(ent, BodyPartType.Hand))
        {
            _sizes.SetLimbToughness(hand, ent.Comp.TouchHandToughness, ent);
            ent.Comp.WeakHands.Add(hand);
        }
    }

    /// <summary>Gives every hand the habit weakened its usual limits, also one that has come off since.</summary>
    private void EndTouch(Entity<WGIpcHabitComponent> ent)
    {
        foreach (var hand in ent.Comp.WeakHands)
        {
            if (!TerminatingOrDeleted(hand))
                _sizes.SetLimbToughness(hand, 1f, CompOrNull<BodyPartComponent>(hand)?.Body);
        }

        ent.Comp.WeakHands.Clear();
    }

    private void StartThrift(Entity<WGIpcHabitComponent> ent)
    {
        if (GetDraw(ent) is not { } draw || !TryComp<BatteryDrinkerComponent>(ent, out var drinker))
            return;

        ent.Comp.BeforeThrift = (draw, drinker.DrinkSpeed);
        SetDraw(ent, draw * ent.Comp.ThriftDraw);
        drinker.DrinkSpeed *= ent.Comp.ThriftFillTime;
    }

    private void EndThrift(Entity<WGIpcHabitComponent> ent)
    {
        if (ent.Comp.BeforeThrift is not { } before)
            return;

        ent.Comp.BeforeThrift = null;
        SetDraw(ent, before.Draw);
        if (TryComp<BatteryDrinkerComponent>(ent, out var drinker))
            drinker.DrinkSpeed = before.FillTime;
    }

    /// <summary>The charge a chassis uses a second: an IPC's body and a Synth's each keep their own number.</summary>
    private float? GetDraw(EntityUid body)
    {
        return CompOrNull<SiliconComponent>(body)?.DrainPerSecond ?? CompOrNull<SynthBatteryComponent>(body)?.DrawRate;
    }

    private void SetDraw(EntityUid body, float draw)
    {
        if (TryComp<SiliconComponent>(body, out var silicon))
            silicon.DrainPerSecond = draw;
        else if (TryComp<SynthBatteryComponent>(body, out var synth))
            synth.DrawRate = draw;
    }

    private void SetBraced(Entity<WGIpcHabitComponent> ent, bool braced)
    {
        if (TryComp<MovedByPressureComponent>(ent, out var moved))
            moved.Enabled = !braced && !HeldByMagnets(ent);

        if (!braced)
        {
            RemComp<FootstepModifierComponent>(ent);
            return;
        }

        var steps = EnsureComp<FootstepModifierComponent>(ent);
        steps.FootstepSoundCollection = ent.Comp.BraceSteps;
        Dirty(ent, steps);
    }

    private bool HeldByMagnets(EntityUid body)
    {
        return CompOrNull<WGMagSolesComponent>(body)?.Enabled == true
               || _inventory.TryGetSlotEntity(body, "shoes", out var shoes) && HasComp<MagbootsComponent>(shoes) && _toggle.IsActivated(shoes.Value);
    }

    /// <summary>Boots switched off over braced legs leave the body as firm as the legs keep it.</summary>
    private void OnMagbootsToggled(Entity<WGIpcHabitComponent> ent, ref MagbootsToggledEvent args)
    {
        if (ent.Comp.Active == WGIpcHabit.Brace && !args.State && TryComp<MovedByPressureComponent>(ent, out var moved))
            moved.Enabled = false;
    }

    #endregion

    /// <summary>
    /// Snap: with the rest of the pair on and no other habit in its place, a limb of this maker's goes back on firmly and
    /// takes longer.
    /// </summary>
    private void OnRefit(Entity<WGIpcMakerPartComponent> ent, ref WGLimbRefitEvent args)
    {
        if (!TryComp<WGIpcHabitComponent>(args.Body, out var habit)
            || _prototypes.Index(ent.Comp.Maker).Habit != WGIpcHabit.Snap
            || FindHabit(args.Body, ent.Owner) != WGIpcHabit.Snap)
            return;

        args.DelayMultiplier *= habit.SnapDelay;
        args.Loose = false;
    }
}
