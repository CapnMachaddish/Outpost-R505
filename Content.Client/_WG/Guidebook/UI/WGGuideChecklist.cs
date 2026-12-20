using Content.Shared._WG.Guidebook;
using Content.Shared.Guidebook;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Guidebook.UI;

/// <summary>
/// The start-here list on the home page: a checklist's pages in order, each ticked once read and opened by a click,
/// with a count of pages read and a button to hide the list.
/// </summary>
public sealed class WGGuideChecklist : BoxContainer
{
    private static readonly Color LinkColor = Color.CornflowerBlue;
    private static readonly Color LinkHoverColor = Color.LightSkyBlue;

    private readonly Label _title;
    private readonly Label _progress;
    private readonly BoxContainer _rows;

    /// <summary>Raised when a page in the list is clicked.</summary>
    public event Action<ProtoId<GuideEntryPrototype>>? PageRequested;

    /// <summary>Raised when the player hides the list.</summary>
    public event Action? Dismissed;

    public WGGuideChecklist()
    {
        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;
        Margin = new Thickness(0, 0, 0, 12);

        _title = new Label { StyleClasses = { "LabelHeading" } };
        _progress = new Label { FontColorOverride = Color.DarkGray, Margin = new Thickness(0, 0, 0, 4) };
        _rows = new BoxContainer { Orientation = LayoutOrientation.Vertical, HorizontalExpand = true };

        var hide = new Button
        {
            Text = Loc.GetString("wg-guidebook-checklist-hide"),
            ToolTip = Loc.GetString("wg-guidebook-checklist-hide-tooltip"),
            HorizontalAlignment = HAlignment.Left,
            Margin = new Thickness(0, 6, 0, 0),
        };
        hide.OnPressed += _ => Dismissed?.Invoke();

        AddChild(_title);
        AddChild(_progress);
        AddChild(_rows);
        AddChild(hide);
    }

    /// <summary>Shows a checklist with the pages read so far ticked. Pages that no longer exist are left out.</summary>
    public void SetChecklist(WGGuideChecklistPrototype checklist, ICollection<string> read, IPrototypeManager prototypes)
    {
        _title.Text = Loc.GetString(checklist.Title);
        _rows.RemoveAllChildren();

        var total = 0;
        var done = 0;
        foreach (var id in checklist.Entries)
        {
            if (!prototypes.TryIndex(id, out var entry))
                continue;

            var isRead = read.Contains(id.Id);
            total++;
            if (isRead)
                done++;

            _rows.AddChild(Row(id, Loc.GetString(entry.Name), isRead));
        }

        _progress.Text = Loc.GetString("wg-guidebook-checklist-progress", ("read", done), ("total", total));
    }

    private BoxContainer Row(ProtoId<GuideEntryPrototype> id, string name, bool read)
    {
        var row = new BoxContainer { Orientation = LayoutOrientation.Horizontal, HorizontalExpand = true };
        row.AddChild(new CheckBox
        {
            Pressed = read,
            Disabled = true,
            MouseFilter = MouseFilterMode.Ignore,
            ToolTip = Loc.GetString(read ? "wg-guidebook-checklist-read" : "wg-guidebook-checklist-unread"),
        });

        var link = new Label
        {
            Text = name,
            FontColorOverride = LinkColor,
            MouseFilter = MouseFilterMode.Stop,
            DefaultCursorShape = CursorShape.Hand,
            VerticalAlignment = VAlignment.Center,
            Margin = new Thickness(4, 0, 0, 0),
        };
        link.OnMouseEntered += _ => link.FontColorOverride = LinkHoverColor;
        link.OnMouseExited += _ => link.FontColorOverride = LinkColor;
        link.OnKeyBindDown += args =>
        {
            if (args.Function != EngineKeyFunctions.UIClick)
                return;

            args.Handle();
            PageRequested?.Invoke(id);
        };
        row.AddChild(link);
        return row;
    }
}
