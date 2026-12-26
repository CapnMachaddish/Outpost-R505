using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cyborgs;

/// <summary>On a cyborg sold with an AI ship, whose type the ship's AI picks.</summary>
[RegisterComponent]
[Access(typeof(WGShipCyborgSystem))]
public sealed partial class WGShipCyborgComponent : Component
{
    /// <summary>Modules the cyborg gets with any type that doesn't start with them, each in a slot of its own.</summary>
    [DataField]
    public List<EntProtoId> Modules = new();

    /// <summary>
    /// The modules the ship's price was raised for. The others a type starts with add nothing to what the ship sells for.
    /// Null if the price covers every type.
    /// </summary>
    [DataField]
    public List<EntProtoId>? Priced;
}
