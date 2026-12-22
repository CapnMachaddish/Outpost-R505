using Content.Shared._WG.CombatConsole;
using Content.Shared.Weapons.Ranged;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Containers;

namespace Content.Server._WG.CombatConsole;

public sealed partial class WGCombatConsoleSystem
{
    /// <summary>The shortest wait between shots worth counting down on the console.</summary>
    public static readonly TimeSpan LongWait = TimeSpan.FromSeconds(2);

    /// <summary>Reads the firing provider's semantics and its existing ammunition-count event.</summary>
    public WGWeaponSupply GetWeaponSupply(EntityUid weapon)
    {
        var kind = GetSupplyKind(weapon);
        if (kind is WGWeaponSupplyKind.Unknown or WGWeaponSupplyKind.Infinite)
            return new WGWeaponSupply(kind, null, null);
        var ammunition = new GetAmmoCountEvent();
        RaiseLocalEvent(weapon, ref ammunition);
        return new WGWeaponSupply(kind, ammunition.Count, ammunition.Capacity);
    }

    /// <summary>
    /// When a weapon in a long wait can fire again: its own cycling, or the next round of a weapon that recharges and is
    /// empty. A wait is listed once it is long and stays until it ends, so it changes the snapshot twice a shot and a
    /// quick weapon never does.
    /// </summary>
    private TimeSpan? NextLongShot(WGCombatConsoleComponent settings, EntityUid weapon, WGWeaponSupply supply)
    {
        var next = TryComp<GunComponent>(weapon, out var gun) ? gun.NextFire : TimeSpan.Zero;
        if (supply is { Kind: WGWeaponSupplyKind.Recharging, Count: 0 } &&
            TryComp<RechargeBasicEntityAmmoComponent>(weapon, out var recharge) && recharge.NextCharge is { } charged && charged > next)
            next = charged;

        var wait = next - _timing.CurTime;
        if (wait > LongWait || wait > TimeSpan.Zero && settings.Waits.TryGetValue(weapon, out var listed) && listed == next)
        {
            settings.Waits[weapon] = next;
            return next;
        }

        settings.Waits.Remove(weapon);
        return null;
    }

    private WGWeaponSupplyKind GetSupplyKind(EntityUid weapon)
    {
        if (TryComp<BasicEntityAmmoProviderComponent>(weapon, out var basic))
            return basic.Count == null ? WGWeaponSupplyKind.Infinite :
                HasComp<RechargeBasicEntityAmmoComponent>(weapon) ? WGWeaponSupplyKind.Recharging : WGWeaponSupplyKind.Finite;
        if (TryComp<BallisticAmmoProviderComponent>(weapon, out var ballistic))
            return ballistic.InfiniteUnspawned ? WGWeaponSupplyKind.Infinite : WGWeaponSupplyKind.Finite;
        if (HasComp<ProjectileBatteryAmmoProviderComponent>(weapon) || HasComp<HitscanBatteryAmmoProviderComponent>(weapon))
            return WGWeaponSupplyKind.Energy;
        if (HasComp<MagazineAmmoProviderComponent>(weapon) || HasComp<ChamberMagazineAmmoProviderComponent>(weapon))
        {
            return _containers.TryGetContainer(weapon, "gun_magazine", out var container) &&
                container is ContainerSlot { ContainedEntity: { } magazine }
                ? GetSupplyKind(magazine) : WGWeaponSupplyKind.Finite;
        }
        return HasComp<RevolverAmmoProviderComponent>(weapon) || HasComp<ContainerAmmoProviderComponent>(weapon) ||
            HasComp<SolutionAmmoProviderComponent>(weapon) ? WGWeaponSupplyKind.Finite : WGWeaponSupplyKind.Unknown;
    }
}
