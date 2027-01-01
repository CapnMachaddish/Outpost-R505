using Content.Shared.Humanoid;
using Content.Shared.Inventory.Events;

namespace Content.Shared._WG.Moyo;

/// <summary>Refuses clothing cut for another species at the equip attempt, with a word about why.</summary>
public sealed partial class WGSpeciesWearSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSpeciesWearComponent, BeingEquippedAttemptEvent>(OnBeingEquippedAttempt);
    }

    private void OnBeingEquippedAttempt(Entity<WGSpeciesWearComponent> ent, ref BeingEquippedAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        // Anything without a species, a mannequin or a storage slot on a locker, is not a body it was cut for either.
        if (TryComp(args.EquipTarget, out HumanoidAppearanceComponent? humanoid) && ent.Comp.Species.Contains(humanoid.Species))
            return;

        // A locale id: the inventory system words the refusal.
        args.Reason = "wg-species-wear-refused";
        args.Cancel();
    }
}
