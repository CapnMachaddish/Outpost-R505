using Content.Server._WG.BodyRig;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.Genitals;
using Content.Shared._WG.Genitals.Components;
using Content.Shared.Humanoid;

namespace Content.Server._WG.Genitals;

// The organs stay in the torso, but a custom body may show them on another part, and they go unseen with that.
public sealed partial class GenitalOrganSystem
{
    private void OnBodyRigPresent(Entity<GenitalsComponent> ent, ref BodyRigPresentEvent args)
    {
        UpdateLost(ent, ent.Comp);
    }

    /// <summary>Notes which organs are on a part of the custom body that isn't there.</summary>
    private void UpdateLost(EntityUid body, GenitalsComponent genitals)
    {
        var lost = GenitalSlotFlags.None;
        if (TryComp<BodyRigLimbsComponent>(body, out var limbs)
            && limbs.Body is { } rig
            && TryComp<HumanoidAppearanceComponent>(body, out var humanoid))
        {
            if (IsLost(rig, humanoid.BodyRigPresent, BodyRigAnchorSlot.Breasts))
                lost |= GenitalSlotFlags.Breasts;

            if (IsLost(rig, humanoid.BodyRigPresent, BodyRigAnchorSlot.Penis))
                lost |= GenitalSlotFlags.Penis | GenitalSlotFlags.Testicles;

            if (IsLost(rig, humanoid.BodyRigPresent, BodyRigAnchorSlot.Vagina))
                lost |= GenitalSlotFlags.Vagina;
        }

        if (genitals.Lost == lost)
            return;

        genitals.Lost = lost;
        DirtyField(body, genitals, nameof(GenitalsComponent.Lost));
    }

    private static bool IsLost(BodyRigData rig, ulong present, BodyRigAnchorSlot slot)
    {
        var part = BodyRigPose.Carrier(rig, slot, -1);
        return part >= 0 && !BodyRigRules.Showing(rig, present)[part];
    }
}
