using System.Linq;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.Chat.Managers;
using Content.Shared._WG.StaffMentions;
using Content.Shared.Chat;
using Content.Shared.Database;
using Robust.Server.Player;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._WG.StaffMentions;

/// <summary>
/// Staff pings: a staff member's "@username" in a chat message pings that player. While the message is sent, each
/// pinged player is handed their own copy, with the name highlighted and the ping sound; everyone else gets the
/// message as it was. In channels that show character names the pings are taken out of the text first, so a
/// username is never tied to a character.
/// </summary>
public sealed partial class WGStaffMentionSystem : EntitySystem
{
    /// <summary>The channels an in-character, LOOC or dead chat message reaches. A ping in them is taken out of the text.</summary>
    public const ChatChannel HiddenChannels = ChatChannel.Local | ChatChannel.Whisper | ChatChannel.Emotes
        | ChatChannel.Radio | ChatChannel.LOOC | ChatChannel.Dead | ChatChannel.CollectiveMind;

    /// <summary>The channels that show usernames, where a ping stays in the text.</summary>
    public const ChatChannel OpenChannels = ChatChannel.OOC | ChatChannel.AdminChat | ChatChannel.EventChat;

    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IPlayerManager _players = default!;

    /// <summary>The messages being sent, innermost last; null for one without pings, so it hides an outer one's.</summary>
    private readonly List<Scope?> _scopes = new();

    /// <summary>Whether a player may ping: staff with their admin rights on.</summary>
    public bool IsStaff(ICommonSession session)
    {
        return _admin.GetAdminData(session) != null;
    }

    /// <summary>
    /// Opens the pings of a message <paramref name="sender"/> is about to send, until the scope is disposed. When
    /// <paramref name="hide"/>, <paramref name="sent"/> is the text without them; it is empty when nothing else was
    /// written, and the sender is told why nothing went out. When <paramref name="routed"/>, the message may open with
    /// a routing prefix (";", ":k", ".k" or ">"), which is set aside while the pings are found and taken out. A
    /// message no player sent, such as a radio speaker relaying one, carries on the scope it is sent inside; a
    /// player's own message without pings hides it.
    /// </summary>
    public WGStaffMentionScope Begin(ICommonSession? sender, string message, bool hide, out string sent, bool routed = false)
    {
        sent = message;
        var depth = _scopes.Count;
        _scopes.Add(sender == null ? (depth > 0 ? _scopes[^1] : null) : Open(sender, message, hide, routed, ref sent));
        return new WGStaffMentionScope(this, depth);
    }

    private Scope? Open(ICommonSession sender, string message, bool hide, bool routed, ref string sent)
    {
        if (!message.Contains(WGStaffMentionText.Sign) || !IsStaff(sender))
            return null;

        // ":v@ada" pings: the radio key isn't part of a word the "@" sits in.
        var prefix = routed ? RoutingPrefix(message) : string.Empty;
        var body = message[prefix.Length..];
        var mentions = WGStaffMentionText.Find(body, _players.Sessions.Select(s => s.Name));
        if (mentions.Count == 0)
            return null;

        var targets = new Dictionary<NetUserId, string>();
        foreach (var mention in mentions)
        {
            if (_players.TryGetSessionByUsername(mention.Name, out var target))
                targets.TryAdd(target.UserId, target.Name);
        }

        if (targets.Count == 0)
            return null;

        var pinged = string.Join(" ", targets.Values.Select(name => string.Concat("@", name)));
        if (hide)
        {
            var said = WGStaffMentionText.Strip(body, mentions);
            if (string.IsNullOrWhiteSpace(said))
            {
                sent = string.Empty;
                _chat.DispatchServerMessage(sender, Loc.GetString("wg-staff-mention-empty"), suppressLog: true);
                return null;
            }

            sent = prefix.Length == 0 ? said : string.Concat(prefix, " ", said);
        }

        _adminLog.Add(LogType.Chat, LogImpact.Low, $"{sender:Player} pinged {pinged}: {message}");
        return new Scope(sender.UserId, targets, pinged, hide);
    }

    /// <summary>
    /// The routing prefix an in-character message opens with, leading spaces and all: ";" for the radio, ":k" or ".k"
    /// for a radio channel, ">" for local speech. Empty when there is none.
    /// </summary>
    private static string RoutingPrefix(string text)
    {
        var start = 0;
        while (start < text.Length && char.IsWhiteSpace(text[start]))
            start++;

        if (start >= text.Length)
            return string.Empty;

        if (text[start] is SharedChatSystem.RadioCommonPrefix or SharedChatSystem.LocalPrefix)
            return text[..(start + 1)];

        if (text[start] is SharedChatSystem.RadioChannelPrefix or SharedChatSystem.RadioChannelAltPrefix && start + 1 < text.Length)
            return text[..(start + 2)];

        return string.Empty;
    }

    /// <summary>Closes the scopes opened at and after <paramref name="depth"/>.</summary>
    internal void End(int depth)
    {
        if (depth < _scopes.Count)
            _scopes.RemoveRange(depth, _scopes.Count - depth);
    }

    /// <summary>Whether a message in <paramref name="channel"/> sent now may have a copy of its own for someone.</summary>
    public bool Active(ChatChannel channel)
    {
        return Current(channel) != null;
    }

    /// <summary>
    /// The copy of <paramref name="msg"/> for <paramref name="recipient"/>: their own when they were pinged, the
    /// sender's own where the pings were taken out, and otherwise the message itself.
    /// </summary>
    public ChatMessage ForRecipient(ChatMessage msg, NetUserId recipient)
    {
        if (Current(msg.Channel) is not { } scope)
            return msg;

        if (scope.Targets.TryGetValue(recipient, out var name))
        {
            var wrapped = msg.WrappedMessage;
            var found = false;
            if (!scope.Hidden)
                wrapped = WGStaffMentionText.Mark(wrapped, name, WGStaffMentions.Open(WGStaffMentions.ServerColor), WGStaffMentions.Close, out found);

            if (!found)
                wrapped = string.Concat(WGStaffMentions.Open(WGStaffMentions.ServerColor), "@", name, WGStaffMentions.Close, " ", wrapped);

            return Copy(msg, wrapped, WGStaffMentions.PingSound, WGStaffMentions.PingVolume);
        }

        // The sender sees whom they pinged on a line that no longer names them.
        if (scope.Hidden && recipient == scope.Sender)
        {
            var wrapped = string.Concat("[color=", WGStaffMentions.SentColor, "][italic]", scope.Pinged, "[/italic][/color] ", msg.WrappedMessage);
            return Copy(msg, wrapped, msg.AudioPath, msg.AudioVolume);
        }

        return msg;
    }

    private Scope? Current(ChatChannel channel)
    {
        if (_scopes.Count == 0 || _scopes[^1] is not { } scope)
            return null;

        return (channel & (scope.Hidden ? HiddenChannels : OpenChannels)) != 0 ? scope : null;
    }

    private static ChatMessage Copy(ChatMessage msg, string wrapped, string? audioPath, float audioVolume)
    {
        return new ChatMessage(msg.Channel, msg.Message, wrapped, msg.SenderEntity, msg.SenderKey, msg.HideChat,
            msg.MessageColorOverride, audioPath, audioVolume)
        {
            WgRadioChannel = msg.WgRadioChannel,
            WgAnnouncer = msg.WgAnnouncer,
            WgPortrait = msg.WgPortrait,
        };
    }

    private sealed record Scope(NetUserId Sender, Dictionary<NetUserId, string> Targets, string Pinged, bool Hidden);
}

/// <summary>Keeps a message's pings open while it is sent; disposing it closes them.</summary>
public readonly struct WGStaffMentionScope : IDisposable
{
    private readonly WGStaffMentionSystem? _system;
    private readonly int _depth;

    public WGStaffMentionScope(WGStaffMentionSystem? system, int depth)
    {
        _system = system;
        _depth = depth;
    }

    public void Dispose()
    {
        _system?.End(_depth);
    }
}
