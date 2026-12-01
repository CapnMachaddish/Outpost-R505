namespace Content.Client.UserInterface.Systems.Chat.Widgets;

public sealed partial class ResizableChatBox
{
    private bool _wgCockpitDocked;

    /// <summary>The cockpit owns this chat's bounds while retaining its input and history; undocking re-clamps it.</summary>
    public bool WgCockpitDocked
    {
        get => _wgCockpitDocked;
        set
        {
            if (_wgCockpitDocked == value)
                return;
            _wgCockpitDocked = value;
            if (!value)
                ClampAfterDelay();

            // The cockpit shows the log even while the chat is collapsed, and the box fits itself again as it leaves
            // (Content.Client/_WG/ChatTabs).
            WgApplyCollapse();
            WgFit();
        }
    }
}
