using Content.Shared._WG.ChatPortraits;

namespace Content.Client._WG.Options.UI.Tabs;

/// <summary>The headshots in chat option of the Wolfgate Chat tab.</summary>
public sealed partial class WGChatTab
{
    private void WgAddChatPortraitOptions()
    {
        Control.AddOptionCheckBox(WGChatPortraitCVars.Enabled, ChatPortraitsCheckBox);
    }
}
