using Content.Client.Stylesheets;
using Content.Shared._WG.RaceRodentia.Cheeks;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Inventory;

public sealed partial class StrippableBoundUserInterface
{
    /// <summary>
    /// Offers a look into the cheeks of whoever has them, full or empty. Returns how many rows the window grows by.
    /// </summary>
    private int WGAddCheeksButton()
    {
        if (_strippingMenu == null || !EntMan.HasComponent<WGCheeksComponent>(Owner))
            return 0;

        var button = new Button
        {
            Text = Loc.GetString("wg-rodentia-cheeks-strip"),
            ToolTip = Loc.GetString("wg-rodentia-cheeks-strip-tooltip"),
            StyleClasses = { StyleBase.ButtonOpenRight },
        };
        button.OnPressed += _ => SendMessage(new WGCheeksSearchMessage());
        _strippingMenu.SnareContainer.AddChild(button);
        return 1;
    }
}
