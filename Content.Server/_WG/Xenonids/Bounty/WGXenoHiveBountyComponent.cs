namespace Content.Server._WG.Xenonids.Bounty;

/// <summary>
/// A hive core a hunt contract can put a price on. It is worth <see cref="CoreWorth"/> plus the threat of every living
/// xeno a player has in its hive: a built core's hive members, or a wild core's brood. A wild core adds its level too
/// (<c>WGWildHiveSystem</c>).
/// </summary>
[RegisterComponent, Access(typeof(WGXenoHiveBountySystem))]
public sealed partial class WGXenoHiveBountyComponent : Component
{
    [DataField]
    public int CoreWorth = 2;
}
