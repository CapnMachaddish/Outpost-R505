using Content.Shared._WG.Underwear;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;

namespace Content.Shared.Preferences;

public sealed partial class HumanoidCharacterProfile
{
    /// <summary>Garments that start hidden. In-round changes only affect the wearer.</summary>
    [DataField]
    public UnderwearSlot HiddenUnderwear { get; set; }

    /// <summary>Changes the initial visibility without dropping the garment or its colours.</summary>
    public HumanoidCharacterProfile WithUnderwearShown(UnderwearSlot slot, bool shown)
    {
        return new(this) { HiddenUnderwear = shown ? HiddenUnderwear & ~slot : HiddenUnderwear | slot };
    }

    /// <summary>Applies saved defaults to a fresh set of appearance layers, including studio drawings.</summary>
    public void ApplyUnderwearDefaults(HumanoidAppearanceComponent body)
    {
        body.HiddenCustomMarkings.Clear();
        foreach (var (category, designs) in body.MarkingSet.Markings)
        {
            var slot = UnderwearSlots.Of(category);
            if (slot == UnderwearSlot.None)
                continue;

            // The preview may share a design with the profile or another doll.
            for (var i = 0; i < designs.Count; i++)
            {
                designs[i] = new Marking(designs[i]) { Visible = (HiddenUnderwear & slot) == 0 };
            }
        }

        foreach (var drawing in body.CustomMarkings)
        {
            if ((HiddenUnderwear & UnderwearSlots.Of(drawing.Placement)) != 0)
                body.HiddenCustomMarkings.Add(drawing);
        }
    }

    /// <summary>Which regions the creator can count on underwear to cover at spawn.</summary>
    public UnderwearSlot WornUnderwear(MarkingManager manager)
    {
        var worn = UnderwearSlot.None;
        if (BodyRig == null || BodyRigUnderwear)
        {
            foreach (var design in Appearance.Markings)
            {
                if (manager.TryGetMarking(design, out var prototype))
                    worn |= UnderwearSlots.Of(prototype.MarkingCategory);
            }
        }

        foreach (var drawing in CustomMarkings)
            worn |= UnderwearSlots.Of(drawing.Placement);

        return worn & ~HiddenUnderwear;
    }
}
