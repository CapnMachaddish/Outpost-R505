using System.Linq;
using Content.Shared._WG.Augments;
using Content.Shared._WG.LegStyle;
using Content.Shared.Body.Components;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Augments;

public sealed partial class WGAugmentSystem
{
    [Dependency] private SharedHumanoidAppearanceSystem _humanoid = default!;

    /// <summary>
    /// Draws the limbs a trait fitted in <see cref="WGAugmentRules.TraitLimbStyle"/>, fitted to the body's own limb shape, so an
    /// Avali's prosthetic arm keeps the Avali outline instead of the human one.
    /// </summary>
    public void StyleTraitLimbs(EntityUid body, params WGAugmentSlot[] slots)
    {
        if (!TryComp<BodyComponent>(body, out var bodyComp) || !TryComp<HumanoidAppearanceComponent>(body, out var humanoid))
            return;

        EnsureComp<WGTraitLimbsComponent>(body).Slots.UnionWith(slots);
        foreach (var slot in slots)
        {
            StyleTraitLimb((body, bodyComp, humanoid), slot, WGAugmentRules.TraitLimbStyle);
        }

        Dirty(body, humanoid);
    }

    /// <summary>Draws one of a trait's limbs in a style, on the body and on the part. The caller dirties the appearance.</summary>
    private void StyleTraitLimb(Entity<BodyComponent, HumanoidAppearanceComponent> body, WGAugmentSlot slot, ProtoId<WGAugmentStylePrototype> styleId)
    {
        if (!_proto.TryIndex(styleId, out var style) || FindLimb((body, body.Comp1), slot) is not { } limb)
            return;

        var humanoid = body.Comp2;
        var digitigrade = humanoid.LegStyle is { } legStyle
                          && _proto.TryIndex(legStyle, out var legProto)
                          && legProto.Stance == LegStance.Digitigrade;

        _humanoid.WgDrawTraitLimb(humanoid, slot, style, digitigrade);
        StyleLimb(body, limb.Id, style, digitigrade);
    }

    /// <summary>
    /// Gives a custom body the limbs a trait comes with, each in place of the first of its slot. False, and nothing
    /// done, for any other body.
    /// </summary>
    public bool FitTraitLimbs(EntityUid body, params (WGAugmentSlot Slot, EntProtoId Limb)[] limbs)
    {
        if (!TryComp<BodyComponent>(body, out var bodyComp) || !_bodyRig.IsFitted(body))
            return false;

        foreach (var (slot, limb) in limbs)
        {
            // Like the traits, adds no limb where there is none.
            if (FindLimb((body, bodyComp), slot) != null)
                ReplaceLimb((body, bodyComp), slot, limb);
        }

        StyleTraitLimbs(body, limbs.Select(limb => limb.Slot).ToArray());
        return true;
    }

    /// <summary>
    /// Draws a trait's limbs in the styles picked for them, then puts the profile's augments back after its traits ran.
    /// A trait that fits its own limbs deletes the old ones with the hands, feet and implants on them; installing again
    /// only adds what is missing.
    /// </summary>
    internal void ReapplyOverTraits(EntityUid body, HumanoidCharacterProfile profile)
    {
        if (WGAugmentRules.ClaimedSlots(profile.TraitPreferences, _proto).Count == 0
            || !TryComp<HumanoidAppearanceComponent>(body, out var humanoid)
            || !TryComp<BodyComponent>(body, out var bodyComp))
            return;

        // Before the augments, so a hand picked for a trait's arm keeps its own look. A custom body's art is its own.
        if (profile.BodyRig == null && TryComp<WGTraitLimbsComponent>(body, out var fitted))
        {
            foreach (var slot in fitted.Slots)
            {
                if (profile.AugmentTraitStyles.TryGetValue(slot, out var style))
                    StyleTraitLimb((body, bodyComp, humanoid), slot, style);
            }
        }

        Apply((body, bodyComp), profile);
        _humanoid.ApplyAugmentVisuals(body, profile, humanoid, keepUnpicked: true);
    }
}
