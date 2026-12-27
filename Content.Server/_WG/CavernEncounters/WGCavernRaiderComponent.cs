using Robust.Shared.Prototypes;

namespace Content.Server._WG.CavernEncounters;

/// <summary>
/// A tunnel raider: drops scrap and a little cash when he dies. He fights, and runs once badly hurt, as the numob
/// CavernRaiders family he is in.
/// </summary>
[RegisterComponent, Access(typeof(WGCavernRaiderSystem))]
public sealed partial class WGCavernRaiderComponent : Component
{
    /// <summary>What he drops when he dies.</summary>
    [DataField]
    public List<EntProtoId> Loot = new();

    /// <summary>The fewest thalers he drops.</summary>
    [DataField]
    public int CashMin = 20;

    /// <summary>The most thalers he drops.</summary>
    [DataField]
    public int CashMax = 120;

    /// <summary>Whether his drop has been made.</summary>
    [ViewVariables]
    public bool Dropped;
}
