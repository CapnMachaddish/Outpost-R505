using Content.Shared._Lua.AmmoLoader;
using Content.Shared._Mono.AmmoLoader;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Containers;

namespace Content.Server._WG.MachineMagnet;

/// <summary>Stores the ship ammunition an ammo loader's magnet reaches.</summary>
public sealed partial class WGAmmoLoaderMagnetSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _containers = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<AmmoLoaderComponent, WGMachineMagnetPullEvent>(OnPull);
    }

    private void OnPull(Entity<AmmoLoaderComponent> ent, ref WGMachineMagnetPullEvent args)
    {
        if (AmmoLoaderCapacity.GetStoredAmmoUnitCount(EntityManager, ent.Comp) >= ent.Comp.MaxCapacity)
        {
            args.Full = true;
            return;
        }

        if (TryComp<CartridgeAmmoComponent>(args.Item, out var cartridge) && cartridge.Spent)
            return;

        // The loader's own insert check refuses empty magazines, what doesn't fit, and anything while it is unbolted.
        args.Taken = _containers.Insert(args.Item, ent.Comp.Container);
    }
}
