using Content.Client.Options.UI;
using Content.Shared._WG.ChatFormatting;

namespace Content.Client._WG.Options.UI.Tabs;

/// <summary>The styled chat options of the Wolfgate Chat tab: how much of players' styling shows, lightening dark colours, and voice colours on the radio.</summary>
public sealed partial class WGChatTab
{
    private void WgAddChatStyleOptions()
    {
        Control.AddOptionDropDown(
            WGChatStyleCVars.Shown,
            ChatStyleDropDown,
            new List<OptionDropDownCVar<int>.ValueOption>
            {
                new((int) WGChatStyleMode.Full, Loc.GetString("ui-options-wg-chat-style-full")),
                new((int) WGChatStyleMode.ColorsOnly, Loc.GetString("ui-options-wg-chat-style-colors")),
                new((int) WGChatStyleMode.Off, Loc.GetString("ui-options-wg-chat-style-off")),
            });
        Control.AddOptionPercentSlider(WGChatStyleCVars.Brightness, ChatStyleBrightnessSlider);
        Control.AddOptionCheckBox(WGChatStyleCVars.RadioVoice, ChatStyleRadioVoiceCheckBox);
    }
}
