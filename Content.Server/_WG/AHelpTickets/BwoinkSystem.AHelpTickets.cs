using System.Threading.Tasks;
using Content.Server._WG.AHelpTickets;
using Content.Shared._WG.AHelpTickets;
using Content.Shared._WG.EventStaff;
using Content.Shared.Administration;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server.Administration.Systems;

/// <summary>The ahelp side of tickets: feeds every line to <see cref="AHelpTicketSystem"/> and announces closes.</summary>
public sealed partial class BwoinkSystem
{
    [Dependency] private AHelpTicketSystem _wgTickets = default!;

    /// <summary>Hands a line of an ahelp to the ticket system.</summary>
    private void WGTicketLine(BwoinkTextMessage message, NetUserId senderId, string senderName, bool fromWebhook)
    {
        var source = senderId == message.UserId
            ? AHelpLineSource.Player
            : fromWebhook
                ? AHelpLineSource.Discord
                : senderId == SystemUserId
                    ? AHelpLineSource.System
                    : AHelpLineSource.Staff;

        _wgTickets.OnLine(message.UserId, source, senderId, senderName, message.Text, message.AdminOnly);
    }

    /// <summary>
    /// Sends a line to the player's Discord ahelp thread. Awaited on the main thread: the player lookup reads the
    /// database, and the round id and character name aren't safe to read from another thread. Both are taken before
    /// the lookup, so they are the line's own even if the round ends meanwhile.
    /// </summary>
    private async Task WGRelayToThread(NetUserId user, string author, string text, bool adminOnly)
    {
        try
        {
            var round = _gameTicker.RoundId;
            var character = _minds.GetCharacterName(user);
            var closes = _discordChatLink.WGCloseCount(user);
            var lookup = await _playerLocator.LookupIdAsync(user);

            // The line's ticket closed during the lookup: with no thread yet, the one this line opens is archived as
            // that ticket; with one, it is a newer ticket's, and the line stays out of it (it is in the transcript).
            var late = _discordChatLink.WGClosedSince(user, closes, out var archiveAfter);
            if (late && archiveAfter == null)
                return;

            _discordChatLink.SendAhelpMessage(user, lookup?.Username ?? "Unknown", author, text, adminOnly, round, character);
            if (archiveAfter is { } closed)
                _discordChatLink.WGArchiveLateThread(user, closed.Number, closed.State);
        }
        catch (Exception e)
        {
            _sawmill.Error($"Relaying an ahelp line to Discord failed: {e}");
        }
    }

    /// <summary>Sends an ahelp line as if the staffer had typed it, with the usual permission and rate checks.</summary>
    public void WGSendAsStaff(ICommonSession staff, BwoinkTextMessage message)
    {
        OnBwoinkTextMessage(message, new EntitySessionEventArgs(staff));
    }

    /// <summary>Staff who receive ahelps of this category.</summary>
    public IList<INetChannel> WGTargetAdmins(AHelpCategory category)
    {
        return GetTargetAdmins(category);
    }

    /// <summary>Whether this staffer may act on the player's ahelp.</summary>
    public bool WGCanAnswer(ICommonSession staff, NetUserId channel)
    {
        var admin = _adminManager.GetAdminData(staff);
        return (admin?.HasFlag(AdminFlags.Adminhelp) ?? false) || CanEventStaffAnswer(admin, channel);
    }

    /// <summary>Sets whether the player's ahelp counts as answered, which mutes their follow-ups for staff.</summary>
    public void WGSetClaimed(NetUserId channel, bool claimed)
    {
        if (claimed)
            _claimedAHelps.Add(channel);
        else
            _claimedAHelps.Remove(channel);
    }

    /// <summary>Sends staff a line in the player's ahelp, optionally with a bwoink.</summary>
    public void WGStaffLine(NetUserId channel, string text, bool playSound)
    {
        var category = GetAHelpCategory(channel);
        var line = new BwoinkTextMessage(channel, SystemUserId, $"{CategoryTag(category)} {text}", playSound: playSound, category: category, wgSystem: true);
        foreach (var admin in GetTargetAdmins(category))
        {
            RaiseNetworkEvent(line, admin);
        }

        WgRecordHistory(channel, line, null);
    }

    /// <summary>Tells staff and the player that the player's ticket was closed, and clears the answered mark.</summary>
    public void WGAnnounceClosed(NetUserId channel, string staffName, AHelpTicketState state, int number)
    {
        _claimedAHelps.Remove(channel);

        var category = GetAHelpCategory(channel);
        // A player closing their own ticket reads differently from staff closing it.
        var staffText = Loc.GetString(state == AHelpTicketState.ClosedByPlayer ? "wg-ahelp-ticket-closed-by-player-staff" : "wg-ahelp-ticket-closed-staff",
            ("staff", FormattedMessage.EscapeText(staffName)),
            ("number", number),
            ("state", Loc.GetString($"wg-ahelp-tickets-state-{state}")));
        var staffMsg = new BwoinkTextMessage(channel, SystemUserId, $"{CategoryTag(category)} {staffText}", playSound: false, category: category, wgSystem: true);
        var admins = GetTargetAdmins(category);
        foreach (var admin in admins)
        {
            RaiseNetworkEvent(staffMsg, admin);
        }

        var playerText = Loc.GetString(state switch
        {
            AHelpTicketState.Rejected => "wg-ahelp-ticket-closed-player-rejected",
            AHelpTicketState.IcIssue => "wg-ahelp-ticket-closed-player-ic",
            AHelpTicketState.ClosedByPlayer => "wg-ahelp-ticket-closed-player-self",
            _ => "wg-bwoink-resolved-player",
        });
        var playerMsg = new BwoinkTextMessage(channel, SystemUserId, playerText, playSound: false, wgSystem: true);
        if (_playerManager.TryGetSessionById(channel, out var player) && !admins.Contains(player.Channel))
            RaiseNetworkEvent(playerMsg, player.Channel);

        WgRecordHistory(channel, staffMsg, playerMsg);
        _sawmill.Info($"{staffName} closed ticket #{number} of {channel} as {state}");
    }

    /// <summary>
    /// Sends a staffer this round's ahelp lines again. A ticket panel asks when it is built: the push on connect or
    /// readmin can reach the client before it knows it is staff, and then lands in a window that is thrown away.
    /// </summary>
    public void WGResendStaffHistory(ICommonSession staff)
    {
        if (_adminManager.GetAdminData(staff) == null)
            return;

        _wgStaffReplayed.Remove(staff.UserId);
        WgReplayStaffHistory(staff);
    }

    /// <summary>Posts a guidebook page link in the player's ahelp, for staff and the player alike.</summary>
    public void WGShareGuide(ICommonSession staff, NetUserId channel, string guideId, string title)
    {
        WGShareLink(channel, Loc.GetString("wg-ahelp-guide-shared",
            ("staff", FormattedMessage.EscapeText(staff.Name)),
            ("title", FormattedMessage.EscapeText(title)),
            ("id", guideId)));
    }

    /// <summary>Posts a link to a setting in the player's ahelp, for staff and the player alike.</summary>
    public void WGShareSetting(ICommonSession staff, NetUserId channel, string setting)
    {
        WGShareLink(channel, Loc.GetString("wg-ahelp-setting-shared",
            ("staff", FormattedMessage.EscapeText(staff.Name)),
            ("key", setting)));
    }

    /// <summary>A notice with a link in it, which bwoinks the player.</summary>
    private void WGShareLink(NetUserId channel, string text)
    {
        var category = GetAHelpCategory(channel);
        var staffMsg = new BwoinkTextMessage(channel, SystemUserId, $"{CategoryTag(category)} {text}", playSound: false, category: category, wgSystem: true);
        var admins = GetTargetAdmins(category);
        foreach (var admin in admins)
        {
            RaiseNetworkEvent(staffMsg, admin);
        }

        var playerMsg = new BwoinkTextMessage(channel, SystemUserId, text, playSound: true, wgSystem: true);
        if (_playerManager.TryGetSessionById(channel, out var player) && !admins.Contains(player.Channel))
            RaiseNetworkEvent(playerMsg, player.Channel);

        WgRecordHistory(channel, staffMsg, playerMsg);
    }
}
