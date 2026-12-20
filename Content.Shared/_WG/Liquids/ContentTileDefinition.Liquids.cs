using Robust.Shared.Prototypes;

namespace Content.Shared.Maps;

/// <summary>Terrain supplies the unmodified water column without spawning a reservoir.</summary>
public sealed partial class ContentTileDefinition
{
    /// <summary>Standing depth in metres. Only open water has a permanent column.</summary>
    [DataField("wgWaterDepth")]
    public float WGWaterDepth { get; private set; }

    /// <summary>Matching bottom tile for automatic ocean maps. Other terrain forms island foundations.</summary>
    [DataField("wgSeabedTile")]
    public ProtoId<ContentTileDefinition>? WGSeabedTile { get; private set; }

    /// <summary>Local water depth above this seabed, in metres.</summary>
    [DataField("wgBedDepth")]
    public float WGBedDepth { get; private set; }

    /// <summary>Colour of the undisturbed surface.</summary>
    [DataField("wgWaterColor")]
    public Color WGWaterColor { get; private set; } = Color.FromHex("#1A3E55");

    /// <summary>Corresponding ice or open lake tile when the phase changes.</summary>
    [DataField("wgPhaseTile")]
    public ProtoId<ContentTileDefinition>? WGPhaseTile { get; private set; }

    /// <summary>Depth below the rim of a finite basin in millimetres.</summary>
    [DataField("wgBasinDepth")]
    public int WGBasinDepth { get; private set; }

    /// <summary>Includes the original Monolith water tile.</summary>
    public float WGLiquidDepth => ID == "FloorWater" ? 0.3f : WGWaterDepth;
}
