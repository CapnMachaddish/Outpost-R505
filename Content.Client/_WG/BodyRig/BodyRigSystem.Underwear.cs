using System.Numerics;
using Content.Client.DisplacementMap;
using Content.Shared._WG.BodyRig;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Client.GameObjects;
using Robust.Shared.Utility;

namespace Content.Client._WG.BodyRig;

// Underwear markings over a custom body, for a player who has them shown. They are refitted as clothing is: socks with
// the map of shoes, the rest with that of jumpsuits.
public sealed partial class BodyRigSystem
{
    [Dependency] private DisplacementMapSystem _displacement = default!;

    /// <summary>The layers of the underwear a humanoid shows on its custom body, each with the warped slot it is refitted as.</summary>
    private Dictionary<string, int> UnderwearOf(HumanoidAppearanceComponent humanoid)
    {
        var layers = new Dictionary<string, int>();
        if (!humanoid.BodyRigUnderwear)
            return layers;

        foreach (var category in BodyRigRules.Underwear)
        {
            if (!humanoid.MarkingSet.Markings.TryGetValue(category, out var worn))
                continue;

            var slot = BodyRigRules.WarpedIndex(category == MarkingCategories.UndergarmentSocks ? "shoes" : "jumpsuit");
            foreach (var marking in worn)
            {
                if (!_markings.TryGetMarking(marking, out var prototype))
                    continue;

                foreach (var sprite in prototype.Sprites)
                {
                    // The humanoid system keys each marking sprite's layer this way.
                    if (sprite is SpriteSpecifier.Rsi rsi)
                        layers[$"{prototype.ID}-{rsi.RsiState}"] = slot;
                }
            }
        }

        return layers;
    }

    /// <summary>The index of the lowest layer of the underwear shown on a custom body, or null when there is none.</summary>
    public int? UnderwearIndex(Entity<SpriteComponent?> sprite)
    {
        if (!_worn.TryGetValue(sprite.Owner, out var worn))
            return null;

        int? lowest = null;
        foreach (var key in worn.Underwear.Keys)
        {
            // A layer's map is under it.
            if ((_sprite.LayerMapTryGet(sprite, $"{key}{DisplacementSuffix}", out var index, false)
                 || _sprite.LayerMapTryGet(sprite, key, out index, false))
                && (lowest == null || index < lowest))
            {
                lowest = index;
            }
        }

        return lowest;
    }

    /// <summary>Refits the underwear's newly drawn layers to the body. Art not drawn for the 32x32 frame stays as it is.</summary>
    private void FitUnderwear(Entity<SpriteComponent?> sprite, Worn worn, HumanoidAppearanceComponent humanoid)
    {
        var spriteComp = sprite.Comp!;
        foreach (var (key, slot) in worn.Underwear)
        {
            if (!_sprite.LayerMapTryGet(sprite, key, out var index, false)
                || spriteComp[index] is not SpriteComponent.Layer { ActualRsi: { } rsi } layer
                || rsi.Size != new Vector2i(BodyRigRules.FrameSize, BodyRigRules.FrameSize))
            {
                continue;
            }

            var added = new HashSet<string>();
            if (!_displacement.TryAddDisplacement(StandInMaps(slot), spriteComp, index, key, added))
                continue;

            // Taken off with the markings when they are next drawn.
            humanoid.ClientMarkingLayers.UnionWith(added);
            worn.Refitted.Add(layer);
            if (_sprite.LayerMapTryGet(sprite, key, out index, false))
            {
                _sprite.LayerSetScale(sprite, index, Vector2.One * worn.Variant.Baked.Scale);
                _sprite.LayerSetOffset(sprite, index, BodyOffset(worn.Variant.Rig));
            }

            var mapKey = $"{key}{DisplacementSuffix}";
            var map = MapState(worn.Variant, slot, spriteComp, new[] { key });
            var warp = new Warp(slot, map, ClothOf(worn.Variant, slot, map, layer));
            worn.Warped[mapKey] = warp;
            SetMap(sprite, worn, mapKey, warp);
        }
    }
}
