using Robust.Shared.Serialization;

namespace Content.Shared._WG.Subtle;

/// <summary>Who a Subtler reaches.</summary>
[Serializable, NetSerializable]
public enum WGSubtlerReach : byte
{
    /// <summary>Everyone alive on the eight tiles around the sender.</summary>
    Near,

    /// <summary>Everyone alive on the sender's own tile.</summary>
    SameTile,

    /// <summary>One person the sender can see.</summary>
    Person,
}

/// <summary>A person a Subtler can be sent to, under the name the sender sees, made unique in the list.</summary>
[Serializable, NetSerializable]
public readonly record struct WGSubtleTarget(NetEntity Entity, string Name);

/// <summary>Server to client: the Subtle verb was used, so open the Subtle composer.</summary>
[Serializable, NetSerializable]
public sealed class WGSubtleOpenComposerEvent : EntityEventArgs;

/// <summary>Client to server: asks who the sender's body could send a Subtler to right now.</summary>
[Serializable, NetSerializable]
public sealed class WGSubtleTargetsRequestEvent : EntityEventArgs;

/// <summary>Server to client: the people in view a Subtler can name.</summary>
[Serializable, NetSerializable]
public sealed class WGSubtleTargetsEvent(List<WGSubtleTarget> targets) : EntityEventArgs
{
    public readonly List<WGSubtleTarget> Targets = targets;
}
