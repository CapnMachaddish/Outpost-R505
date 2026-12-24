using Content.Shared._WG.RaceAvali.PackBraid;
using Content.Shared.Clothing.Components;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.Item;
using Robust.Client.GameObjects;

namespace Content.Client._WG.RaceAvali;

/// <summary>Shows a strand for each person in a braid, in their color.</summary>
public sealed partial class WGPackBraidVisualizerSystem : VisualizerSystem<WGPackBraidComponent>
{
    [Dependency] private ClothingSystem _clothing = default!;
    [Dependency] private SharedItemSystem _item = default!;

    protected override void OnAppearanceChange(EntityUid uid, WGPackBraidComponent component, ref AppearanceChangeEvent args)
    {
        TryComp<ClothingComponent>(uid, out var clothing);
        for (var layer = WGPackBraidLayers.First; layer <= WGPackBraidLayers.Fourth; layer++)
        {
            var woven = AppearanceSystem.TryGetData<Color>(uid, layer, out var color, args.Component);
            SpriteSystem.LayerSetVisible(uid, layer, woven);
            SpriteSystem.LayerSetColor(uid, layer, color);
            if (clothing == null)
                continue;

            foreach (var slot in clothing.ClothingVisuals.Keys)
            {
                _clothing.SetLayerColor(clothing, slot, $"{slot}-strand-{(int) layer}", woven ? color : Color.Transparent);
            }
        }

        // The worn layers are only built again when asked.
        _item.VisualsChanged(uid);
    }
}
