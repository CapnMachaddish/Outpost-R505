using Content.Shared.Humanoid;
using Robust.Client.GameObjects;

namespace Content.Client.Humanoid;

public sealed partial class HumanoidAppearanceSystem
{
    /// <summary>Gives a sprite without a wings layer one just above the head top, where the in-game body has it.</summary>
    private void ReserveWingsLayer(EntityUid uid, SpriteComponent sprite)
    {
        var sprites = EntityManager.System<SpriteSystem>();
        if (sprites.LayerMapTryGet((uid, sprite), HumanoidVisualLayers.Wings, out _, false)
            || !sprites.LayerMapTryGet((uid, sprite), HumanoidVisualLayers.HeadTop, out var headTop, false))
            return;

        sprites.AddBlankLayer((uid, sprite), headTop + 1);
        sprites.LayerMapSet((uid, sprite), HumanoidVisualLayers.Wings, headTop + 1);
    }
}

