using Content.Shared._WG.ChatFade;
using Content.Shared.CCVar;

namespace Content.Client._WG.Options.UI.Tabs;

/// <summary>The Chat window section of the Wolfgate Chat tab: how solid the chat window is, and its fading.</summary>
public sealed partial class WGChatTab
{
    private void WgAddChatWindowOptions()
    {
        // The stock opacity setting, shown here too so everything about the chat window is in one place.
        Control.AddOptionPercentSlider(CCVars.ChatWindowOpacity, ChatWindowOpacitySlider);
        Control.AddOptionCheckBox(WGChatFadeCVars.FadeBackground, ChatFadeBackgroundCheckBox);
        Control.AddOptionCheckBox(WGChatFadeCVars.FadeAll, ChatFadeAllCheckBox);
    }
}
