using Content.Client.Options.UI;
using Content.Shared._WG.ChatInput;
using Content.Shared._WG.Ghost;
using Content.Shared._WG.Subtle;

namespace Content.Client._WG.Options.UI.Tabs;

/// <summary>The Chat input section of the Wolfgate Chat tab: the characters-left count, Escape, and what a ghost hears.</summary>
public sealed partial class WGChatTab
{
    private void WgAddChatInputOptions()
    {
        Control.AddOptionDropDown(
            WGChatInputCVars.ShowRemaining,
            ShowRemainingDropDown,
            new List<OptionDropDownCVar<int>.ValueOption>
            {
                new((int) WGChatRemainingMode.BelowFifth, Loc.GetString("ui-options-wg-chat-show-remaining-low")),
                new((int) WGChatRemainingMode.Always, Loc.GetString("ui-options-wg-chat-show-remaining-always")),
                new((int) WGChatRemainingMode.Never, Loc.GetString("ui-options-wg-chat-show-remaining-never")),
            });
        Control.AddOptionCheckBox(WGChatInputCVars.EscapeClears, EscapeClearsCheckBox);
        Control.AddOptionCheckBox(WGGhostHearingCVars.HearAll, GhostHearAllCheckBox);
        Control.AddOptionCheckBox(WGSubtleCVars.GhostHideSubtle, GhostHideSubtleCheckBox);
    }
}
