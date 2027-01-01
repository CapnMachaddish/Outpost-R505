using Robust.Shared.Serialization;

namespace Content.Shared._WG.GhostEvents;

/// <summary>What sort of thing a live event is, for its icon and colour in the ghost menu.</summary>
[Serializable, NetSerializable]
public enum WGLiveEventKind : byte
{
    /// <summary>None of the others.</summary>
    Other,

    /// <summary>Ships or people fighting, or one boarding another.</summary>
    Fight,

    /// <summary>A ship or a machine coming apart: a crash, lost air, a reactor.</summary>
    Hazard,

    /// <summary>A bomb that is going to go off.</summary>
    Nuclear,

    /// <summary>Somebody's life at stake.</summary>
    Casualty,

    /// <summary>Something that doesn't belong in the world: an anomaly, a Scion, a rift.</summary>
    Uncanny,

    /// <summary>People together.</summary>
    Crowd,

    /// <summary>A ghost asking the others to come and see. Last, since players' settings keep the numbers.</summary>
    Ping,
}
