using Content.Shared.Store;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Bench;

/// <summary>Takes in seized drugs and smuggling crates left beside it, and pays the judge handing them in.</summary>
[RegisterComponent]
public sealed partial class WGEvidenceConsoleComponent : Component
{
    /// <summary>The smuggling crates it takes, besides anything that counts as a narcotic.</summary>
    [DataField(required: true)]
    public HashSet<EntProtoId> Crates = new();

    /// <summary>The currency of the exchange whose rates it pays at.</summary>
    [DataField]
    public ProtoId<CurrencyPrototype> Rate = "FederationMilitaryCredit";

    /// <summary>
    /// Thalers paid for each credit the exchange would give. Keep it low enough that no crate brings more here than it
    /// costs to buy or fetches when smuggled, or friends of a judge would sell to them.
    /// </summary>
    [DataField]
    public int CashEach = 500;

    /// <summary>How near, in metres, evidence has to lie.</summary>
    [DataField]
    public float Range = 1.5f;
}
