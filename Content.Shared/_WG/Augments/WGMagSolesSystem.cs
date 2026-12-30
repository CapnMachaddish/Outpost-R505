using Content.Shared.Actions;
using Content.Shared.Alert;
using Content.Shared.Atmos.Components;
using Content.Shared.Clothing;
using Content.Shared.Gravity;
using Content.Shared.Inventory;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Movement.Systems;
using Content.Shared.Slippery;

namespace Content.Shared._WG.Augments;

/// <summary>
/// Runs <see cref="WGMagSolesComponent"/>: while on, the body keeps its footing on a grid without gravity, isn't blown
/// about or thrown by an impact and doesn't slip, as in magboots.
/// </summary>
public sealed partial class WGMagSolesSystem : EntitySystem
{
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private ItemToggleSystem _toggle = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMagSolesComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGMagSolesComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGMagSolesComponent, WGToggleMagSolesEvent>(OnToggle);
        SubscribeLocalEvent<WGMagSolesComponent, IsWeightlessEvent>(OnIsWeightless);
        SubscribeLocalEvent<WGMagSolesComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshSpeed);
        SubscribeLocalEvent<WGMagSolesComponent, SlipAttemptEvent>(OnSlip);
        SubscribeLocalEvent<WGMagSolesComponent, MagbootsToggledEvent>(OnMagbootsToggled);
    }

    private void OnMapInit(Entity<WGMagSolesComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGMagSolesComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        SetEnabled(ent, false);
        _actions.RemoveAction(ent.Owner, ent.Comp.ActionEntity);
    }

    private void OnToggle(Entity<WGMagSolesComponent> ent, ref WGToggleMagSolesEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        args.Toggle = true;
        SetEnabled(ent, !ent.Comp.Enabled);
    }

    /// <summary>Switches the soles on or off.</summary>
    public void SetEnabled(Entity<WGMagSolesComponent> ent, bool enabled)
    {
        if (ent.Comp.Enabled == enabled)
            return;

        ent.Comp.Enabled = enabled;
        Dirty(ent);
        _speed.RefreshMovementSpeedModifiers(ent);

        // Magboots worn over the soles hold on by themselves.
        if (enabled || !WearsActiveMagboots(ent))
            SetHeld(ent, enabled);

        _gravity.RefreshWeightless(ent.Owner);

        var ev = new MagbootsToggledEvent(ent, enabled);
        RaiseLocalEvent(ent, ref ev);
    }

    /// <summary>Boots switched off or taken off over soles that are on leave the body held by the soles.</summary>
    private void OnMagbootsToggled(Entity<WGMagSolesComponent> ent, ref MagbootsToggledEvent args)
    {
        if (ent.Comp.Enabled && !args.State && args.Magboots != ent.Owner)
            SetHeld(ent, true);
    }

    private void SetHeld(Entity<WGMagSolesComponent> ent, bool held)
    {
        if (TryComp<MovedByPressureComponent>(ent, out var moved))
            moved.Enabled = !held;

        if (held)
            _alerts.ShowAlert(ent, ent.Comp.Alert);
        else
            _alerts.ClearAlert(ent, ent.Comp.Alert);
    }

    private bool WearsActiveMagboots(EntityUid body)
    {
        return _inventory.TryGetSlotEntity(body, "shoes", out var shoes)
               && HasComp<MagbootsComponent>(shoes)
               && _toggle.IsActivated(shoes.Value);
    }

    private void OnIsWeightless(Entity<WGMagSolesComponent> ent, ref IsWeightlessEvent args)
    {
        if (args.Handled || !ent.Comp.Enabled || !_gravity.EntityOnGravitySupportingGridOrMap(ent.Owner))
            return;

        args.IsWeightless = false;
        args.Handled = true;
    }

    private void OnRefreshSpeed(Entity<WGMagSolesComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.Enabled)
            args.ModifySpeed(ent.Comp.WalkModifier, ent.Comp.SprintModifier);
    }

    private void OnSlip(Entity<WGMagSolesComponent> ent, ref SlipAttemptEvent args)
    {
        if (ent.Comp.Enabled)
            args.NoSlip = true;
    }
}
