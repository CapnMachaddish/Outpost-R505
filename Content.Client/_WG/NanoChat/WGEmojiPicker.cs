using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.NanoChat;

/// <summary>A small grid of emoji that ColoTalk's input and the chat input (for LOOC and OOC) take (#982).</summary>
public sealed class WGEmojiPicker : Popup
{
    /// <summary>The emoji on offer. All are pictographs, which game chat other than LOOC and OOC strips.</summary>
    public static readonly string[] Emoji =
    {
        "😀", "😂", "😊", "😍", "😎", "😉", "😢", "😭",
        "😡", "😮", "🤔", "😴", "👍", "👎", "👋", "🙏",
        "👀", "💙", "💀", "🔥", "🎉", "🍺", "🚀", "💰",
    };

    /// <summary>What the button that opens the picker shows.</summary>
    public const string ButtonGlyph = "🙂";

    public const float PickerWidth = 8 * 34;
    public const float PickerHeight = 3 * 34 + 8;

    /// <summary>Raised with the emoji picked; the picker closes itself.</summary>
    public event Action<string>? OnPicked;

    public WGEmojiPicker()
    {
        var grid = new GridContainer { Columns = 8 };
        var font = WGEmojiFontSystem.Stack(16);
        foreach (var emoji in Emoji)
        {
            var button = new Button { Text = emoji, MinSize = new System.Numerics.Vector2(32, 32) };
            button.Label.FontOverride = font;
            button.OnPressed += _ =>
            {
                OnPicked?.Invoke(emoji);
                Close();
            };
            grid.AddChild(button);
        }

        var panel = new PanelContainer { StyleClasses = { "BackgroundDark" } };
        panel.AddChild(grid);
        AddChild(panel);
        OnPopupHide += Orphan;
    }
}
