using System.Linq;
using Content.Shared._WG.Augments;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Robust.Shared.Prototypes;

namespace Content.Shared.Humanoid;

public abstract partial class SharedHumanoidAppearanceSystem
{
    /// <summary>
    /// Applies the profile's augments to a body: the server swaps the parts, then the styles are drawn. A slot the
    /// profile leaves natural keeps an augment the body already has, as its part does.
    /// </summary>
    protected void ApplyAugments(EntityUid uid, HumanoidCharacterProfile profile, HumanoidAppearanceComponent humanoid)
    {
        var ev = new WGApplyAugmentsEvent(profile);
        RaiseLocalEvent(uid, ref ev);
        ApplyAugmentVisuals(uid, profile, humanoid, keepUnpicked: true);
    }

    /// <summary>
    /// Draws each augment's style over its layers and hides missing limbs. What an earlier load drew is taken back
    /// first, unless something (the leg style) has replaced it since; with <paramref name="keepUnpicked"/>, only on
    /// the slots this profile picks. The editor doll passes false, so an unpicked augment comes off it.
    /// </summary>
    public void ApplyAugmentVisuals(EntityUid uid,
        HumanoidCharacterProfile profile,
        HumanoidAppearanceComponent humanoid,
        bool keepUnpicked = false)
    {
        // The species' layers are drawn in its first limbs: a custom body, with any others, has art of its own.
        var augments = profile.Augments.Where(a => a.Key.Index == 0).OrderBy(a => a.Key).ToList();
        var picked = augments.SelectMany(a => WGAugmentRules.Layers(a.Key.Slot)).ToHashSet();

        foreach (var (layer, info) in humanoid.AugmentLayers.ToList())
        {
            if (keepUnpicked && !picked.Contains(layer))
            {
                // The leg style reloads the species' legs under a kept augment.
                humanoid.CustomBaseLayers[layer] = info;
                continue;
            }

            if (humanoid.CustomBaseLayers.TryGetValue(layer, out var current) && current.Equals(info))
                humanoid.CustomBaseLayers.Remove(layer);
            humanoid.AugmentLayers.Remove(layer);
        }

        foreach (var layer in humanoid.AugmentHidden.ToList())
        {
            if (keepUnpicked && !picked.Contains(layer))
                continue;

            SetLayerVisibility((uid, humanoid), layer, true);
            humanoid.AugmentHidden.Remove(layer);
        }

        var digitigrade = WGAugmentRules.Digitigrade(profile, _proto);
        // On a body the trait's own limbs are drawn once it has fitted them.
        if (!keepUnpicked)
        {
            foreach (var slot in WGAugmentRules.ClaimedSlots(profile.TraitPreferences, _proto).Keys)
            {
                if (_proto.TryIndex(WGAugmentRules.TraitStyle(profile, slot), out var traitStyle))
                    WgDrawTraitLimb(humanoid, slot, traitStyle, digitigrade);
            }
        }

        // In slot order, so a hand's style draws over the one its arm put on that hand.
        foreach (var (place, choice) in augments)
        {
            var slot = place.Slot;
            if (!_proto.TryIndex(choice.Augment, out var augment))
                continue;

            if (augment.Kind == WGAugmentKind.Missing)
            {
                foreach (var layer in WGAugmentRules.Layers(slot))
                {
                    SetLayerVisibility((uid, humanoid), layer, false);
                    humanoid.AugmentHidden.Add(layer);
                }
                continue;
            }

            if (!augment.Styled || choice.Style is not { } styleId || !_proto.TryIndex(styleId, out var style))
                continue;

            foreach (var layer in WGAugmentRules.Layers(slot))
            {
                if (WGAugmentRules.Look(style, layer, digitigrade, humanoid, _proto) is not { } info)
                    continue;

                humanoid.CustomBaseLayers[layer] = info;
                humanoid.AugmentLayers[layer] = info;
            }
        }

        Dirty(uid, humanoid);
    }

    /// <summary>Draws a trait's limb in a style, fitted to the body's own limb shape. The caller dirties the component.</summary>
    public void WgDrawTraitLimb(HumanoidAppearanceComponent humanoid, WGAugmentSlot slot, WGAugmentStylePrototype style, bool digitigrade)
    {
        foreach (var layer in WGAugmentRules.Layers(slot))
        {
            if (WGAugmentRules.Look(style, layer, digitigrade, humanoid, _proto) is not { } look)
                continue;

            // White, so a layer drawn before in skin tint doesn't keep it.
            var info = look with { Color = look.Color ?? Color.White };
            humanoid.CustomBaseLayers[layer] = info;
            humanoid.AugmentLayers[layer] = info;
        }
    }

    /// <summary>
    /// Stops drawing a layer as a prosthetic that came off. The layer goes back to the character's leg style, or else
    /// to its species.
    /// </summary>
    public void WgForgetPartLook(Entity<HumanoidAppearanceComponent> body, HumanoidVisualLayers layer, ProtoId<HumanoidSpeciesSpriteLayer>? look)
    {
        var humanoid = body.Comp;
        if (look == null || !humanoid.CustomBaseLayers.TryGetValue(layer, out var drawn) || drawn.Id != look)
            return;

        humanoid.CustomBaseLayers.Remove(layer);
        humanoid.AugmentLayers.Remove(layer);
        if (humanoid.LegStyle is { } styleId && _proto.TryIndex(styleId, out var style) && style.Sprites.TryGetValue(layer, out var sprite))
            humanoid.CustomBaseLayers[layer] = new(sprite, humanoid.SkinColor);

        Dirty(body);
    }
}
