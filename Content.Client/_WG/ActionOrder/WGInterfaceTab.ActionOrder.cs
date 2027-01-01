using Content.Client.UserInterface.Systems.Actions;
using Content.Shared._WG.ActionOrder;
using Robust.Client.UserInterface;

namespace Content.Client._WG.Options.UI.Tabs;

/// <summary>The action bar layout settings in the Interface section of the Wolfgate Interface tab.</summary>
public sealed partial class WGInterfaceTab
{
    private void WgAddActionOrderOptions()
    {
        Control.AddOptionCheckBox(WGActionOrderCVars.Remember, RememberActionLayoutCheckBox);
        ResetActionLayoutButton.OnConfirmed += _ =>
            UserInterfaceManager.GetUIController<ActionUIController>().WgResetLayout();
    }
}
