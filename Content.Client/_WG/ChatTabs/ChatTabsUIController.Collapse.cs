using Content.Client.UserInterface.Systems.Chat.Controls;
using Content.Client.UserInterface.Systems.Chat.Widgets;
using Robust.Client.Input;
using Content.Shared._WG.ChatTabs;
using Robust.Shared.Input.Binding;
using Robust.Shared.Timing;

namespace Content.Client._WG.ChatTabs;

// Collapsing the floating chat window to its tab bar and input line.
public sealed partial class ChatTabsUIController
{
    [Dependency] private IInputManager _input = default!;

    /// <summary>Whether the player has collapsed the chat window. Only the floating chat box acts on it.</summary>
    public bool Collapsed { get; private set; }

    /// <summary><see cref="Collapsed"/> changed.</summary>
    public event Action? CollapsedChanged;

    private void InitializeCollapse()
    {
        _input.SetInputCommand(WGChatTabsKeys.WGToggleChatCollapse,
            InputCmdHandler.FromDelegate(_ => ToggleCollapsedFromKey()));
    }

    public override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        // The screen sets the saved chat size as it loads, after the chat box has entered the tree.
        UIManager.ActiveScreen?.GetWidget<ResizableChatBox>()?.WgKeepFit();
    }

    /// <summary>Collapses the chat window or opens it again.</summary>
    public void SetCollapsed(bool collapsed)
    {
        if (Collapsed == collapsed)
            return;

        Collapsed = collapsed;

        // Opened again, the selected tab's messages are on show.
        if (!collapsed && ClearSelectedUnseen())
            UnreadChanged?.Invoke();

        CollapsedChanged?.Invoke();
    }

    public void ToggleCollapsed()
    {
        SetCollapsed(!Collapsed);
    }

    /// <summary>
    /// The key does nothing where there is no log to hide, with no floating chat box or with the log popped out, so the
    /// state isn't changed unseen.
    /// </summary>
    private void ToggleCollapsedFromKey()
    {
        if (UIManager.ActiveScreen?.GetWidget<ResizableChatBox>() is { WgCanCollapse: true, WgLogPoppedOut: false })
            ToggleCollapsed();
    }

    /// <summary>Whether a chat box has its log hidden by the collapse, so new messages on the selected tab go unseen.</summary>
    private bool LogHidden()
    {
        if (!Collapsed)
            return false;

        // A chat box off the screen keeps its state, but shows nothing either way.
        foreach (var chat in _chat.Chats)
        {
            if (chat.WgCollapsed && chat.IsInsideTree)
                return true;
        }

        return false;
    }

    /// <summary>Forgets the unseen messages on the selected tab's channels; true when there were any.</summary>
    private bool ClearSelectedUnseen()
    {
        var cleared = false;
        foreach (var channel in ChannelFilterPopup.WgChannels)
        {
            if ((SelectedTab.Channels & channel) != 0)
                cleared |= _unseen.Remove(channel);
        }

        return cleared;
    }
}
