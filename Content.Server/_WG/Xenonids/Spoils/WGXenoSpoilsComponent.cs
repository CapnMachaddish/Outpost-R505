using Robust.Shared.Prototypes;

namespace Content.Server._WG.Xenonids.Spoils;

/// <summary>
/// What a dead xeno is worth: butchered with a knife for chitin, or dissected with a scalpel for its heart, which a
/// research server takes as points. One or the other: dissecting it leaves nothing to butcher, and butchering it
/// leaves no body. Both go by the caste's tier unless set here, as does what a played xeno adds to a bounty on its hive.
/// </summary>
[RegisterComponent, Access(typeof(WGXenoSpoilsSystem))]
public sealed partial class WGXenoSpoilsComponent : Component
{
    /// <summary>Chitin by tier; a tier past the list's end gets its last entry.</summary>
    [DataField]
    public List<int> ChitinByTier = new() { 0, 2, 4, 6 };

    /// <summary>Chitin whatever the tier, as for a queen.</summary>
    [DataField]
    public int? Chitin;

    [DataField]
    public EntProtoId ChitinEntity = "WGXenoChitinChunk";

    /// <summary>Butchered besides the chitin.</summary>
    [DataField]
    public List<EntProtoId> Extra = new();

    /// <summary>The heart a dissection takes out, by tier; a tier missing here has none.</summary>
    [DataField]
    public Dictionary<int, EntProtoId> SpecimenByTier = new()
    {
        [1] = "WGXenoHeartSpecimenT1",
        [2] = "WGXenoHeartSpecimenT2",
        [3] = "WGXenoHeartSpecimenT3",
    };

    /// <summary>The heart whatever the tier, as for a queen.</summary>
    [DataField]
    public EntProtoId? Specimen;

    /// <summary>What it adds to a bounty on its hive while a player has it, by tier; a tier past the list's end gets its last entry.</summary>
    [DataField]
    public List<int> ThreatByTier = new() { 1, 3, 4, 5 };

    /// <summary>Threat whatever the tier, as for a queen.</summary>
    [DataField]
    public int? Threat;

    [DataField]
    public TimeSpan DissectTime = TimeSpan.FromSeconds(10);

    [DataField]
    public float ButcherDelay = 8f;

    /// <summary>Recorded at death so transporting or storing the body cannot increase its yield.</summary>
    [DataField]
    public bool Immature;

    /// <summary>Whether its heart is already out.</summary>
    [ViewVariables]
    public bool Dissected;
}
