using Content.Client._WG.NanoChat;
using Content.Client.Stylesheets;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Robust.Client.UserInterface.StylesheetHelpers;

namespace Content.Client._WG.Stylesheets;

public sealed partial class StyleWolfgate
{
    /// <summary>A text input that shows emoji: ColoTalk's message box (#982).</summary>
    public const string StyleClassEmojiInput = "WGEmojiInput";

    /// <summary>Gives ColoTalk's input, its animated messages and the chat input the base font with emoji behind it.</summary>
    private StyleRule[] EmojiRules()
    {
        var font = WGEmojiFontSystem.Stack(_resCache, 12);
        return new StyleRule[]
        {
            Element<LineEdit>().Class(StyleClassEmojiInput)
                .Prop("font", font),
            Element<NanoChatEffectText>()
                .Prop("font", font),
            // LOOC and OOC take emoji, so the chat input shows them too.
            Element<TextEdit>().Class(StyleNano.StyleClassChatLineEdit)
                .Prop("font", font),
        };
    }
}
