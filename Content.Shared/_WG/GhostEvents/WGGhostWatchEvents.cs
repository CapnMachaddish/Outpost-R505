using Robust.Shared.Configuration;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.GhostEvents;

/// <summary>What the auto-observer keeps on the player's client.</summary>
[CVarDefs]
public sealed class WGGhostWatchCVars
{
    /// <summary>The kinds of live event the auto-observer goes to: a bit for each <see cref="WGLiveEventKind"/>.</summary>
    public static readonly CVarDef<int> Categories =
        CVarDef.Create("wg.ghost_watch.categories", (1 << ((int) WGLiveEventKind.Ping + 1)) - 1, CVar.CLIENTONLY | CVar.ARCHIVE);
}

/// <summary>What became of a ping.</summary>
[Serializable, NetSerializable]
public enum WGGhostPingResult : byte
{
    Sent,

    /// <summary>This ghost pinged a moment ago.</summary>
    TooSoon,

    /// <summary>As many pings are up as there may be.</summary>
    TooMany,
    Muted,

    /// <summary>The target is gone, or not for every ghost to know of.</summary>
    NotAllowed,
}

/// <summary>
/// A ghost asks the others to come and see something: the target, or with none what it follows, or else the spot it floats at.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGGhostPingRequestEvent(NetEntity? target) : EntityEventArgs
{
    public NetEntity? Target = target;
}

[Serializable, NetSerializable]
public sealed class WGGhostPingResultEvent : EntityEventArgs
{
    public WGGhostPingResult Result;

    /// <summary>Seconds until this ghost may ping again.</summary>
    public float Wait;
}

/// <summary>One live event as the auto-observer weighs it.</summary>
[Serializable, NetSerializable]
public record struct WGGhostWatchRow
{
    /// <summary>The event's key, the same while it lives.</summary>
    public string Key;
    public NetEntity Entity;
    public string Title;
    public string? Detail;
    public WGLiveEventKind Kind;
    public WGLiveEventUrgency Urgency;
    public float Interest;
}

/// <summary>The auto-observer asks what is going on. Answered with <see cref="WGGhostWatchEventsEvent"/>.</summary>
[Serializable, NetSerializable]
public sealed class WGGhostWatchRequestEvent : EntityEventArgs;

[Serializable, NetSerializable]
public sealed class WGGhostWatchEventsEvent(List<WGGhostWatchRow> rows) : EntityEventArgs
{
    public List<WGGhostWatchRow> Rows = rows;
}
