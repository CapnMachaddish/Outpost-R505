using System.Linq;
using Content.Server._WG.AHelpTickets;
using Content.Shared._WG.EventStaff;
using Robust.Shared.Network;
using Robust.Shared.Utility;

namespace Content.Server.Administration.Systems;

public sealed partial class BwoinkSystem
{
    /// <summary>
    /// Puts text into a player's ahelp as if they had written it, under a category: a Mentor Help ticket that went
    /// to staff.
    /// </summary>
    public void SendFromMentorHelp(NetUserId player, string playerName, INetChannel? channel, string text, AHelpCategory category)
    {
        WGMentorHelpCategory(player, category);
        var message = new BwoinkTextMessage(player, player, text, category: category);
        OnBwoinkInternal(message, player, null, playerName, channel, false, true, false);

        // Marked so staff can't send it straight back to Mentor Help, where it would only time out again.
        if (_wgHistory.TryGetValue(player, out var lines) && lines.Count > 0)
            _wgFromMentorHelp.Add(lines[^1].Staff);
    }

    /// <summary>Ahelp lines Mentor Help put in a player's name (a fallback), which a hand-off back must skip.</summary>
    private readonly HashSet<BwoinkTextMessage> _wgFromMentorHelp = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// The category a Mentor Help hand-off goes under. An open ahelp ticket keeps its own, and its claim; with none
    /// open, the one given, which the ticket it opens takes.
    /// </summary>
    private AHelpCategory WGMentorHelpCategory(NetUserId player, AHelpCategory category)
    {
        if (_wgTickets.GetOpenTicket(player) != null)
            return GetAHelpCategory(player);

        _ahelpCategories[player] = category;
        _claimedAHelps.Remove(player);
        return category;
    }

    /// <summary>
    /// Puts a Mentor Help ticket into a player's ahelp under a ticket tag: staff get the conversation with a sound,
    /// the player a short line. It joins the player's open ahelp ticket or opens one, and is stored, kept in the
    /// round's history and copied to Discord like any ticket line.
    /// </summary>
    public void RelayMentorTicket(NetUserId player, AHelpCategory category, string tag, string text, string playerText)
    {
        category = WGMentorHelpCategory(player, category);

        var staffText = $"{CategoryTag(category)} {FormattedMessage.EscapeText(tag)} {FormattedMessage.EscapeText(text)}";
        var staffMsg = new BwoinkTextMessage(player, SystemUserId, staffText, playSound: true, category: category);
        var playerMsg = new BwoinkTextMessage(player, SystemUserId, playerText, playSound: true, wgSystem: true);
        WgRecordHistory(player, staffMsg, playerMsg);
        LogBwoink(staffMsg);
        _wgTickets.WGMentorHelpLine(player, tag, $"{tag} {text}");

        var admins = GetTargetAdmins(category);
        foreach (var channel in admins)
        {
            RaiseNetworkEvent(staffMsg, channel);
        }

        if (_playerManager.TryGetSessionById(player, out var session) && !admins.Contains(session.Channel))
            RaiseNetworkEvent(playerMsg, session.Channel);

        _ = WGRelayToThread(player, tag, $"{CategoryTag(category)} {text}", false);

        if (_webhookUrl == string.Empty)
            return;

        var queue = _messageQueues.GetOrNew(player);
        var messageParams = new AHelpMessageParams(
            tag,
            FormattedMessage.EscapeText($"{CategoryTag(category)} {text}"),
            true,
            _gameTicker.RoundDuration().ToString("hh\\:mm\\:ss"),
            _gameTicker.RunLevel,
            playedSound: true,
            noReceivers: GetNonAfkAdmins().Count == 0);
        queue.Enqueue(GenerateAHelpMessage(messageParams));
    }

    /// <summary>
    /// A system notice in a player's ahelp: one text for staff, another (or none) for the player. Stored with their
    /// open ticket and copied to its Discord thread, staff-only when the player gets no text.
    /// </summary>
    public void PostAHelpNote(NetUserId player, string staffText, string? playerText)
    {
        var category = GetAHelpCategory(player);
        var staffMsg = new BwoinkTextMessage(player, SystemUserId, $"{CategoryTag(category)} {staffText}", playSound: false, category: category, wgSystem: true);
        var admins = GetTargetAdmins(category);
        foreach (var channel in admins)
        {
            RaiseNetworkEvent(staffMsg, channel);
        }

        BwoinkTextMessage? playerMsg = null;
        if (playerText != null)
        {
            playerMsg = new BwoinkTextMessage(player, SystemUserId, playerText, playSound: false, wgSystem: true);
            if (_playerManager.TryGetSessionById(player, out var session) && !admins.Contains(session.Channel))
                RaiseNetworkEvent(playerMsg, session.Channel);
        }

        WgRecordHistory(player, staffMsg, playerMsg);

        // A system line joins an open ticket only; with none open there is nothing to note it in.
        var author = Loc.GetString("wg-mhelp-window-title");
        _wgTickets.OnLine(player, AHelpLineSource.System, SystemUserId, author, staffText, playerText == null);
        if (_wgTickets.GetOpenTicket(player) != null)
            _ = WGRelayToThread(player, author, $"{CategoryTag(category)} {staffText}", playerText == null);
    }

    /// <summary>
    /// The text of the latest line a player wrote in their open ahelp, or null. Lines from before the ahelp was last
    /// resolved don't count, nor do questions Mentor Help forwarded on its own.
    /// </summary>
    public string? LastPlayerAHelpText(NetUserId player)
    {
        if (!_wgHistory.TryGetValue(player, out var lines))
            return null;

        _wgResolvedLine.TryGetValue(player, out var resolved);
        BwoinkTextMessage? last = null;
        for (var i = lines.Count - 1; i >= 0; i--)
        {
            var staff = lines[i].Staff;
            if (resolved != null && ReferenceEquals(staff, resolved))
                break;

            if (staff.TrueSender == player && !_wgFromMentorHelp.Contains(staff))
            {
                last = staff;
                break;
            }
        }

        if (last == null)
            return null;

        // Staff lines read "(TAG) name: text"; the text is everything after the first ": ".
        var plain = FormattedMessage.RemoveMarkupPermissive(last.Text);
        var split = plain.IndexOf(": ", StringComparison.Ordinal);
        return split < 0 ? plain.Trim() : plain[(split + 2)..].Trim();
    }
}
