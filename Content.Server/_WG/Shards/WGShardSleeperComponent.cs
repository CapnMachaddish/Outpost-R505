using Robust.Shared.Network;

namespace Content.Server._WG.Shards;

/// <summary>Says whose body this is, in the file of a zone and after it is loaded. Put on when a zone is saved.</summary>
[RegisterComponent, Access(typeof(WGShardSystem))]
public sealed partial class WGShardSleeperComponent : Component
{
    /// <summary>The player, or empty if they gave it up for another body.</summary>
    [DataField]
    public Guid User;

    /// <summary>The body's own number, which it keeps for good. Where one turns up twice, the older is a copy.</summary>
    [DataField]
    public Guid Body;

    /// <summary>Whether it is settled that this one is no copy. Never so in a file, and not before its zone is loaded.</summary>
    public bool Settled;
}

/// <summary>Raised on a body that has come back from disk, before time runs again, for what no file carries.</summary>
[ByRefEvent]
public readonly record struct WGShardBodyLoadedEvent;

/// <summary>Raised when a player is back in the body that was on disk with a zone.</summary>
[ByRefEvent]
public readonly record struct WGShardSleeperWokeEvent(NetUserId User, EntityUid Body);