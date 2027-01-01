using System.Globalization;
using Content.Client._WG.UserInterface.Controls;
using Content.Client.Message;
using Content.Shared._WG.Feedback;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._WG.Feedback;

/// <summary>
/// One of the player's reports: its number, date and status, its title, what staff wrote back, and in their own list a way
/// to withdraw it while it is open.
/// </summary>
public sealed class FeedbackEntryRow : BoxContainer
{
    private LineEdit? _reason;

    /// <summary>The report's number.</summary>
    public int Id { get; }

    /// <summary>The reason typed so far for withdrawing the report, or null while its form is closed.</summary>
    public string? Draft => _reason?.Parent is { Visible: true } ? _reason.Text : null;

    /// <param name="entry">The report.</param>
    /// <param name="withdraw">Withdraws the report with a reason, or null where it can't be.</param>
    /// <param name="draft">The <see cref="Draft"/> to open the withdrawal form with, or null to leave it closed.</param>
    public FeedbackEntryRow(FeedbackEntry entry, Action<string>? withdraw = null, string? draft = null)
    {
        Id = entry.Id;
        Orientation = LayoutOrientation.Vertical;
        Margin = new Thickness(0, 0, 0, 8);

        var header = new RichTextLabel();
        header.SetMarkup(Loc.GetString("wg-feedback-entry-header",
            ("id", entry.Id.ToString()),
            ("kind", Loc.GetString($"wg-feedback-entry-kind-{FeedbackRules.KindId(entry.Kind)}")),
            ("date", entry.CreatedAt.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            ("color", StatusColor(entry.Status)),
            ("status", Loc.GetString($"wg-feedback-status-{entry.Status.ToString().ToLowerInvariant()}"))));
        AddChild(header);

        var title = new RichTextLabel();
        title.SetMarkup(Loc.GetString("wg-feedback-entry-title", ("title", FormattedMessage.EscapeText(entry.Title))));
        AddChild(title);

        if (entry.StaffMessage is { } message)
        {
            var staff = new RichTextLabel();
            staff.SetMarkup(Loc.GetString("wg-feedback-entry-staff", ("message", FormattedMessage.EscapeText(message))));
            AddChild(staff);
        }

        if (withdraw != null && FeedbackRules.CanWithdraw(entry.Kind, entry.Status))
            AddWithdraw(withdraw, draft);
    }

    /// <summary>A button that opens a box for the reason and the button that withdraws the report.</summary>
    private void AddWithdraw(Action<string> withdraw, string? draft)
    {
        var open = new Button
        {
            Text = Loc.GetString("wg-feedback-withdraw-open"),
            ToolTip = Loc.GetString("wg-feedback-withdraw-tooltip"),
            HorizontalAlignment = HAlignment.Left,
            Visible = draft == null,
        };
        var reason = new LineEdit
        {
            PlaceHolder = Loc.GetString("wg-feedback-withdraw-reason"),
            HorizontalExpand = true,
            IsValid = text => text.Length <= FeedbackRules.MaxWithdrawReason,
            Text = draft ?? string.Empty,
        };
        _reason = reason;
        var confirm = new WGWarnButton
        {
            Text = Loc.GetString("wg-feedback-withdraw"),
            Warning = Loc.GetString("wg-feedback-withdraw-warning"),
        };
        var form = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 4,
            Visible = draft != null,
            Children = { reason, confirm },
        };

        open.OnPressed += _ =>
        {
            open.Visible = false;
            form.Visible = true;
            reason.GrabKeyboardFocus();
        };
        confirm.OnConfirmed += _ => withdraw(reason.Text.Trim());

        AddChild(open);
        AddChild(form);
    }

    private static string StatusColor(FeedbackStatus status)
    {
        return status switch
        {
            FeedbackStatus.Checked => "#e5c07b",
            FeedbackStatus.Fixed => "#7fd17f",
            FeedbackStatus.NonIssue => "#c08080",
            FeedbackStatus.Accepted => "#7fd17f",
            FeedbackStatus.Declined => "#c08080",
            FeedbackStatus.Read => "#8fb7e0",
            FeedbackStatus.Resolved => "#7fd17f",
            _ => "#999999",
        };
    }
}
