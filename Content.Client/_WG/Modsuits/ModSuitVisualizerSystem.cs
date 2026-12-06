using System.Linq;
using Content.Client.Clothing;
using Content.Client._WG.BodyRig;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared.Clothing;
using Content.Shared.Clothing.Components;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Robust.Client.GameObjects;

namespace Content.Client._WG.Modsuits;

public sealed partial class ModSuitVisualizerSystem : VisualizerSystem<ModSuitSealedVisualsComponent>
{
    [Dependency] private SharedItemSystem _item = default!;
    [Dependency] private ClientClothingSystem _clothing = default!;
    [Dependency] private BodyRigSystem _bodyRig = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ModSuitSealedVisualsComponent, GetEquipmentVisualsEvent>(OnGetEquipmentVisuals,
            after: new[] { typeof(ClientClothingSystem) });
    }

    private void OnGetEquipmentVisuals(Entity<ModSuitSealedVisualsComponent> ent, ref GetEquipmentVisualsEvent args)
    {
        if (!TryComp(ent, out AppearanceComponent? appearance)
            || !AppearanceSystem.TryGetData<bool>(ent, ModSuitVisuals.Sealed, out var isSealed, appearance)
            || !isSealed
            || IsDisguised(ent))
            return;

        if (!ent.Comp.ClothingVisuals.TryGetValue(args.Slot, out var layers))
            return;

        if (TryComp(args.Equipee, out InventoryComponent? inventory)
            && inventory.SpeciesId != null
            && !_bodyRig.Refits(args.Equipee, ent, args.Slot)
            && ent.Comp.ClothingVisuals.TryGetValue($"{args.Slot}-{inventory.SpeciesId}", out var speciesLayers)
            && (!TryComp(ent, out ClothingComponent? clothing) || _clothing.SpeciesStatesExist(ent, clothing, speciesLayers)))
            layers = speciesLayers;

        var i = 0;
        foreach (var layer in layers)
        {
            var key = layer.MapKeys?.FirstOrDefault();
            if (key == null)
            {
                key = i == 0 ? $"{args.Slot}-sealed" : $"{args.Slot}-sealed-{i}";
                i++;
            }

            args.Layers.Add((key, layer));
        }
    }

    private bool IsDisguised(EntityUid uid)
    {
        if (!TryComp<ChameleonClothingComponent>(uid, out var chameleon))
            return false;

        var selected = chameleon.Default;
        return selected != null && MetaData(uid).EntityPrototype?.ID != selected.Value.Id;
    }

    protected override void OnAppearanceChange(EntityUid uid, ModSuitSealedVisualsComponent component, ref AppearanceChangeEvent args)
    {
        if (!AppearanceSystem.TryGetData<bool>(uid, ModSuitVisuals.Sealed, out var isSealed, args.Component))
            return;

        if (args.Sprite != null && SpriteSystem.LayerMapTryGet((uid, args.Sprite), component.SpriteLayer, out var layer, false))
            SpriteSystem.LayerSetVisible((uid, args.Sprite), layer, isSealed && !IsDisguised(uid));

        _item.VisualsChanged(uid);
    }
}
