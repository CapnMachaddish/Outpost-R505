namespace Content.Server._WG.Shards;

/// <summary>On a body somebody lives in: the last zone it was in, for when it gets to the next by way of somewhere else.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGShardSystem))]
public sealed partial class WGShardTravellerComponent : Component
{
    [ViewVariables]
    public Guid? Last;
}

/// <summary>Raised on somebody who has gone to another zone, and on everything. From is null if they came from no zone.</summary>
[ByRefEvent]
public readonly record struct WGShardCrossedEvent(EntityUid Who, WGShard? From, WGShard To);

/// <summary>Raised before a zone is woken because one of its sleepers is back on the server.</summary>
[ByRefEvent]
public record struct WGShardReturnAttemptEvent(WGShard Shard)
{
    /// <summary>Set to have them wait. It is asked again every tick.</summary>
    public bool NotYet;
}