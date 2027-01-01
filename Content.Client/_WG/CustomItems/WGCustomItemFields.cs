using Content.Client._WG.FontAwesome;
using Content.Client._WG.Stylesheets;
using Content.Shared._WG.CustomItems;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._WG.CustomItems;

/// <summary>
/// The name and description fields of a loadout pick's item, or of one inside it, folded behind a button until something is written. Typing raises
/// <see cref="OnTextChanged"/> with the text as the server will keep it.
/// </summary>
public sealed class WGCustomItemFields : BoxContainer
{
    private readonly Label _counter;
    private readonly Button _clear;
    private readonly bool _titled;

    /// <summary>Raised with the cleaned name and description, null for one left empty.</summary>
    public event Action<string?, string?>? OnTextChanged;

    /// <summary>Opens and closes the fields.</summary>
    public readonly Button Toggle;

    public readonly LineEdit NameEdit;

    public readonly TextEdit DescriptionEdit;

    /// <param name="title">The button's text, or null for the plain "Name and Description". Clear only shows beside it when it has something to clear.</param>
    public WGCustomItemFields(string item, string? name, string? description, string? title = null)
    {
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 2;

        var written = name != null || description != null;
        Toggle = new Button
        {
            Text = title ?? Loc.GetString("wg-custom-item-fields"),
            ToolTip = Loc.GetString("wg-custom-item-fields-tooltip", ("item", item)),
            ToggleMode = true,
            Pressed = written,
            HorizontalExpand = true,
        };
        if (title != null)
        {
            // An item's name can be longer than the row: its start is what tells items apart.
            Toggle.ClipText = true;
            // The stylesheet centres button labels, whatever TextAlign says.
            Toggle.Label.RemoveStyleClass(ContainerButton.StyleClassButton);
            Toggle.TextAlign = Label.AlignMode.Left;
        }

        _titled = title != null;
        _clear = new Button
        {
            Text = Loc.GetString("wg-custom-item-clear"),
            ToolTip = Loc.GetString("wg-custom-item-clear-tooltip"),
        };
        var icon = WGFontAwesome.Label("tag", 10);
        icon.VerticalAlignment = VAlignment.Center;
        AddChild(new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 4,
            Children = { icon, Toggle, _clear },
        });

        NameEdit = new LineEdit
        {
            PlaceHolder = item,
            Text = name ?? string.Empty,
            IsValid = text => text.Length <= WGCustomItemRules.MaxNameLength,
            ToolTip = Loc.GetString("wg-custom-item-name-tooltip", ("max", WGCustomItemRules.MaxNameLength)),
        };
        DescriptionEdit = new TextEdit
        {
            MinHeight = 70,
            Placeholder = new Rope.Leaf(Loc.GetString("wg-custom-item-description-placeholder")),
            TextRope = new Rope.Leaf(description ?? string.Empty),
        };
        _counter = new Label
        {
            HorizontalAlignment = HAlignment.Right,
            StyleClasses = { StyleWolfgate.StyleClassCreatorFieldLabel },
        };
        var fields = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            SeparationOverride = 2,
            Visible = written,
            Children = { NameEdit, DescriptionEdit, _counter },
        };
        AddChild(fields);

        Toggle.OnToggled += args => fields.Visible = args.Pressed;
        NameEdit.OnTextChanged += _ => OnEdited();
        DescriptionEdit.OnTextChanged += _ => OnEdited();
        _clear.OnPressed += _ =>
        {
            NameEdit.Text = string.Empty;
            // The cursor first, as it may not point past the end of the text.
            DescriptionEdit.CursorPosition = new TextEdit.CursorPos(0, TextEdit.LineBreakBias.Top);
            DescriptionEdit.TextRope = new Rope.Leaf(string.Empty);
            OnEdited();
        };

        Refresh();
    }

    private string Description => Rope.Collapse(DescriptionEdit.TextRope);

    private void OnEdited()
    {
        Refresh();
        OnTextChanged?.Invoke(
            WGCustomItemRules.Clean(NameEdit.Text, WGCustomItemRules.MaxNameLength),
            WGCustomItemRules.Clean(Description, WGCustomItemRules.MaxDescriptionLength));
    }

    private void Refresh()
    {
        var length = Description.Length;
        var tooLong = length > WGCustomItemRules.MaxDescriptionLength;
        _clear.Disabled = length == 0 && NameEdit.Text.Length == 0;
        _clear.Visible = !_titled || !_clear.Disabled;
        _counter.Text = Loc.GetString(tooLong ? "wg-custom-item-counter-over" : "wg-custom-item-counter",
            ("count", length),
            ("max", WGCustomItemRules.MaxDescriptionLength));

        _counter.StyleClasses.Remove("Danger");
        if (tooLong)
            _counter.StyleClasses.Add("Danger");
    }
}
