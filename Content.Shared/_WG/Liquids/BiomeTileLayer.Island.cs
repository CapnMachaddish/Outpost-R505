using System.Numerics;
using Content.Shared.Maps;
using Robust.Shared.Prototypes;

namespace Content.Shared.Parallax.Biomes.Layers;

public sealed partial class BiomeTileLayer
{
    /// <summary>Optional landing island band, relative to this planet's actual centre.</summary>
    public Vector2 WGIslandCentre;

    /// <summary>Nominal radius of this band before shoreline variation.</summary>
    public float WGIslandRadius;

    /// <summary>Reuse the height field and island shape without mutating the shared surface prototype.</summary>
    public BiomeTileLayer WGAsSeabed(ProtoId<ContentTileDefinition> tile) => new()
    {
        Tile = tile,
        Noise = Noise,
        Invert = Invert,
        Threshold = Threshold,
        WGIslandCentre = WGIslandCentre,
        WGIslandRadius = WGIslandRadius,
    };

    /// <summary>Leave the landing circle clear and break up the shore outside it.</summary>
    public bool WGInsideIsland(Vector2i cell)
    {
        var offset = (Vector2) cell + new Vector2(0.5f) - WGIslandCentre;
        if (offset.LengthSquared() > (WGIslandRadius + 3f) * (WGIslandRadius + 3f))
            return false;
        var coast = 1.65f * MathF.Sin(offset.X * 0.19f + offset.Y * 0.08f) +
                    1.25f * MathF.Cos(offset.Y * 0.27f - offset.X * 0.06f);
        return offset.Length() <= WGIslandRadius + coast;
    }
}
