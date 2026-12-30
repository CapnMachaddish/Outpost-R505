using Content.Shared._WG.Guidebook.Signals;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Guidebook.UI;

/// <summary>
/// The page footer's "Did this help?" row with its reasons, and the Report a problem and Copy link buttons. It only shows
/// state and raises events; the window decides what they do.
/// </summary>
public sealed class WGGuideSignalsFooter : BoxContainer
{
    private static readonly Color RuleColor = Color.FromHex("#3A3F4B");

    private readonly BoxContainer _ratingRow;
    private readonly BoxContainer _reasonRow;
    private readonly Button _yes;
    private readonly Button _no;
    private readonly Label _status;
    private readonly Button _copy;
    private readonly Label _copied;
    private (bool Helpful, string? Reason)? _vote;

    /// <summary>Raised when the player votes: helpful or not, and the reason when not.</summary>
    public event Action<bool, string?>? Voted;

    /// <summary>Raised by Report a problem.</summary>
    public event Action? ReportPressed;

    /// <summary>Raised by Copy link.</summary>
    public event Action? CopyPressed;

    public WGGuideSignalsFooter()
    {
        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;
        Margin = new Thickness(0, 6, 0, 0);

        AddChild(new PanelContainer
        {
            MinHeight = 1,
            HorizontalExpand = true,
            Margin = new Thickness(0, 6, 0, 6),
            PanelOverride = new StyleBoxFlat { BackgroundColor = RuleColor },
        });

        _ratingRow = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 6 };
        _ratingRow.AddChild(new Label { Text = Loc.GetString("wg-guidebook-signals-helpful"), StyleClasses = { "LabelKeyText" } });
        _yes = new Button { Text = Loc.GetString("wg-guidebook-signals-yes"), ToggleMode = true };
        _no = new Button { Text = Loc.GetString("wg-guidebook-signals-no"), ToggleMode = true };
        _status = new Label { FontColorOverride = Color.DarkGray, Margin = new Thickness(6, 0, 0, 0) };
        _ratingRow.AddChild(_yes);
        _ratingRow.AddChild(_no);
        _ratingRow.AddChild(_status);
        AddChild(_ratingRow);

        _reasonRow = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 6,
            Margin = new Thickness(0, 4, 0, 0),
            Visible = false,
        };
        _reasonRow.AddChild(new Label { Text = Loc.GetString("wg-guidebook-signals-reason-prompt") });
        foreach (var reason in WGGuideSignalRules.Reasons)
        {
            var chosen = reason;
            var button = new Button { Text = Loc.GetString($"wg-guidebook-signals-reason-{reason}") };
            button.OnPressed += _ =>
            {
                _reasonRow.Visible = false;
                Voted?.Invoke(false, chosen);
            };
            _reasonRow.AddChild(button);
        }

        AddChild(_reasonRow);

        var actions = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 6,
            Margin = new Thickness(0, 6, 0, 0),
        };
        var report = new Button { Text = Loc.GetString("wg-guidebook-signals-report") };
        report.OnPressed += _ => ReportPressed?.Invoke();
        _copy = new Button { Text = Loc.GetString("wg-guidebook-signals-copy"), Visible = false };
        _copy.OnPressed += _ => CopyPressed?.Invoke();
        _copied = new Label
        {
            Text = Loc.GetString("wg-guidebook-signals-copied"),
            FontColorOverride = Color.DarkGray,
            Visible = false,
        };
        actions.AddChild(report);
        actions.AddChild(_copy);
        actions.AddChild(_copied);
        AddChild(actions);

        _yes.OnPressed += _ =>
        {
            _reasonRow.Visible = false;
            Voted?.Invoke(true, null);
        };
        _no.OnPressed += _ =>
        {
            // No asks for a reason first; pressing it again with the reasons open puts the vote back as it was.
            _reasonRow.Visible = !_reasonRow.Visible;
            ShowButtons(_reasonRow.Visible ? false : _vote?.Helpful);
        };
    }

    /// <summary>Shows or hides the rating row, for pages that are not rated.</summary>
    public void SetRatable(bool ratable)
    {
        _ratingRow.Visible = ratable;
        if (!ratable)
            _reasonRow.Visible = false;
    }

    /// <summary>Lights the player's vote, or none, and closes the reasons.</summary>
    public void ShowVote((bool Helpful, string? Reason)? vote, bool thank = false)
    {
        _vote = vote;
        _reasonRow.Visible = false;
        ShowButtons(vote?.Helpful);
        _status.Text = vote is { } cast
            ? thank
                ? Loc.GetString("wg-guidebook-signals-thanks")
                : cast.Helpful || cast.Reason == null
                    ? string.Empty
                    : Loc.GetString($"wg-guidebook-signals-reason-{cast.Reason}")
            : string.Empty;
    }

    /// <summary>Shows a line of text beside the vote buttons, such as why a vote was refused.</summary>
    public void ShowStatus(string text)
    {
        _status.Text = text;
    }

    /// <summary>Shows or hides Copy link.</summary>
    public void SetCopyVisible(bool visible)
    {
        _copy.Visible = visible;
        if (!visible)
            _copied.Visible = false;
    }

    /// <summary>Shows or hides the note that the link was copied.</summary>
    public void SetCopied(bool copied)
    {
        _copied.Visible = copied;
    }

    private void ShowButtons(bool? helpful)
    {
        _yes.Pressed = helpful == true;
        _no.Pressed = helpful == false;
    }
}
