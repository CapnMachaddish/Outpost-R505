using System.Linq;
using System.Numerics;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._Mono.Radar;

[Serializable, NetSerializable]
public enum RadarBlipShape
{
    Circle,
    Square,
    GridAlignedBox,
    Triangle,
    Star,
    Diamond,
    Hexagon,
    Arrow,
    Ring,
    WGPyramid, // WOLFGATE(Pyramid): the Pyramid's own signature, drawn by ShuttleNavControl.Pyramid.cs
    WGRift // WOLFGATE(Rests): a rift's own signature, drawn by ShuttleNavControl.Rift.cs
}

[Serializable, NetSerializable]
public sealed class GiveBlipsEvent : EntityEventArgs
{
    /// <summary>
    /// Palette of blip configs, basically an int->config map.
    /// </summary>
    public readonly List<BlipConfig> ConfigPalette;

    /// <summary>
    /// Blips are now (position, velocity, scale, color, shape).
    /// </summary>
    public readonly List<BlipNetData> Blips;

    /// <summary>
    /// Vectors for missile stuff like arcs, current target, etc
    /// </summary>
    public readonly List<MissileVectorNetData> Missiles;

    /// <summary>
    /// Hitscan lines to display on the radar as (start position, end position, thickness, color).
    /// </summary>
    public readonly List<HitscanNetData> HitscanLines;

    // WOLFGATE(Performance) START: blips bolted to a grid are sent only when what the radar sees of that grid changes
    /// <summary>Whether the client drops every bolted blip it holds before taking these.</summary>
    public bool WGFresh;

    /// <summary>Grids whose bolted blips the client drops: they changed, or none of them is seen any more.</summary>
    public List<NetEntity> WGDropped = new();

    /// <summary>The bolted blips of each grid that changed, sharing <see cref="ConfigPalette"/>. Their position names the grid.</summary>
    public List<BlipNetData> WGBolted = new();
    // WOLFGATE END

    public GiveBlipsEvent(
        List<BlipConfig> configPalette,
        List<BlipNetData> blips,
        List<MissileVectorNetData> missiles,
        List<HitscanNetData> hitscans)
    {
        ConfigPalette = configPalette;
        Blips = blips;
        Missiles = missiles;
        HitscanLines = hitscans;
    }
}

[Serializable, NetSerializable]
public sealed class RequestBlipsEvent : EntityEventArgs
{
    public NetEntity Radar;
    public bool WGFresh = true; // WOLFGATE(Performance): whether the client holds no bolted blips and needs all of them
    public RequestBlipsEvent(NetEntity radar)
    {
        Radar = radar;
    }
}

[Serializable, NetSerializable]
public sealed class BlipRemovalEvent : EntityEventArgs
{
    public NetEntity NetBlipUid { get; set; }

    public BlipRemovalEvent(NetEntity netBlipUid)
    {
        NetBlipUid = netBlipUid;
    }
}

[Serializable, NetSerializable]
public record struct BlipNetData
(
    NetEntity Uid,
    NetCoordinates Position,
    Vector2 Vel,
    Angle Rotation,
    ushort ConfigIndex,
    ushort? OnGridConfigIndex
);

[Serializable, NetSerializable]
public record struct MissileVectorNetData
(
    NetEntity Uid,
    float Range,
    Angle ScanArc
);

[Serializable, NetSerializable]
public record struct HitscanNetData(Vector2 Start, Vector2 End, float Thickness, Color Color);

[Serializable, NetSerializable, DataDefinition]
public partial record struct BlipConfig
{
    [DataField]
    public Box2 Bounds = new Box2(-0.5f, -0.5f, 0.5f, 0.5f);

    [DataField]
    public Color Color = Color.OrangeRed;

    [DataField]
    public RadarBlipShape Shape = RadarBlipShape.Circle;

    [DataField]
    public bool RespectZoom = false;

    [DataField]
    public bool Rotate = false;

    public BlipConfig() { }
}
