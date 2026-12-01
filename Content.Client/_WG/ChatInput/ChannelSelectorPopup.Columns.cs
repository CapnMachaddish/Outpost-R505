using System.Numerics;
using Content.Client.Stylesheets;
using Content.Shared._WG.ChatInput;
using Content.Shared.Chat;
using Content.Shared.Radio;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.UserInterface.Systems.Chat.Controls;

public sealed partial class ChannelSelectorPopup
{
    /// <summary>How solid the list is drawn: enough to read easily, with the game showing faintly through.</summary>
    public const float WgOpacity = 0.88f;

    private const float WgColumnWidth = 180;
    private const float WgGroupGap = 6;

    private readonly List<Button> _wgRadioRows = new();
    private readonly List<BoxContainer> _wgColumns = new();

    /// <summary>A radio channel was picked from the rows under Radio.</summary>
    public event Action<RadioChannelPrototype>? WgRadioSelected;

    /// <summary>The columns of the list, left to right; see <see cref="WGChatChannelOrder"/>.</summary>
    public IReadOnlyList<BoxContainer> WgColumns => _wgColumns;

    /// <summary>The radio channel rows under Radio, in order.</summary>
    public IReadOnlyList<Button> WgRadioRows => _wgRadioRows;

    private void WgBuildColumns()
    {
        _channelSelectorHBox.SeparationOverride = 4;
        _channelSelectorHBox.VerticalAlignment = VAlignment.Top;
        _channelSelectorHBox.Modulate = Color.White.WithAlpha(WgOpacity);
    }

    /// <summary>The room the columns take as they stand now.</summary>
    public Vector2 WgContentSize()
    {
        _channelSelectorHBox.Measure(new Vector2(float.PositiveInfinity, float.PositiveInfinity));
        return _channelSelectorHBox.DesiredSize;
    }

    /// <summary>Takes every channel out of its column, so a channel counts as shown only while the row holds it.</summary>
    private void WgTakeFromColumns()
    {
        foreach (var selector in _selectorStates.Values)
        {
            if (selector.Parent != null && selector.Parent != _channelSelectorHBox)
                selector.Orphan();
        }

        foreach (var row in _wgRadioRows)
        {
            row.Orphan();
        }

        _wgRadioRows.Clear();
        _wgColumns.Clear();
    }

    /// <summary>
    /// Sorts the shown channels into columns: talk near you with the out-of-character channels beneath, and beside
    /// them Radio with the player's radio channels, each with its key. Called again when the list opens, as the
    /// headset may have changed.
    /// </summary>
    public void WgLayoutColumns()
    {
        var shown = ChatSelectChannel.None;
        foreach (var (channel, selector) in _selectorStates)
        {
            if (!selector.IsHidden)
                shown |= channel;
        }

        WgTakeFromColumns();
        _channelSelectorHBox.RemoveAllChildren();

        var radios = new Dictionary<string, RadioChannelPrototype>();
        var radioIds = new List<string>();
        foreach (var radio in _chatUIController.WgRadioChannels())
        {
            radios[radio.ID] = radio;
            radioIds.Add(radio.ID);
        }

        foreach (var entry in WGChatChannelOrder.Build(shown, radioIds))
        {
            while (_wgColumns.Count <= entry.Column)
            {
                var added = new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Vertical,
                    SeparationOverride = 1,
                    MinWidth = WgColumnWidth,
                    VerticalAlignment = VAlignment.Top,
                };
                _wgColumns.Add(added);
                _channelSelectorHBox.AddChild(added);
            }

            var column = _wgColumns[entry.Column];
            if (entry.StartsGroup)
                column.AddChild(new Control { MinHeight = WgGroupGap });

            if (entry.Radio == null)
            {
                var selector = _selectorStates[entry.Channel];
                selector.Orphan();
                column.AddChild(selector);
                continue;
            }

            var row = WgRadioRow(radios[entry.Radio]);
            column.AddChild(row);
            _wgRadioRows.Add(row);
        }
    }

    private Button WgRadioRow(RadioChannelPrototype channel)
    {
        var row = new Button
        {
            Text = Loc.GetString("wg-chat-selector-radio-row", ("key", channel.KeyCode), ("name", Loc.GetString(channel.Name))),
            ToolTip = Loc.GetString("wg-chat-selector-radio-row-tooltip", ("name", Loc.GetString(channel.Name))),
            Modulate = channel.Color,
            StyleClasses = { StyleNano.StyleClassChatChannelSelectorButton },
        };
        row.Label.HorizontalAlignment = HAlignment.Left;
        row.OnPressed += _ => WgRadioSelected?.Invoke(channel);
        return row;
    }
}
