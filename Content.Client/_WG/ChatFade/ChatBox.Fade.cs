using Robust.Client.UserInterface.Controls;

namespace Content.Client.UserInterface.Systems.Chat.Widgets;

// What the chat window's fade needs from a chat box; see Content.Client/_WG/ChatFade.
public partial class ChatBox
{
    /// <summary>The log of chat lines.</summary>
    public OutputPanel WgLog => Contents;

    /// <summary>A line was just added at the end of <see cref="WgLog"/>.</summary>
    public event Action? WgEntryAdded;

    private void WgRaiseEntryAdded()
    {
        WgEntryAdded?.Invoke();
    }
}
