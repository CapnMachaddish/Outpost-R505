using System.Numerics;
using Content.Client.Atmos.EntitySystems;
using Content.Shared._WG.BodyRig;
using Robust.Client.GameObjects;

namespace Content.Client._WG.BodyRig;

// Flames on a custom body. They are drawn for a human, as clothing is, and refitted as clothing is: with a map of the
// body, at twice the size on a 64 canvas. The map follows the frames of the walk and poses like those of clothing.
public sealed partial class BodyRigSystem
{
    private const string FireShader = "WGBodyRigFire";

    /// <summary>The shader flames have without a map (FireVisualizerSystem).</summary>
    private const string PlainFireShader = "unshaded";

    private static readonly (Enum Layer, string Map)[] FireLayers =
    {
        (FireVisualLayers.Fire, "wg-body-rig-fire"),
        (FireUnderlayVisualLayers.Underlay, "wg-body-rig-fire-underlay"),
    };

    /// <summary>Refits the flame layers that aren't yet. They are there before anything burns, but may be added late.</summary>
    private void FitFire(Entity<SpriteComponent?> sprite, Worn worn)
    {
        foreach (var (key, mapKey) in FireLayers)
        {
            var refitted = _sprite.LayerMapTryGet(sprite, mapKey, out _, false);
            if (!_sprite.LayerMapTryGet(sprite, key, out var index, false) || sprite.Comp![index] is not SpriteComponent.Layer layer)
            {
                // Its flames were taken off, and the map would be copied to nothing.
                if (refitted)
                    _sprite.RemoveLayer(sprite, mapKey, false);

                worn.Flames.Remove(key);
                continue;
            }

            if (refitted || layer.ActualRsi is not { } rsi || rsi.Size != new Vector2i(BodyRigRules.FrameSize, BodyRigRules.FrameSize))
                continue;

            worn.Flames[key] = (layer.Scale, layer.Offset);
            worn.Refitted.Add(layer);
            _sprite.LayerSetScale(sprite, index, layer.Scale * worn.Variant.Baked.Scale);
            _sprite.LayerSetOffset(sprite, index, layer.Offset + BodyOffset(worn.Variant.Rig));
            sprite.Comp.LayerSetShader(index, FireShader);

            var map = _sprite.AddRsiLayer(sprite, BodyRigVariant.FireState, MapOf(worn, -1, BodyRigVariant.FireState), index);
            _sprite.LayerMapSet(sprite, mapKey, map);
            if (sprite.Comp[map] is SpriteComponent.Layer mapLayer)
            {
                mapLayer.CopyToShaderParameters = new SpriteComponent.CopyToShaderParameters(key)
                {
                    ParameterTexture = "displacementMap",
                    ParameterUV = "displacementUV",
                };
            }

            worn.Warped[mapKey] = new Warp(-1, BodyRigVariant.FireState, null, null, Vector2.One);
        }
    }

    /// <summary>Whether a body has flames on it now. Their layers are there all the time.</summary>
    private bool Burns(Entity<SpriteComponent?> sprite, Worn worn)
    {
        foreach (var key in worn.Flames.Keys)
        {
            if (_sprite.LayerMapTryGet(sprite, key, out var index, false) && sprite.Comp![index].Visible)
                return true;
        }

        return false;
    }

    /// <summary>Puts the flame layers back as they are on a human.</summary>
    private void UnfitFire(Entity<SpriteComponent?> sprite, Worn worn)
    {
        foreach (var (key, mapKey) in FireLayers)
        {
            _sprite.RemoveLayer(sprite, mapKey, false);
            worn.Warped.Remove(mapKey);
            if (!worn.Flames.Remove(key, out var rest) || !_sprite.LayerMapTryGet(sprite, key, out var index, false))
                continue;

            _sprite.LayerSetScale(sprite, index, rest.Scale);
            _sprite.LayerSetOffset(sprite, index, rest.Offset);
            sprite.Comp!.LayerSetShader(index, PlainFireShader);
        }
    }
}
