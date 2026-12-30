using System.Numerics;
using Content.Client._WG.UserInterface.Wheels;
using Content.Client.UserInterface.Controls;
using Content.Shared._WG.Modsuits.RadialSelector;
using JetBrains.Annotations;

namespace Content.Client._WG.Modsuits.RadialSelector;

/// <summary>Radial menu used by MODsuit modules with several deployable tools and by the AI's hologram picker.</summary>
[UsedImplicitly]
public sealed partial class RadialSelectorMenuBUI(EntityUid owner, Enum uiKey)
    : BasedRadialSelectorMenuBUI(owner, uiKey)
{
    private readonly RadialMenu _menu = new()
    {
        HorizontalExpand = true,
        VerticalExpand = true,
        // Room for the outer ring, so that all of it stays on the screen.
        MinSize = new Vector2(450, 450),
        BackButtonStyleClass = "RadialMenuBackButton",
        CloseButtonStyleClass = "RadialMenuCloseButton"
    };

    protected override void Open()
    {
        base.Open();
        _menu.OnClose += Close;

        WGWheelPlacement.Open(_menu, Owner);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is not RadialSelectorState radialSelectorState)
            return;

        ClearExistingContainers(_menu);
        CreateMenu(radialSelectorState.Entries, _menu);
        // The state comes after the menu has opened.
        if (radialSelectorState.OpenCentered)
            _menu.RecenterWindow(new Vector2(0.5f, 0.5f));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
            _menu.Dispose();
    }
}
