using Robust.Shared.Prototypes;

namespace Content.Server._WG.PunkGraffiti;

/// <summary>A punk's graffiti tag: places its spawner on map init unless holo graffiti is already up nearby.</summary>
[RegisterComponent]
public sealed partial class WGVandalGraffitiComponent : Component
{
    /// <summary>The random spawner placed when the spot is clear; anything it can spawn counts as graffiti.</summary>
    [DataField]
    public EntProtoId Spawner = "SpawnerHoloGraffitiRandom";

    /// <summary>How near existing graffiti stops a new tag, in metres.</summary>
    [DataField]
    public float Range = 2f;
}
