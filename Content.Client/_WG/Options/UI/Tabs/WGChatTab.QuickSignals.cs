using Content.Client.Options.UI;
using Content.Shared._WG.QuickSignals;

namespace Content.Client._WG.Options.UI.Tabs;

/// <summary>The Quick signals section of the Wolfgate Chat tab.</summary>
public sealed partial class WGChatTab
{
    private void WgAddQuickSignalOptions()
    {
        Control.AddOptionCheckBox(WGQuickSignalCVars.Receive, QuickSignalsReceiveCheckBox);
        Control.AddOptionDropDown(
            WGQuickSignalCVars.Place,
            QuickSignalsPlaceDropDown,
            new List<OptionDropDownCVar<int>.ValueOption>
            {
                new((int) WGQuickSignalPlace.Top, Loc.GetString("ui-options-wg-quick-signals-place-top")),
                new((int) WGQuickSignalPlace.Hands, Loc.GetString("ui-options-wg-quick-signals-place-hands")),
                new((int) WGQuickSignalPlace.Chat, Loc.GetString("ui-options-wg-quick-signals-place-chat")),
            });
        Control.AddOptionCheckBox(WGQuickSignalCVars.Sound, QuickSignalsSoundCheckBox);
        Control.AddOptionCheckBox(WGQuickSignalCVars.Chat, QuickSignalsChatCheckBox);
    }
}
