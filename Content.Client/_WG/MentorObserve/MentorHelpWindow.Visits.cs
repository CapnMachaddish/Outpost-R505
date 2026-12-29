using System.Linq;
using Content.Shared._WG.MentorHelp;
using Content.Shared._WG.MentorObserve;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._WG.MentorHelp;

/// <summary>
/// Watching and critters in the Mentor Help window: a section in the asker's column for the prompt and their controls,
/// and one in the responder's action column for watching, joining as a critter, or scanning them and going back.
/// </summary>
public sealed partial class MentorHelpWindow
{
    /// <summary>Ticket, kind, critter, and whether staff go without asking.</summary>
    public event Action<int, MentorVisitKind, string?, bool>? VisitRequested;
    public event Action<bool>? VisitAnswered;
    public event Action<bool>? VisitsEnded;
    public event Action? ReturnPressed;
    public event Action? ScanPressed;

    /// <summary>A mentor withdraws their request on the ticket before the asker answers.</summary>
    public event Action<int>? VisitCancelled;

    // The asker's side.
    private readonly BoxContainer _visitBox = Column();
    private readonly RichTextLabel _visitText = new();
    private readonly GridContainer _visitButtons = Grid(1);

    // The responder's side.
    private readonly BoxContainer _visitSection = Column();
    private readonly Label _visitWaiting = Line(sub: true);
    private readonly GridContainer _visitWatch = Grid(1);
    private readonly Label _critterLabel = Line(sub: true);
    private readonly OptionButton _critterPick = new() { HorizontalExpand = true };
    private readonly GridContainer _visitCritter = Grid(1);
    private readonly Label _visitStaffLabel = Line(sub: true);
    private readonly GridContainer _visitStaff = Grid(1);
    private string? _visitKey;

    private Control BuildVisitBox()
    {
        _visitBox.AddChild(Heading("wg-mentor-visit-section-asker"));
        _visitBox.AddChild(_visitText);
        _visitBox.AddChild(_visitButtons);
        return _visitBox;
    }

    private Control BuildVisitSection()
    {
        _visitSection.AddChild(Heading("wg-mentor-visit-section"));
        _visitSection.AddChild(_visitWaiting);
        _visitSection.AddChild(_visitWatch);
        _critterLabel.Text = Loc.GetString("wg-mentor-critter-pick");
        _critterLabel.ToolTip = _critterLabel.Text;
        _visitSection.AddChild(_critterLabel);
        _critterPick.ToolTip = Loc.GetString("wg-mentor-critter-pick");
        _critterPick.OnItemSelected += args => _critterPick.SelectId(args.Id);
        _visitSection.AddChild(_critterPick);
        _visitSection.AddChild(_visitCritter);
        // Staff's go-now buttons apart from the ones that ask, so they aren't pressed by mistake.
        _visitStaffLabel.Text = Loc.GetString("wg-mentor-visit-staff-label");
        _visitStaffLabel.ToolTip = Loc.GetString("wg-mentor-visit-staff-hint");
        _visitSection.AddChild(_visitStaffLabel);
        _visitSection.AddChild(_visitStaff);
        return _visitSection;
    }

    /// <summary>The asker's side: answer a prompt, see who is watching or with them and how, end it.</summary>
    private void UpdateVisitBox(bool open)
    {
        var visits = _state.Visits;
        _visitButtons.RemoveAllChildren();
        _visitBox.Visible = open && (_state.VisitPrompt != null || visits.Watched || visits.CritterWithMe);
        if (!_visitBox.Visible)
            return;

        if (_state.VisitPrompt is { } prompt)
        {
            _visitText.SetMessage(FormattedMessage.FromUnformatted(prompt.Kind == MentorVisitKind.Critter
                ? Loc.GetString("wg-mentor-critter-prompt", ("animal", prompt.Animal))
                : Loc.GetString("wg-mentor-watch-prompt")));
            _visitButtons.AddChild(GridButton("wg-mentor-watch-allow", null, () => VisitAnswered?.Invoke(true)));
            _visitButtons.AddChild(GridButton("wg-mentor-watch-deny", null, () => VisitAnswered?.Invoke(false)));
            return;
        }

        var lines = new List<string>();
        if (visits.Watched)
            lines.Add(Loc.GetString(visits.WatchedByStaff ? "wg-mentor-watch-active-staff" : "wg-mentor-watch-active"));

        if (visits.CritterWithMe)
            lines.Add(Loc.GetString(visits.CritterByStaff ? "wg-mentor-critter-active-staff" : "wg-mentor-critter-active"));

        _visitText.SetMessage(FormattedMessage.FromUnformatted(string.Join("\n", lines)));
        if (visits.CritterRiding)
            _visitButtons.AddChild(GridButton("wg-mentor-critter-take-out", null, () => VisitsEnded?.Invoke(true)));

        var stop = visits.Watched && visits.CritterWithMe ? "wg-mentor-visit-stop-all"
            : visits.CritterWithMe ? "wg-mentor-critter-stop"
            : "wg-mentor-watch-stop";
        _visitButtons.AddChild(GridButton(stop, null, () => VisitsEnded?.Invoke(false)));
    }

    /// <summary>
    /// The mentor's side on the selected ticket: watch, join as a critter, withdraw a request, or go back. Staff can
    /// also go at once, without waiting for the asker. Rebuilt only when what it offers changes, so the critter pick
    /// stays put.
    /// </summary>
    private void FillVisitActions(MentorHelpTicketView ticket)
    {
        var visits = _state.Visits;
        var key = $"{ticket.Id}|{ticket.Mine}|{ticket.Status}|{ticket.ClaimedByMe}|{_state.Staff}|{visits.VisitingTicket}|{visits.VisitingAsGhost}|{visits.Pending.Contains(ticket.Id)}|{_state.ReturnKey}|{string.Join(",", _state.Critters.Select(c => c.Id))}";
        if (key == _visitKey)
            return;

        _visitKey = key;
        _visitWatch.RemoveAllChildren();
        _visitCritter.RemoveAllChildren();
        _visitStaff.RemoveAllChildren();
        _visitWaiting.Visible = false;
        _critterLabel.Visible = false;
        _critterPick.Visible = false;
        _visitStaffLabel.Visible = false;
        _visitSection.Visible = false;

        // The way back stays on the ticket being visited, even once it is no longer this mentor's to hold.
        if (visits.VisitingTicket == ticket.Id)
        {
            var back = GridButton(visits.VisitingAsGhost ? "wg-mentor-unbind" : "wg-mentor-action-return", null, () => ReturnPressed?.Invoke());
            if (_state.ReturnKey is { } bound)
                back.ToolTip = Loc.GetString("wg-mentor-return-key-tooltip", ("key", bound));

            _visitWatch.AddChild(back);
            _visitWatch.AddChild(GridButton("wg-mentor-visit-scan", "wg-mentor-visit-scan-tooltip", () => ScanPressed?.Invoke()));
            _visitSection.Visible = true;
            return;
        }

        if (ticket.Mine || ticket.Status == MentorTicketStatus.Closed || !ticket.ClaimedByMe && !_state.Staff)
            return;

        if (visits.VisitingTicket != null)
            return;

        var waiting = visits.Pending.Contains(ticket.Id);
        _visitSection.Visible = true;
        if (waiting)
        {
            // While the asker hasn't answered, the mentor can withdraw it; only staff's go-now buttons are offered besides.
            _visitWaiting.Text = Loc.GetString("wg-mentor-visit-waiting");
            _visitWaiting.ToolTip = _visitWaiting.Text;
            _visitWaiting.Visible = true;
            _visitWatch.AddChild(GridButton("wg-mentor-visit-cancel", null, () => VisitCancelled?.Invoke(ticket.Id)));
        }
        else
        {
            _visitWatch.AddChild(GridButton("wg-mentor-watch", null, () => VisitRequested?.Invoke(ticket.Id, MentorVisitKind.Watch, null, false)));
        }

        if (_state.Staff)
        {
            _visitStaffLabel.Visible = true;
            _visitStaff.AddChild(GridButton("wg-mentor-watch-force", null, () => VisitRequested?.Invoke(ticket.Id, MentorVisitKind.Watch, null, true)));
        }

        if (_state.Critters.Count == 0)
            return;

        var selected = _critterPick.SelectedId;
        _critterPick.Clear();
        for (var i = 0; i < _state.Critters.Count; i++)
        {
            // The names are lower case for use in sentences; a dropdown value takes a capital. The call to string.Concat is
            // spelled out: `char + string` compiles to a ReadOnlySpan<char> constructor the client sandbox refuses.
            var name = _state.Critters[i].Name;
            _critterPick.AddItem(name.Length > 0 ? string.Concat(char.ToUpperInvariant(name[0]).ToString(), name[1..]) : name, i);
        }

        _critterPick.SelectId(selected >= 0 && selected < _state.Critters.Count ? selected : 0);
        _critterLabel.Visible = true;
        _critterPick.Visible = true;
        if (!waiting)
            _visitCritter.AddChild(GridButton("wg-mentor-critter", null, () => RequestCritter(ticket.Id, false)));

        if (_state.Staff)
            _visitStaff.AddChild(GridButton("wg-mentor-critter-force", null, () => RequestCritter(ticket.Id, true)));
    }

    /// <summary>Asks to join as the picked critter, if the list still has it.</summary>
    private void RequestCritter(int ticket, bool force)
    {
        var index = _critterPick.SelectedId;
        if (index < 0 || index >= _state.Critters.Count)
            return;

        VisitRequested?.Invoke(ticket, MentorVisitKind.Critter, _state.Critters[index].Id, force);
    }
}
