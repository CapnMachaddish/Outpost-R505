using Content.Shared.Chat;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Radio;
using Robust.Shared.Player;

namespace Content.Shared._WG.ChatTabs;

/// <summary>What a radio line tells the listener's chat about itself, for tabs and muted speakers.</summary>
public static class WGRadioLines
{
    /// <summary>
    /// Names the channel a line came over, and its speaker if a machine or service sent it by itself. A line sent under a
    /// name that isn't the speaker's own never names one, so it gives no voice away.
    /// </summary>
    public static void Mark(IEntityManager entities, ChatMessage msg, RadioChannelPrototype channel, EntityUid speaker, string shownName)
    {
        msg.WgRadioChannel = channel.ID;
        if (shownName == entities.GetComponent<MetaDataComponent>(speaker).EntityName
            && !entities.HasComponent<MobStateComponent>(speaker)
            && !entities.HasComponent<ActorComponent>(speaker)
            && !(entities.TryGetComponent<MindContainerComponent>(speaker, out var mind) && mind.HasMind))
            msg.WgAnnouncer = shownName;
    }
}
