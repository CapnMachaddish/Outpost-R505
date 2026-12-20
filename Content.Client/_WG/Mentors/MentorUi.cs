using Content.Client._WG.UserInterface.Controls;
using Content.Client.UserInterface.Controls;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._WG.Mentors;

/// <summary>Builders for the Mentors screens, in the look of the staff ticket panel.</summary>
internal static class MentorUi
{
    public static readonly Color Warm = Color.FromHex("#ffb347");
    public static readonly Color Good = Color.FromHex("#8fd18f");
    public static readonly Color Own = Color.FromHex("#8fb8ff");
    public static readonly Color ChatBackground = Color.FromHex("#1b1b22");

    /// <summary>
    /// A section title; the first one in a column has no space above it. A clipped one (a player's name) can't widen
    /// its column past what a split gives it, and has the whole text on hover.
    /// </summary>
    public static Label Heading(string text, bool first = false, bool clip = false)
    {
        var label = new Label
        {
            Text = text,
            StyleClasses = { "LabelHeading" },
            Margin = new Thickness(0, first ? 0 : 8, 0, 0),
        };

        if (clip)
        {
            label.ClipText = true;
            label.ToolTip = text;
            label.MouseFilter = Control.MouseFilterMode.Stop;
        }

        return label;
    }

    /// <summary>A one-line label that clips, with the whole text on hover.</summary>
    public static Label Line(bool sub = false)
    {
        var label = new Label { ClipText = true, HorizontalExpand = true, MouseFilter = Control.MouseFilterMode.Stop };
        if (sub)
            label.StyleClasses.Add("LabelSubText");
        return label;
    }

    public static void SetLine(Label label, string text)
    {
        label.Text = text;
        label.ToolTip = text.Length > 0 ? text : null;
    }

    /// <summary>A grey note for an empty list or nothing selected.</summary>
    public static Label Note(string text, bool centered = false)
    {
        var label = new Label { Text = text, StyleClasses = { "LabelSubText" } };
        if (centered)
        {
            label.VerticalExpand = true;
            label.Align = Label.AlignMode.Center;
            label.VAlign = Label.VAlignMode.Center;
        }

        return label;
    }

    /// <summary>A wrapping block of plain text.</summary>
    public static RichTextLabel Text(string text, Color? color = null)
    {
        var label = new RichTextLabel { HorizontalExpand = true };
        label.SetMessage(FormattedMessage.FromUnformatted(text), color);
        return label;
    }

    /// <summary>An action for a two-column grid.</summary>
    public static Button Action(string text)
    {
        return new Button
        {
            Text = text,
            StyleClasses = { "OpenBoth" },
            HorizontalExpand = true,
            ClipText = true,
        };
    }

    /// <summary>An action that can't be undone: the first press shows the warning, the second confirms.</summary>
    public static WGWarnButton Confirm(string text, string warning)
    {
        return new WGWarnButton
        {
            Text = text,
            Warning = warning,
            StyleClasses = { "OpenBoth" },
            HorizontalExpand = true,
            ClipText = true,
        };
    }

    /// <summary>A toggle in a segmented row; the style says where it sits in the row.</summary>
    public static Button Toggle(string text, string style, bool pressed = false)
    {
        return new Button
        {
            Text = text,
            ToggleMode = true,
            Pressed = pressed,
            StyleClasses = { style },
        };
    }

    public static GridContainer Grid()
    {
        return new GridContainer { Columns = 2, HorizontalExpand = true, Margin = new Thickness(0, 2, 0, 0) };
    }

    public static BoxContainer Column(int separation = 2)
    {
        return new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = separation,
        };
    }

    public static BoxContainer Row()
    {
        return new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, HorizontalExpand = true };
    }

    /// <summary>The dark backing the ticket panel sits on.</summary>
    public static PanelContainer Dark(Control content)
    {
        return new PanelContainer
        {
            StyleClasses = { "BackgroundDark" },
            HorizontalExpand = true,
            VerticalExpand = true,
            Children = { content },
        };
    }

    /// <summary>The chat's darker backing, for the selected item's content.</summary>
    public static PanelContainer ContentPanel(Control content)
    {
        return new PanelContainer
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            PanelOverride = new StyleBoxFlat { BackgroundColor = ChatBackground },
            Children = { content },
        };
    }

    /// <summary>A vertical scroll around a column, keeping the scrollbar's room so lines don't re-wrap.</summary>
    public static ScrollContainer Scroll(Control content)
    {
        var scroll = new ScrollContainer
        {
            HScrollEnabled = false,
            ReserveScrollbarSpace = true,
            HorizontalExpand = true,
            VerticalExpand = true,
        };
        scroll.AddChild(content);
        return scroll;
    }

    /// <summary>A side-by-side split; each side's stretch ratio sets its share.</summary>
    public static SplitContainer Split(Control first, Control second)
    {
        return new SplitContainer
        {
            Orientation = SplitContainer.SplitOrientation.Horizontal,
            HorizontalExpand = true,
            VerticalExpand = true,
            Children = { first, second },
        };
    }

    /// <summary>Fills a list row with one clipped line; a group header is disabled and grey.</summary>
    public static Label ListRow(ListData data, ListContainerButton button)
    {
        var label = new Label { ClipText = true, HorizontalExpand = true };
        button.AddChild(label);
        button.AddStyleClass(ListContainer.StyleClassListContainerButton);
        if (data is MentorListGroupData group)
        {
            label.Text = Loc.GetString("wg-mentor-list-group", ("title", group.Title), ("count", group.Count));
            label.StyleClasses.Add("LabelSubText");
            button.Disabled = true;
        }

        return label;
    }
}

/// <summary>A disabled header over a group of list rows, with how many it holds.</summary>
public sealed record MentorListGroupData(string Title, int Count) : ListData;
