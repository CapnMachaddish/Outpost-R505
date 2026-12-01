using Content.Client.Stylesheets;
using Content.Shared.Chat;
using Content.Shared.Radio;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.UserInterface.Systems.Chat.Controls;

public sealed partial class ChannelSelectorPopup
{
    private readonly List<Button> _wgRadioRows = new();

    /// <summary>A radio channel was picked from the rows under Radio.</summary>
    public event Action<RadioChannelPrototype>? WgRadioSelected;

    /// <summary>Lists the player's radio channels under the Radio row, each with its key.</summary>
    private void WgRefreshRadioRows()
    {
        foreach (var row in _wgRadioRows)
        {
            row.Orphan();
        }

        _wgRadioRows.Clear();

        if (!_selectorStates.TryGetValue(ChatSelectChannel.Radio, out var radio) || radio.Parent != _channelSelectorHBox)
            return;

        var at = radio.GetPositionInParent();
        foreach (var channel in _chatUIController.WgRadioChannels())
        {
            var row = new Button
            {
                Text = Loc.GetString("wg-chat-selector-radio-row", ("key", channel.KeyCode), ("name", Loc.GetString(channel.Name))),
                ToolTip = Loc.GetString("wg-chat-selector-radio-row-tooltip", ("name", Loc.GetString(channel.Name))),
                Modulate = channel.Color,
                StyleClasses = { StyleNano.StyleClassChatChannelSelectorButton },
            };
            row.Label.HorizontalAlignment = Control.HAlignment.Left;
            row.OnPressed += _ => WgRadioSelected?.Invoke(channel);

            _channelSelectorHBox.AddChild(row);
            row.SetPositionInParent(++at);
            _wgRadioRows.Add(row);
        }
    }
}
