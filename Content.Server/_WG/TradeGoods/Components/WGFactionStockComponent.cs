using Content.Shared.Materials;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.TradeGoods.Components;

/// <summary>
/// The materials a faction kept from sales at its station, on the station entity. They are only numbers: nothing turns
/// them into sheets, and only ship voucher recipes draw on them.
/// </summary>
[RegisterComponent]
public sealed partial class WGFactionStockComponent : Component
{
    [ViewVariables]
    public Dictionary<ProtoId<MaterialPrototype>, int> Materials = new();
}
