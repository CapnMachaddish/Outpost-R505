using Robust.Shared.Prototypes;

namespace Content.Server._WG.Xenonids.Wild;

/// <summary>On a cavern map: keeps wild hives growing beside its mouths, and grows a new one a while after one is destroyed.</summary>
[RegisterComponent, Access(typeof(WGWildHiveDirectorSystem))]
public sealed partial class WGWildHiveRangeComponent : Component
{
    [DataField]
    public EntProtoId Core = "WGHiveCoreXenoWild";

    /// <summary>Put on the lip of the mouth a hive grows by.</summary>
    [DataField]
    public EntProtoId Marker = "WGHiveMarkerPylon";

    [DataField]
    public int MaxHives = 2;

    /// <summary>How long a destroyed hive takes to grow back somewhere, rolled between the two.</summary>
    [DataField]
    public TimeSpan RegrowMin = TimeSpan.FromMinutes(30);

    [DataField]
    public TimeSpan RegrowMax = TimeSpan.FromMinutes(45);

    /// <summary>Steps on foot from a mouth's landing to its hive's core.</summary>
    [DataField]
    public int MinWalk = 12;

    [DataField]
    public int MaxWalk = 30;

    [ViewVariables]
    public List<EntityUid> Hives = new();

    /// <summary>When each free hive slot may grow its hive.</summary>
    [ViewVariables]
    public List<TimeSpan> Pending = new();

    [ViewVariables]
    public bool Started;
}
