using Robust.Shared.Serialization;

namespace Content.Shared._WG.Shards;

/// <summary>What a gate looks like.</summary>
[Serializable, NetSerializable]
public enum WGGateVisuals : byte
{
    State,
}

[Serializable, NetSerializable]
public enum WGGateState : byte
{
    /// <summary>Nobody is near, or it leads nowhere.</summary>
    Dark,

    /// <summary>What is behind it is being built.</summary>
    Stirring,

    Open,

    /// <summary>It leads off this server.</summary>
    Away,
}