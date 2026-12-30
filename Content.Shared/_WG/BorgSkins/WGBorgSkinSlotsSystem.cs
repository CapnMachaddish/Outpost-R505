using Content.Shared.Inventory;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.BorgSkins;

/// <summary>Moves a cyborg's worn slots to where its skin wants them, over the place its borg type gave them.</summary>
public sealed partial class WGBorgSkinSlotsSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IPrototypeManager _prototype = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BorgSwitchableTypeComponent, WGBorgSubtypeSelectedEvent>(OnSubtypeSelected);
    }

    private void OnSubtypeSelected(Entity<BorgSwitchableTypeComponent> ent, ref WGBorgSubtypeSelectedEvent args)
    {
        // The server has just set the type's template; the skin's goes over it, and the client is sent the result.
        if (_net.IsClient
            || !_prototype.TryIndex<WGBorgSkinPrototype>(args.Subtype.Id, out var skin)
            || skin.InventoryTemplate is not { } template
            || !TryComp<InventoryComponent>(ent, out var inventory))
            return;

        _inventory.SetTemplateId((ent.Owner, inventory), template);
    }
}
