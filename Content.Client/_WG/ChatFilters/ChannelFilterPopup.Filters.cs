using Content.Client._WG.ChatFilters;
using Content.Client._WG.ChatTabs;

namespace Content.Client.UserInterface.Systems.Chat.Controls;

// The chat filters stand where the highlight keyword box was; see Content.Client/_WG/ChatFilters.
public sealed partial class ChannelFilterPopup
{
    /// <summary>The chat filters shown beside the channel checkboxes.</summary>
    public WGChatFilterPanel WgFilters { get; private set; } = default!;

    /// <summary>Hides the old keyword box and its Save button, and puts the chat filters in their place.</summary>
    private void WgBuildFilters()
    {
        foreach (var child in HighlightsVBox.Children)
        {
            child.Visible = false;
        }

        WgFilters = new WGChatFilterPanel();
        HighlightsVBox.AddChild(WgFilters);
        HighlightsVBox.AddChild(new WGMutedSpeakersPanel());
        HighlightsVBox.Margin = new Thickness(8, 10);

        // The job, company or ship may have changed since the popup was last open.
        OnVisibilityChanged += _ =>
        {
            if (Visible)
                UserInterfaceManager.GetUIController<WGChatFiltersUIController>().RefreshIdentity();
        };
    }
}
