using Content.Client._WG.Ghost;
using Content.Client.Options.UI;
using Content.Shared._WG.Ghost;

namespace Content.Client._WG.Options.UI.Tabs;

/// <summary>The Ghost Menu section of the Wolfgate Interface tab: the same settings as behind the menu's own gear.</summary>
public sealed partial class WGInterfaceTab
{
    private void WgAddGhostMenuOptions()
    {
        Control.AddOptionPercentSlider(WGGhostMenuCVars.TextScale, GhostMenuTextSlider, GhostOrbitLook.MinTextScale, GhostOrbitLook.MaxTextScale);
        Control.AddOptionSlider(WGGhostMenuCVars.IconSize, GhostMenuIconSlider, GhostOrbitLook.MinIcon, GhostOrbitLook.MaxIcon);
        Control.AddOptionSlider(WGGhostMenuCVars.Spacing, GhostMenuSpacingSlider, 0, GhostOrbitLook.MaxSpacing);
        Control.AddOptionSlider(WGGhostMenuCVars.ListColumns, GhostMenuColumnsSlider, 1, GhostOrbitLook.MaxColumns);
        Control.AddOptionDropDown(WGGhostMenuCVars.AfterWarp, GhostMenuAfterWarpDropDown,
            WgGhostMenuChoices("wg-ghost-menu-after-warp", GhostOrbitSettings.AfterWarpNames));
        Control.AddOptionCheckBox(WGGhostMenuCVars.KeepOpen, GhostMenuKeepOpenCheckBox);
        Control.AddOptionDropDown(WGGhostMenuCVars.Next, GhostMenuNextDropDown,
            WgGhostMenuChoices("wg-ghost-menu-next", GhostOrbitSettings.NextNames));
        Control.AddOptionDropDown(WGGhostMenuCVars.Planets, GhostMenuPlanetsDropDown,
            WgGhostMenuChoices("wg-ghost-menu-planets", GhostOrbitSettings.PlanetNames));
    }

    private static List<OptionDropDownCVar<int>.ValueOption> WgGhostMenuChoices(string name, string[] choices)
    {
        var options = new List<OptionDropDownCVar<int>.ValueOption>();
        for (var i = 0; i < choices.Length; i++)
        {
            options.Add(new(i, Loc.GetString($"{name}-{choices[i]}")));
        }

        return options;
    }
}
