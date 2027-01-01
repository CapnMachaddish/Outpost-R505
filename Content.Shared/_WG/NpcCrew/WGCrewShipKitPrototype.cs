using Robust.Shared.Prototypes;

namespace Content.Shared._WG.NpcCrew;

/// <summary>
/// The kit every ship crewman starts with on top of his loadout: a belt, a bag on his back, a full jetpack in suit
/// storage and a small air tank in a pocket. Each piece only fills a slot his loadout left empty.
/// </summary>
[Prototype("wgCrewShipKit")]
public sealed partial class WGCrewShipKitPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField]
    public EntProtoId? Belt;

    /// <summary>Worn on the back. A weapon there moves to his hands first.</summary>
    [DataField]
    public EntProtoId? Bag;

    /// <summary>Worn in suit storage.</summary>
    [DataField]
    public EntProtoId? Jetpack;

    /// <summary>His air, in a pocket.</summary>
    [DataField]
    public EntProtoId? Tank;
}
