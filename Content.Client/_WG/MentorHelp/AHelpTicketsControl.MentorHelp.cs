using Content.Client._WG.MentorHelp;
using Content.Client._WG.Mentors;
using Content.Shared._WG.MentorHelp;
using Robust.Shared.Network;

namespace Content.Client._WG.AHelpTickets;

/// <summary>Mentor Help on the staff ticket panel: Convert to MH, MH Queue, and the mentor and open-question marks.</summary>
public sealed partial class AHelpTicketsControl
{
    private WGClientMentorSystem? _wgMentors;
    private WGClientMentorHelpSystem? _wgMentorHelp;

    /// <summary>Players with an open Mentor Help question, as the rows show them.</summary>
    private readonly HashSet<NetUserId> _wgAskers = new();

    /// <summary>Wires the Mentor Help buttons and redraws the marks when mentors or questions change.</summary>
    private void WgInitMentorHelp()
    {
        _entities.EntitySysManager.TryGetEntitySystem(out _wgMentors);
        _entities.EntitySysManager.TryGetEntitySystem(out _wgMentorHelp);

        MentorHelpButton.OnPressed += _ => UserInterfaceManager.GetUIController<MentorHelpUIController>().Open();
        SendToMentorHelpButton.OnPressed += _ =>
        {
            if (SelectedPlayer is { } player)
                _wgMentorHelp?.SendFromAHelp(player);
        };

        if (_wgMentors != null)
            _wgMentors.RosterChanged += WgRefreshMarks;
        if (_wgMentorHelp != null)
            _wgMentorHelp.Changed += WgQuestionsChanged;

        WgCollectAskers();
    }

    private void WgDisposeMentorHelp()
    {
        if (_wgMentors != null)
            _wgMentors.RosterChanged -= WgRefreshMarks;
        if (_wgMentorHelp != null)
            _wgMentorHelp.Changed -= WgQuestionsChanged;
    }

    /// <summary>Mentor Help changes often (typing, replies); the panel is redrawn only when who has a question open did.</summary>
    private void WgQuestionsChanged()
    {
        if (WgCollectAskers())
            WgRefreshMarks();
    }

    /// <summary>Gathers who has an open question; true when that changed.</summary>
    private bool WgCollectAskers()
    {
        var askers = new HashSet<NetUserId>();
        if (_wgMentorHelp != null)
        {
            foreach (var ticket in _wgMentorHelp.Tickets.Values)
            {
                if (ticket.Status != MentorTicketStatus.Closed && ticket.AskerId is { } asker)
                    askers.Add(asker);
            }
        }

        if (askers.SetEquals(_wgAskers))
            return false;

        _wgAskers.Clear();
        _wgAskers.UnionWith(askers);
        return true;
    }

    private void WgRefreshMarks()
    {
        Repopulate();
        UpdateCard();
    }

    /// <summary>The marks before a player's name in a row: the mentor badge, then ? for an open question.</summary>
    private string WgMentorMarks(NetUserId player)
    {
        var badge = _wgMentors?.Mentors.Contains(player) == true ? $"{Loc.GetString("wg-mhelp-ahelp-mark-mentor")} " : string.Empty;
        return _wgAskers.Contains(player) ? $"{badge}{Loc.GetString("wg-mhelp-ahelp-mark-question")} " : badge;
    }

    /// <summary>The same marks in words, for a row's tooltip and the player card.</summary>
    private string WgMentorText(NetUserId player, string separator)
    {
        var parts = new List<string>();
        if (_wgMentors?.Mentors.Contains(player) == true)
            parts.Add(Loc.GetString("wg-mhelp-ahelp-badge"));
        if (_wgAskers.Contains(player))
            parts.Add(Loc.GetString("wg-mhelp-ahelp-open-ticket"));

        return string.Join(separator, parts);
    }

    /// <summary>A row's tooltip with the mentor marks spelled out under it.</summary>
    private string WgRowTooltip(string tooltip, NetUserId player)
    {
        var marks = WgMentorText(player, "\n");
        return marks.Length == 0 ? tooltip : $"{tooltip}\n{marks}";
    }
}
