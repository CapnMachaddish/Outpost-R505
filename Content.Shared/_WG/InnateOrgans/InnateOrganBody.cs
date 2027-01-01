using System.Linq;
using Content.Shared._WG.Augments;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.BloodChemistry;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.Genitals.Profile;
using Content.Shared.Body.Prototypes;
using Content.Shared.Preferences;
using Content.Shared.Traits;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.InnateOrgans;

/// <summary>What the rules for picked organs have to know of a character's body.</summary>
public sealed class InnateOrganBody
{
    public string Species = string.Empty;

    /// <summary>The effective biotype.</summary>
    public WGBiotype Biotype;

    /// <summary>The blood chemistry of its species.</summary>
    public ProtoId<WGBloodChemistryPrototype>? NativeBlood;

    /// <summary>The body the character is built with, before its custom body changes the limbs.</summary>
    public BodyPrototype? Body;

    /// <summary>The parts an organ can go in, in order; null for a custom body that isn't known here.</summary>
    public List<WGAugmentPlace>? Places;

    /// <summary>Parts that can't hold one: missing, or metal on a body of flesh.</summary>
    public readonly HashSet<WGAugmentPlace> Blocked = new();

    /// <summary>Organ slots that cyberware fills.</summary>
    public readonly HashSet<string> Augmented = new();

    /// <summary>The traits the character has.</summary>
    public IReadOnlySet<ProtoId<TraitPrototype>> Traits = new HashSet<ProtoId<TraitPrototype>>();

    public bool Wings;

    /// <summary>Whether the character may have adult organs, by the rule its anatomy follows.</summary>
    public bool Adult;

    /// <summary>Whether it has a tail that is only drawn, which a gland in the torso stings with.</summary>
    public bool DrawnTail;

    /// <summary>Whether the custom body or the biotype's body has the organ slot itself.</summary>
    public bool HasOrgan(string slot)
    {
        return Body != null && Body.Slots.Values.Any(part => part.Organs.ContainsKey(slot));
    }

    public bool HasPlace(WGAugmentPlace place)
    {
        if (Blocked.Contains(place))
            return false;

        return Places?.Contains(place)
               ?? (place.Slot is WGAugmentSlot.Head or WGAugmentSlot.Chest ? place.Index == 0
                   : WGAugmentLayout.IsLimb(place.Slot) && place.Index < BodyRigRules.MaxPartsCap);
    }

    /// <summary>Reads a profile's body.</summary>
    /// <param name="rig">Its custom body, where that is known.</param>
    public static InnateOrganBody Of(HumanoidCharacterProfile profile,
        IPrototypeManager proto,
        IComponentFactory factory,
        BodyRigData? rig = null)
    {
        var body = new InnateOrganBody
        {
            Species = profile.Species,
            Traits = profile.TraitPreferences,
            Biotype = WGBiotypeGates.Effective(profile, proto),
            NativeBlood = WGBloodChemistryRules.Native(proto, profile.Species)?.ID,
            Body = WGAugmentRules.Body(profile.Species, profile.Biotype, proto, factory),
            Adult = GenitalProfileValidator.IsEligibleClamped(profile.Age, profile.Species, proto),
        };

        var custom = rig != null || profile.BodyRig != null;
        var claimed = WGAugmentRules.ClaimedSlots(profile.TraitPreferences, proto);
        foreach (var slot in claimed.Keys.Concat(profile.Augments.Keys.Select(place => place.Slot)))
        {
            if (WGAugmentRules.OrganSlot(slot) is { } organ)
                body.Augmented.Add(organ);
        }

        var layout = rig == null ? null : WGAugmentLayout.Parts(rig);
        if (!custom || layout != null)
        {
            body.Places = new List<WGAugmentPlace> { WGAugmentSlot.Chest, WGAugmentSlot.Head };
            body.Places.AddRange(layout != null
                ? layout.Keys.Where(place => WGAugmentLayout.IsLimb(place.Slot)).Order()
                : WGAugmentLayout.Limbs.Where(slot => WGAugmentRules.SlotAvailable(profile.Species, slot, proto, factory, profile.Biotype))
                    .Select(slot => new WGAugmentPlace(slot)));
        }

        // Metal can't be hurt as flesh is, so a flesh organ in it would be safe from everything. A synthetic's modules can.
        var candidates = body.Places ?? profile.Augments.Keys.Concat(claimed.Keys.Select(slot => new WGAugmentPlace(slot))).ToList();
        foreach (var place in candidates)
        {
            if (!WGAugmentLayout.IsLimb(place.Slot))
                continue;

            var above = rig != null && layout != null ? WGAugmentLayout.Above(rig, layout, place)
                : !custom && WGAugmentRules.LimbAbove(place.Slot) is { } carrier ? new WGAugmentPlace(carrier, place.Index)
                : null;
            if (IsMissing(profile, place, proto)
                || above is { } on && IsMissing(profile, on, proto)
                || body.Biotype != WGBiotype.Synthetic
                && WGAugmentRules.Synthetic(profile.Species, place, profile.Augments, claimed, proto, factory, profile.Biotype, custom, above))
                body.Blocked.Add(place);
        }

        body.Wings = rig != null ? rig.Parts.Exists(part => (part.Abilities & BodyRigAbility.Wing) != 0)
            : custom || InnateOrganRules.HasWings(profile.Appearance.Markings.Select(marking => marking.MarkingId), proto);
        body.DrawnTail = !custom && InnateOrganRules.HasTail(profile.Appearance.Markings.Select(marking => marking.MarkingId), proto);
        return body;
    }

    private static bool IsMissing(HumanoidCharacterProfile profile, WGAugmentPlace place, IPrototypeManager proto)
    {
        return profile.Augments.TryGetValue(place, out var choice)
               && proto.TryIndex(choice.Augment, out var augment)
               && augment.Kind == WGAugmentKind.Missing;
    }
}
