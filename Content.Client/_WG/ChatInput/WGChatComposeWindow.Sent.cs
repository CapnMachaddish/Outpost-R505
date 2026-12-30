using System.Numerics;
using Content.Client._WG.FontAwesome;
using Content.Client.Stylesheets;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.ChatInput;

// The composer's list of messages already sent from it.
public sealed partial class WGChatComposeWindow
{
    private const float SentWidth = 360;
    private const float SentHeight = 240;

    private WGFormatButton _sentButton = default!;
    private Popup? _sentList;

    /// <summary>The button that lists sent messages, for tests.</summary>
    public WGFormatButton SentButton => _sentButton;

    /// <summary>
    /// Adds the button after the formatting ones. It isn't one of them, since those are off on channels without formatting.
    /// </summary>
    private void AddSentButton()
    {
        var empty = _chat.WgComposerSent.Count == 0;
        _sentButton = new WGFormatButton(WGFontAwesome.Label("clock-rotate-left"), StyleBase.ButtonOpenBoth)
        {
            Disabled = empty,
            ToolTip = Loc.GetString(empty ? "wg-chat-compose-sent-empty" : "wg-chat-compose-sent-tooltip"),
            Margin = new Thickness(6, 0, 0, 0),
        };
        _sentButton.OnPressed += _ => ShowSent();
        _composer.Toolbar.AddChild(_sentButton);
        _sentButton.SetPositionInParent(_formatButtons.Count);
    }

    private void ShowSent()
    {
        CloseSent();

        var list = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical };
        for (var i = 0; i < _chat.WgComposerSent.Count; i++)
        {
            var index = i;
            var button = new Button { Text = SentLabel(_chat.WgComposerSent[i]), ClipText = true, HorizontalExpand = true };
            button.OnPressed += _ => PickSent(index);
            list.AddChild(button);
        }

        var scroll = new ScrollContainer
        {
            HScrollEnabled = false,
            ReturnMeasure = true,
            SetWidth = SentWidth,
            MaxHeight = SentHeight,
            Children = { list },
        };
        _sentList = new Popup { Children = { new PanelContainer { StyleClasses = { "BorderedWindowPanel" }, Children = { scroll } } } };
        UserInterfaceManager.ModalRoot.AddChild(_sentList);
        _sentList.Open(UIBox2.FromDimensions(_sentButton.GlobalPosition + new Vector2(0, _sentButton.Height), Vector2.One));
    }

    /// <summary>A sent message's line in the list: where it went and its first line.</summary>
    public static string SentLabel(WGComposerSent sent)
    {
        var text = sent.Text.Trim();
        var end = text.IndexOf('\n');
        return Loc.GetString("wg-chat-compose-sent-entry",
            ("channel", sent.Channel),
            ("line", (end < 0 ? text : text[..end]).TrimEnd()));
    }

    /// <summary>
    /// Puts a sent message back in the editor, after what is there. The channel stays the one picked now; the message
    /// goes nowhere until it is sent.
    /// </summary>
    public void PickSent(int index)
    {
        _sentList?.Close();
        if (index < 0 || index >= _chat.WgComposerSent.Count)
            return;

        Adopt(false, _chat.WgComposerSent[index].Text);
        // The list's button took the focus when it was clicked.
        _text.GrabKeyboardFocus();
    }

    private void RememberSent()
    {
        // A ghost's Local went to dead chat, even from a composer opened while alive.
        var channel = _chat.MapLocalIfGhost(EffectiveChannel(Text, out _, out _, out var radio));
        _chat.WgRememberComposed(new WGComposerSent(Text, _subtle ? ReachName(_reach) : ChannelName(channel, radio)));
    }

    private void CloseSent()
    {
        _sentList?.Close();
        _sentList?.Orphan();
        _sentList = null;
    }
}
