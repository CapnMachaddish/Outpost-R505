using Robust.Shared.Serialization;

namespace Content.Shared._WG.GhostEvents;

/// <summary>How much a live event asks to be watched, for its place in the ghost menu.</summary>
[Serializable, NetSerializable]
public enum WGLiveEventUrgency : byte
{
    /// <summary>Something is going on.</summary>
    Quiet,

    /// <summary>Worth a look.</summary>
    Notable,

    /// <summary>Lives or ships at stake now.</summary>
    Urgent,
}
