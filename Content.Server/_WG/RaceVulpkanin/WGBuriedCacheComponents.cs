using Robust.Shared.Network;

namespace Content.Server._WG.RaceVulpkanin;

/// <summary>An open hole dug for a cache, waiting to be filled and covered.</summary>
[RegisterComponent, Access(typeof(WGBuriedCacheSystem))]
public sealed partial class WGPawHoleComponent : Component
{
    /// <summary>Items the hole takes, whatever their size.</summary>
    [DataField]
    public int MaxItems = 6;

    /// <summary>The body that dug it.</summary>
    [ViewVariables]
    public EntityUid Digger;

    /// <summary>The player that dug it, who may cover it in any body. Null if nobody was playing the digger.</summary>
    [ViewVariables]
    public NetUserId? Player;
}

/// <summary>A covered cache. It is dug up by paws or a shovel, and what is in it is left on the ground.</summary>
[RegisterComponent, Access(typeof(WGBuriedCacheSystem))]
public sealed partial class WGBuriedCacheComponent : Component
{
    public const string ContainerId = "wg-buried-cache";

    /// <summary>How long a standard shovel takes to open it.</summary>
    [DataField]
    public TimeSpan ShovelDelay = TimeSpan.FromSeconds(6);

    [ViewVariables]
    public EntityUid Digger;
}
