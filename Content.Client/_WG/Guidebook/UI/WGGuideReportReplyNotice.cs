using Content.Shared._WG.Guidebook.Signals;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._WG.Guidebook.UI;

/// <summary>
/// A strip above the page with staff replies to the player's page reports. Dismiss hides it and raises
/// <see cref="Dismissed"/> with the reports shown, so they are marked seen.
/// </summary>
public sealed class WGGuideReportReplyNotice : PanelContainer
{
    private static readonly Color Background = Color.FromHex("#2B3A4A");

    private readonly BoxContainer _lines;
    private readonly List<int> _shown = new();

    /// <summary>Raised by Dismiss with the reports whose replies were shown.</summary>
    public event Action<List<int>>? Dismissed;

    public WGGuideReportReplyNotice()
    {
        Visible = false;
        HorizontalExpand = true;
        Margin = new Thickness(6, 2, 6, 4);
        PanelOverride = new StyleBoxFlat { BackgroundColor = Background, ContentMarginLeftOverride = 8, ContentMarginRightOverride = 8,
            ContentMarginTopOverride = 4, ContentMarginBottomOverride = 4 };

        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 8 };
        _lines = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, HorizontalExpand = true };
        var dismiss = new Button { Text = Loc.GetString("wg-guidebook-report-reply-dismiss"), VerticalAlignment = VAlignment.Top };
        dismiss.OnPressed += _ =>
        {
            Visible = false;
            var ids = new List<int>(_shown);
            _shown.Clear();
            _lines.RemoveAllChildren();
            Dismissed?.Invoke(ids);
        };
        row.AddChild(_lines);
        row.AddChild(dismiss);
        AddChild(row);
    }

    /// <summary>Adds replies to the strip and shows it. A reply already on show is not added twice.</summary>
    /// <param name="pageName">The page's name as the player reads it, from its ID.</param>
    public void Show(IEnumerable<WGGuideReportReply> replies, Func<string, string> pageName)
    {
        foreach (var reply in replies)
        {
            if (_shown.Contains(reply.Id))
                continue;

            _shown.Add(reply.Id);
            var head = Loc.GetString(reply.Status == WGGuideReportRules.StatusDismissed
                ? "wg-guidebook-report-reply-dismissed"
                : "wg-guidebook-report-reply-resolved", ("page", pageName(reply.Page)));

            var label = new RichTextLabel { HorizontalExpand = true, Margin = new Thickness(0, 2, 0, 2) };
            label.SetMessage(FormattedMessage.FromMarkupPermissive(string.Concat(
                new[] { "[bold]", FormattedMessage.EscapeText(head), "[/bold]\n", FormattedMessage.EscapeText(reply.Reply) })));
            _lines.AddChild(label);
        }

        Visible = _shown.Count > 0;
    }
}
