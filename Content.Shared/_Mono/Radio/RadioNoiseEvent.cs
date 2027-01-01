using Robust.Shared.Serialization;

namespace Content.Shared._Mono.Radio;

/// <summary>
/// Network event sent to play radio noise sounds.
/// </summary>
[Serializable, NetSerializable]
public sealed class RadioNoiseEvent : EntityEventArgs
{
    /// <summary>
    /// The headset that should play the radio noise.
    /// </summary>
    public NetEntity Entity { get; }

    /// <summary>
    /// The radio channel ID to determine which sound to play.
    /// </summary>
    public string ChannelId { get; }

    // WOLFGATE(ChatTabs) START: a speaker the player muted makes no noise
    /// <summary>
    /// The machine or service that sent the line by itself, as the chat message names it. Null for anyone else.
    /// </summary>
    public string? WgAnnouncer { get; }

    // public RadioNoiseEvent(NetEntity entity, string channelId)
    public RadioNoiseEvent(NetEntity entity, string channelId, string? wgAnnouncer = null)
    // WOLFGATE END
    {
        Entity = entity;
        ChannelId = channelId;
        WgAnnouncer = wgAnnouncer; // WOLFGATE(ChatTabs)
    }
}
