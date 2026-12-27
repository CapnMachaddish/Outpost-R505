using System.Linq;
using Content.Server.Chat.Systems;
using Content.Shared.Chat;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._WG.GhostHide;

// What hidden players say, which their hiders' ghosts aren't sent.
public sealed partial class WGGhostHideSystem
{
    /// <summary>The channels a player's own words go out on. Staff, server and announcement channels are none of them.</summary>
    private const ChatChannel Spoken = ChatChannel.Local | ChatChannel.Whisper | ChatChannel.Emotes | ChatChannel.Visual | ChatChannel.LOOC | ChatChannel.OOC
        | ChatChannel.Dead | ChatChannel.CollectiveMind | ChatChannel.Subtle | ChatChannel.SubtleOOC;

    /// <summary>Who speaks through the radio, camera or telephone that is speaking now.</summary>
    private EntityUid? _relayed;

    /// <summary>
    /// Says whose words a device repeats until this is disposed, so that they are kept from the same ghosts as from their own mouth.
    /// </summary>
    public RelayScope Relay(EntityUid speaker)
    {
        var scope = new RelayScope(this, _relayed);
        _relayed = speaker;
        return scope;
    }

    /// <summary>Takes everybody out of a message's recipients who hid whoever says it.</summary>
    public void DropHiders(EntityUid source, Dictionary<ICommonSession, ChatSystem.ICChatRecipientData> recipients)
    {
        foreach (var viewer in _active.Keys)
        {
            if ((Hides(viewer, source) || _relayed is { } speaker && Hides(viewer, speaker)) && _player.TryGetSessionById(viewer, out var session))
                recipients.Remove(session);
        }
    }

    /// <summary>
    /// Everybody a chat message is not for, because they hid its author or its source. Null when there is nobody, as nearly always.
    /// Staff on duty are heard in OOC and dead chat, where they speak as staff.
    /// </summary>
    public HashSet<NetUserId>? HidersOf(ChatChannel channel, EntityUid source, NetUserId? author)
    {
        if (_active.Count == 0 || (channel & Spoken) == 0 || author == null && !source.Valid)
            return null;

        if ((channel & (ChatChannel.OOC | ChatChannel.Dead)) != 0 && author is { } speaker
            && _player.TryGetSessionById(speaker, out var session) && _admin.IsAdmin(session))
            return null;

        var hiders = _active.Keys.Where(viewer => author is { } user && Hides(viewer, user) || source.Valid && Hides(viewer, source)).ToHashSet();
        return hiders.Count > 0 ? hiders : null;
    }

    /// <summary>Ends a <see cref="Relay"/>.</summary>
    public readonly struct RelayScope(WGGhostHideSystem hides, EntityUid? before) : IDisposable
    {
        public void Dispose() => hides._relayed = before;
    }
}
