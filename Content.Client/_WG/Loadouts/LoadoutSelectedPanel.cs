using System.Linq;
using Content.Client._WG.CustomItems;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.Gags;
using Content.Client._WG.Stylesheets;
using Content.Client.Stylesheets;
using Content.Shared._NF.Bank;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._WG.Loadouts;

/// <summary>One item of a pick that takes text, and what is written on it.</summary>
/// <param name="Nested">The item inside the pick's item, or null for the pick's item itself.</param>
public readonly record struct LoadoutItemText(EntProtoId? Nested, string Item, string? Name, string? Description);

/// <summary>
/// Column to the right of the tile grid. It lists what the open group holds, one card per pick with its price, a
/// button to drop it, why it can't be paid for, for a recolourable item its colours, and the item's own name and
/// description fields. Only picking changes it.
/// </summary>
public sealed class LoadoutSelectedPanel : PanelContainer
{
    public const float PanelWidth = 260;

    private readonly LoadoutIconCache _icons;
    private readonly Label _heading;
    private readonly Label _message;
    private readonly BoxContainer _cards;
    private readonly ScrollContainer _scroll;
    private readonly List<LoadoutIconView> _cardIcons = new();
    private readonly Dictionary<LoadoutEntry, WGGagsColorRow> _rows = new();
    private string? _shown;

    /// <summary>Raised when a pick's remove button is pressed.</summary>
    public event Action<LoadoutEntry>? OnRemove;

    /// <summary>Raised when the colours of a recolourable pick change; null resets them to the item's own.</summary>
    public event Action<LoadoutEntry, List<Color>?>? OnColorsChanged;

    /// <summary>A pick's colours and its item's defaults, or null when its item isn't recolourable.</summary>
    public Func<LoadoutEntry, (List<Color> Current, List<Color> Defaults)?>? ColorsOf;

    /// <summary>
    /// Raised when the name or description of a pick's item, or of one inside it, changes; null for one left empty.
    /// </summary>
    public event Action<LoadoutEntry, EntProtoId?, string?, string?>? OnTextChanged;

    /// <summary>The items of a pick that take text: its own first, then those inside it. Empty when none does.</summary>
    public Func<LoadoutEntry, List<LoadoutItemText>>? TextOf;

    public LoadoutSelectedPanel(LoadoutIconCache icons)
    {
        _icons = icons;
        AddStyleClass(StyleWolfgate.StyleClassLoadoutPanel);
        SetWidth = PanelWidth;
        VerticalExpand = true;

        _heading = new Label { StyleClasses = { StyleWolfgate.StyleClassCreatorHeading } };
        _message = new Label
        {
            Align = Label.AlignMode.Center,
            StyleClasses = { StyleBase.StyleClassLabelSubText },
        };
        _cards = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 4,
            HorizontalExpand = true,
        };
        _scroll = new ScrollContainer
        {
            HScrollEnabled = false,
            VerticalExpand = true,
            Children = { _cards },
        };

        AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 4,
            Children = { _heading, _message, _scroll },
        });
    }

    /// <summary>Lists what a group holds, or a plain message when there is no group or nothing is picked.</summary>
    /// <param name="canRemove">Whether a pick may be dropped; a required pick can only be replaced.</param>
    public void ShowPicks(LoadoutGroupView? group, string? message, Func<LoadoutEntry, bool> canRemove)
    {
        _heading.Text = Loc.GetString("wg-loadout-selected-heading");

        var picks = group?.Picks.Count ?? 0;
        _message.Visible = picks == 0;
        if (picks == 0)
        {
            _message.Text = message ?? Loc.GetString("wg-loadout-detail-none");
            _shown = string.Empty;
            ClearCards();
            return;
        }

        // Called on every refresh; the cards are only remade when what they show changed, so a colour being
        // picked keeps its popup.
        var shown = string.Join(' ', group!.Picks.Select(p => $"{p.Id}:{canRemove(p)}:{p.Unaffordable}").Prepend(group.Id.Id));
        if (shown != _shown)
        {
            _shown = shown;
            ClearCards();
            foreach (var pick in group.Picks)
            {
                _cards.AddChild(Card(pick, canRemove(pick)));
            }
        }

        foreach (var (pick, row) in _rows)
        {
            if (ColorsOf?.Invoke(pick) is { } colors)
                row.Set(pick.Id.Id, colors.Current, colors.Defaults);
        }
    }

    /// <summary>One pick: icon, name, price and status, a remove button, why it is locked or can't be paid for, and its colours.</summary>
    private Control Card(LoadoutEntry entry, bool removable)
    {
        var icon = new LoadoutIconView(_icons, 48, 1) { VerticalAlignment = VAlignment.Top };
        icon.SetPrototype(entry.Icon);
        _cardIcons.Add(icon);

        var name = new RichTextLabel { HorizontalExpand = true };
        name.SetMessage(FormattedMessage.FromUnformatted(entry.Name));

        var chips = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6 };
        chips.AddChild(new Label
        {
            Text = entry.Price > 0 ? BankSystemExtensions.ToSpesoString(entry.Price) : Loc.GetString("wg-loadout-free"),
            StyleClasses = { StyleWolfgate.StyleClassLoadoutChip },
        });

        var reason = new FormattedMessage();
        if (entry.Locked)
        {
            chips.AddChild(Status(Loc.GetString("wg-loadout-detail-locked"), LoadoutTone.Danger));
            if (entry.Reason != null)
                reason.AddMessage(entry.Reason);
        }
        else if (entry.Unaffordable)
        {
            chips.AddChild(Status(Loc.GetString("wg-loadout-detail-unaffordable"), LoadoutTone.Danger));
            reason.AddText(entry.Group.Replacement is { } replacement
                ? Loc.GetString("wg-loadout-dropped-fallback", ("item", replacement))
                : Loc.GetString("wg-loadout-dropped"));
        }

        var top = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 6,
            Children =
            {
                icon,
                new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Vertical,
                    HorizontalExpand = true,
                    Children = { name, chips },
                },
            },
        };

        if (removable)
        {
            var remove = new Button
            {
                Text = Loc.GetString("wg-loadout-detail-remove-glyph"),
                ToolTip = Loc.GetString("wg-loadout-detail-remove", ("name", entry.Name)),
                VerticalAlignment = VAlignment.Top,
            };
            remove.OnPressed += _ => OnRemove?.Invoke(entry);
            top.AddChild(remove);
        }

        var body = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 4,
            Children = { top },
        };

        if (!reason.IsEmpty)
        {
            var why = new RichTextLabel { HorizontalExpand = true };
            why.SetMessage(reason);
            body.AddChild(why);
        }

        if (ColorsOf?.Invoke(entry) is { } colors)
        {
            var row = new WGGagsColorRow();
            row.Set(entry.Id.Id, colors.Current, colors.Defaults);
            row.OnColorsChanged += picked => OnColorsChanged?.Invoke(entry, picked);
            _rows[entry] = row;
            body.AddChild(row);
        }

        if (TextOf?.Invoke(entry) is { } texts)
        {
            foreach (var text in texts.Where(t => t.Nested == null))
            {
                body.AddChild(Fields(entry, text));
            }

            var nested = texts.Where(t => t.Nested != null).ToList();
            if (nested.Count > 0)
                body.AddChild(NestedFields(entry, nested));
        }

        return new PanelContainer
        {
            HorizontalExpand = true,
            MouseFilter = MouseFilterMode.Pass,
            ToolTip = LoadoutTile.Describe(entry),
            StyleClasses = { StyleWolfgate.StyleClassLoadoutPick },
            Children = { body },
        };
    }

    private WGCustomItemFields Fields(LoadoutEntry entry, LoadoutItemText text)
    {
        var fields = new WGCustomItemFields(text.Item, text.Name, text.Description, text.Nested == null ? null : text.Item);
        fields.OnTextChanged += (name, description) => OnTextChanged?.Invoke(entry, text.Nested, name, description);
        return fields;
    }

    /// <summary>The fields of the items inside a pick, folded behind a button until one of them is used.</summary>
    private BoxContainer NestedFields(LoadoutEntry entry, List<LoadoutItemText> texts)
    {
        var list = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 4,
            Margin = new Thickness(12, 0, 0, 0),
            Visible = texts.Any(t => t.Name != null || t.Description != null),
        };
        foreach (var text in texts)
        {
            list.AddChild(Fields(entry, text));
        }

        var toggle = new Button
        {
            Text = Loc.GetString("wg-custom-item-nested"),
            ToolTip = Loc.GetString("wg-custom-item-nested-tooltip"),
            ToggleMode = true,
            Pressed = list.Visible,
            HorizontalExpand = true,
        };
        toggle.OnToggled += args => list.Visible = args.Pressed;

        var icon = WGFontAwesome.Label("box-open", 10);
        icon.VerticalAlignment = VAlignment.Center;
        return new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 4,
            Children =
            {
                new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Horizontal,
                    SeparationOverride = 4,
                    Children = { icon, toggle },
                },
                list,
            },
        };
    }

    private static Label Status(string text, LoadoutTone tone)
    {
        var label = new Label { Text = text, StyleClasses = { StyleWolfgate.StyleClassLoadoutChip } };
        LoadoutTones.Set(label, tone);
        return label;
    }

    private void ClearCards()
    {
        foreach (var icon in _cardIcons)
        {
            icon.SetPrototype(null);
        }

        _cardIcons.Clear();
        _rows.Clear();
        _cards.RemoveAllChildren();
    }
}
