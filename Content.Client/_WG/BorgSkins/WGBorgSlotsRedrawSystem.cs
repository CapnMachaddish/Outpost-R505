using Content.Client.Clothing;
using Content.Shared.Inventory;
using Content.Shared.Silicons.Borgs.Components;

namespace Content.Client._WG.BorgSkins;

/// <summary>Redraws what a cyborg wears when its slots move, as when it picks its type or skin with a hat already on.</summary>
public sealed partial class WGBorgSlotsRedrawSystem : EntitySystem
{
    [Dependency] private ClientClothingSystem _clothing = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BorgChassisComponent, InventoryTemplateUpdated>(OnTemplateUpdated);
    }

    private void OnTemplateUpdated(Entity<BorgChassisComponent> ent, ref InventoryTemplateUpdated args)
    {
        if (TryComp<InventoryComponent>(ent, out var inventory))
            _clothing.InitClothing(ent, inventory);
    }
}
