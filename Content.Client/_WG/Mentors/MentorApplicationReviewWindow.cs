using System.Linq;
using System.Numerics;
using Content.Client._WG.UserInterface.Controls;
using Content.Shared._WG.Mentors;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Utility;

namespace Content.Client._WG.Mentors;

/// <summary>
/// One waiting application, opened from <see cref="MentorApplicationsControl"/>: the answers on the left, the record
/// and Approve or Deny with a reason and a reapply wait on the right.
/// </summary>
public sealed class MentorApplicationReviewWindow : DefaultWindow
{
    /// <summary>A confirmed Approve or Deny: whether it approves, the reason, and the wait in days (0 for the default).</summary>
    public event Action<bool, string, int>? ReviewPressed;

    private readonly Label _name = new() { StyleClasses = { "LabelHeading" }, ClipText = true, HorizontalExpand = true };
    private readonly Label _summary = MentorUi.Line(sub: true);
    private readonly BoxContainer _answers = MentorUi.Column(4);
    private readonly BoxContainer _record = MentorUi.Column();
    private readonly LineEdit _days = new() { HorizontalExpand = true };
    private readonly LineEdit _reason = new() { HorizontalExpand = true };
    private readonly WGWarnButton _approve;
    private readonly WGWarnButton _deny;
    private readonly RichTextLabel _result = new() { HorizontalExpand = true, Margin = new Thickness(0, 6, 0, 0) };

    private MentorApplicationRow _application;

    /// <summary>Whether this viewer may approve and deny; without it the window is for reading.</summary>
    private bool _canDecide;

    public MentorApplicationReviewWindow(MentorApplicationRow application, bool canDecide)
    {
        _application = application;
        Title = Loc.GetString("wg-mentor-review-title", ("id", application.Id));
        MinSize = new Vector2(680, 480);
        SetSize = new Vector2(820, 640);

        // Right: the record, then the decision.
        var side = MentorUi.Column();
        side.Margin = new Thickness(0, 0, 4, 4);
        side.AddChild(MentorUi.Heading(Loc.GetString("wg-mentor-review-record"), first: true));
        side.AddChild(_record);
        side.AddChild(MentorUi.Heading(Loc.GetString("wg-mentor-review-decision")));

        side.AddChild(FieldLabel("wg-mentor-review-days"));
        _days.PlaceHolder = Loc.GetString("wg-mentor-review-days-default");
        _days.IsValid = text => text.Length <= 3 && text.All(char.IsDigit);
        _days.OnTextChanged += _ => UpdateActions();
        side.AddChild(_days);

        side.AddChild(FieldLabel("wg-mentor-review-reason"));
        _reason.IsValid = text => text.Length <= MentorReviewRules.MaxReasonLength;
        _reason.OnTextChanged += _ => UpdateActions();
        side.AddChild(_reason);

        _approve = MentorUi.Confirm(Loc.GetString("wg-mentor-tab-approve"), Loc.GetString("wg-mentor-review-approve-warning"));
        _approve.OnConfirmed += _ =>
        {
            if (!_application.NeedsStaff)
                ReviewPressed?.Invoke(true, "", 0);
        };
        _deny = MentorUi.Confirm(Loc.GetString("wg-mentor-tab-deny"), Loc.GetString("wg-mentor-review-deny-warning"));
        _deny.OnConfirmed += _ =>
        {
            if (_reason.Text.Trim().Length == 0 || !DaysValid(out var wait))
                return;

            ReviewPressed?.Invoke(false, _reason.Text, wait);
        };
        var actions = MentorUi.Grid();
        actions.Margin = new Thickness(0, 8, 0, 0);
        actions.AddChild(_approve);
        actions.AddChild(_deny);
        side.AddChild(actions);
        side.AddChild(_result);

        var right = MentorUi.Scroll(side);
        right.HorizontalExpand = false;
        right.SetWidth = 270;

        // Left: every question and its answer.
        _answers.Margin = new Thickness(8, 6);
        var body = MentorUi.Row();
        body.VerticalExpand = true;
        body.SeparationOverride = 8;
        body.AddChild(MentorUi.ContentPanel(MentorUi.Scroll(_answers)));
        body.AddChild(right);

        var root = MentorUi.Column(6);
        root.VerticalExpand = true;
        root.Margin = new Thickness(8, 4, 8, 8);
        root.AddChild(_name);
        root.AddChild(_summary);
        root.AddChild(body);
        Contents.AddChild(root);

        SetApplication(application, canDecide);
    }

    /// <summary>Shows the application as the latest list has it; what's typed in the boxes stays.</summary>
    public void SetApplication(MentorApplicationRow application, bool canDecide)
    {
        _application = application;
        _canDecide = canDecide;
        MentorUi.SetLine(_name, application.Name);
        MentorUi.SetLine(_summary, MentorApplicationsControl.Summary(application));

        _answers.RemoveAllChildren();
        foreach (var id in MentorForm.Questions)
        {
            _answers.AddChild(MentorUi.Text(Loc.GetString($"wg-mentor-form-{id}"), Color.Gray));
            if (application.Answers.TryGetValue(id, out var answer) && answer.Trim().Length > 0)
                _answers.AddChild(MentorUi.Text(answer));
            else
                _answers.AddChild(MentorUi.Note(Loc.GetString("wg-mentor-review-no-answer")));
        }

        _record.RemoveAllChildren();
        foreach (var concern in application.Concerns)
        {
            _record.AddChild(MentorUi.Text(ConcernText(concern), MentorUi.Warm));
        }

        if (application.NotesHidden)
            _record.AddChild(MentorUi.Text(Loc.GetString("wg-mentor-review-notes-hidden"), MentorUi.Warm));

        if (application.NeedsStaff)
            _record.AddChild(MentorUi.Text(Loc.GetString(canDecide ? "wg-mentor-review-needs-staff-note" : "wg-mentor-review-needs-staff"), MentorUi.Warm));

        if (_record.ChildCount == 0)
            _record.AddChild(MentorUi.Text(Loc.GetString("wg-mentor-review-record-none"), MentorUi.Good));

        UpdateActions();
    }

    /// <summary>The server's answer to this window's Approve or Deny.</summary>
    public void SetResult(string message)
    {
        _result.SetMessage(FormattedMessage.FromUnformatted(message), Color.Khaki);
    }

    private static Label FieldLabel(string key)
    {
        return new Label { Text = Loc.GetString(key), StyleClasses = { "LabelSubText" }, Margin = new Thickness(0, 6, 0, 0) };
    }

    /// <summary>A concern in words: the stored code with its count.</summary>
    private static string ConcernText(MentorConcernLine concern)
    {
        return Loc.GetString(concern.Kind switch
        {
            MentorConcern.MinorNotes => "wg-mentor-concern-minor-notes",
            MentorConcern.SecretNotes => "wg-mentor-concern-secret-notes",
            MentorConcern.PardonedBans => "wg-mentor-concern-pardoned-bans",
            MentorConcern.RevokedBefore => "wg-mentor-concern-revoked-before",
            _ => "wg-mentor-concern-resigned-suspended",
        }, ("count", concern.Count));
    }

    /// <summary>The wait typed for a denial: empty for the server's default (0), else 1 to the most staff may set.</summary>
    private bool DaysValid(out int days)
    {
        days = 0;
        var text = _days.Text.Trim();
        return text.Length == 0
               || int.TryParse(text, out days) && days is >= 1 and <= MentorReviewRules.MaxReapplyDays;
    }

    /// <summary>Deny needs a reason and a valid wait; only Staff may approve an application that needs Staff.</summary>
    private void UpdateActions()
    {
        if (!_canDecide)
        {
            foreach (var button in new[] { _approve, _deny })
            {
                button.Disabled = true;
                button.ToolTip = Loc.GetString("wg-mentor-review-read-only");
            }

            return;
        }

        var needsStaff = _application.NeedsStaff;
        var reason = _reason.Text.Trim().Length > 0;
        var days = DaysValid(out _);
        _approve.Disabled = needsStaff;
        _approve.ToolTip = Loc.GetString(needsStaff ? "wg-mentor-review-needs-staff" : "wg-mentor-review-approve-tooltip");
        _deny.Disabled = !reason || !days;
        _deny.ToolTip = Loc.GetString(!reason ? "wg-mentor-review-no-reason"
            : !days ? "wg-mentor-review-days-invalid"
            : "wg-mentor-review-deny-tooltip", ("max", MentorReviewRules.MaxReapplyDays));
    }
}
