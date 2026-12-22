using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Containers;

namespace Content.Server._WG.LiveFixes;

/// <summary>
/// Empties a revolver's chamber when the round in it is deleted. The slot kept pointing at the round, so saving the
/// revolver with a ship or a deposit box failed to resolve it.
/// </summary>
public sealed partial class WGRevolverRoundCleanupSystem : EntitySystem
{
    private const string AmmoContainer = "revolver-ammo";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RevolverAmmoProviderComponent, EntRemovedFromContainerMessage>(OnRoundRemoved);
    }

    private void OnRoundRemoved(Entity<RevolverAmmoProviderComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        // A round taken out alive is cleared by whatever took it.
        if (args.Container.ID != AmmoContainer || !TerminatingOrDeleted(args.Entity) || TerminatingOrDeleted(ent))
            return;

        var index = ent.Comp.AmmoSlots.IndexOf(args.Entity);
        if (index < 0)
            return;

        ent.Comp.AmmoSlots[index] = null;
        ent.Comp.Chambers[index] = null;
        Dirty(ent);
    }
}
