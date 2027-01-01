using Content.Shared._WG.HoldToAttack;
using Content.Shared.Chemistry.Components;
using Content.Shared.Cuffs.Components;
using Content.Shared.Flash.Components;
using Content.Shared.Fluids.Components;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Client._WG.HoldToAttack;

/// <summary>
/// The hold to attack option: decides when a held button counts as let go and pressed again. The weapon systems then
/// send the same requests a click would, so the server's cooldowns still set the rate.
/// </summary>
public sealed partial class WGHoldToAttackSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;

    private bool _enabled;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, WGHoldToAttackCVars.Enabled, on => _enabled = on, true);
    }

    /// <summary>Whether a gun that has fired its one shot for this press fires another while the button stays down.</summary>
    public bool RepeatsShot(Entity<GunComponent> gun)
    {
        if (!_enabled || gun.Comp.SelectedMode != SelectiveFire.SemiAuto || gun.Comp.ShotCounter == 0 || gun.Comp.BurstActivated)
            return false;

        // A gun worked by hand between shots would only click on an empty chamber.
        if (TryComp<BallisticAmmoProviderComponent>(gun, out var ballistic) && !ballistic.AutoCycle
            || TryComp<ChamberMagazineAmmoProviderComponent>(gun, out var chamber) && !chamber.AutoCycle)
            return false;

        return !HasComp<WGDeliberateAttackComponent>(gun);
    }

    /// <summary>
    /// Whether a gun that has fired and doesn't repeat waits for the trigger to be let go. Without this a held
    /// semi-automatic still fires again, slowly: its next request, for no rounds, resets the shot counter.
    /// </summary>
    public bool AwaitsPress(Entity<GunComponent> gun)
    {
        return _enabled
               && gun.Comp.SelectedMode == SelectiveFire.SemiAuto
               && gun.Comp.ShotCounter != 0
               && !gun.Comp.BurstActivated
               && !RepeatsShot(gun);
    }

    /// <summary>
    /// Whether a weapon that has swung for this press swings again while the button stays down. For light swings only:
    /// a heavy blow winds up and is always a press of its own.
    /// </summary>
    public bool RepeatsSwing(EntityUid weapon, MeleeWeaponComponent melee)
    {
        if (!_enabled || !melee.Attacking || melee.NextAttack > _timing.CurTime || HasComp<GunComponent>(weapon))
            return false;

        // A swing with these uses them up, on whoever it lands on.
        return !HasComp<WGDeliberateAttackComponent>(weapon)
               && !HasComp<FlashComponent>(weapon)
               && !HasComp<HandcuffComponent>(weapon)
               && !HasComp<HyposprayComponent>(weapon)
               && !HasComp<SpillableComponent>(weapon);
    }
}
