namespace Content.Shared._WG.Xenonids.Hive;

/// <summary>Remembers who can readmit a banished xenonid.</summary>
[RegisterComponent]
public sealed partial class WGBanishedXenoComponent : Component
{
    [DataField] public EntityUid Hive;
}
