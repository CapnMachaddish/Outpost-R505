using Content.Client.Options.UI;
using Content.Shared._WG.ShipBody;

namespace Content.Client._WG.Options.UI.Tabs;

public sealed partial class WGAccessibilityTab
{
    /// <summary>What a player sees of ships that speak with their lamps, doors and hull.</summary>
    private void WgAddShipBodyOptions()
    {
        Control.AddOptionDropDown(
            WGShipBodyCVars.View,
            ShipGesturesDropDown,
            new List<OptionDropDownCVar<int>.ValueOption>
            {
                new((int) WGShipGestureView.Full, Loc.GetString("ui-options-wg-ship-gestures-full")),
                new((int) WGShipGestureView.SlowFades, Loc.GetString("ui-options-wg-ship-gestures-slow")),
                new((int) WGShipGestureView.WordsOnly, Loc.GetString("ui-options-wg-ship-gestures-words-only")),
                new((int) WGShipGestureView.Off, Loc.GetString("ui-options-wg-ship-gestures-off")),
            });
        Control.AddOptionDropDown(
            WGShipBodyCVars.ReflexView,
            ShipReflexesDropDown,
            new List<OptionDropDownCVar<int>.ValueOption>
            {
                new((int) WGShipReflexView.Full, Loc.GetString("ui-options-wg-ship-reflexes-full")),
                new((int) WGShipReflexView.Quiet, Loc.GetString("ui-options-wg-ship-reflexes-quiet")),
                new((int) WGShipReflexView.Off, Loc.GetString("ui-options-wg-ship-reflexes-off")),
            });
        Control.AddOptionCheckBox(WGShipBodyCVars.Words, ShipWordsCheckBox);
    }
}
