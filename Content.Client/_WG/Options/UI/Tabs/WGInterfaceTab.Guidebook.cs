using Content.Client._WG.Guidebook.Settings;
using Content.Client._WG.LoreBook;
using Content.Client.Options.UI;
using Content.Client.UserInterface.Systems.Guidebook;
using Content.Shared._WG.Guidebook;
using Content.Shared.Guidebook;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Options.UI.Tabs;

/// <summary>The Guidebook section of the Wolfgate Interface tab: the same settings as the guidebook's own settings window.</summary>
public sealed partial class WGInterfaceTab
{
    private void WgAddGuidebookOptions()
    {
        Control.AddOptionCheckBox(WGGuidebookSettingsCVars.HoverPreviews, GuidebookHoverPreviewsCheckBox);

        // Built here rather than in the XAML, placed right under the hover previews box.
        var autoLinks = new CheckBox { Text = Loc.GetString("wg-guidebook-settings-auto-links") };
        if (GuidebookHoverPreviewsCheckBox.Parent is { } options)
        {
            options.AddChild(autoLinks);
            autoLinks.SetPositionInParent(GuidebookHoverPreviewsCheckBox.GetPositionInParent() + 1);
        }

        Control.AddOptionCheckBox(WGGuidebookSettingsCVars.AutoLinks, autoLinks);
        Control.AddOptionPercentSlider(
            WGGuidebookSettingsCVars.TextScale,
            GuidebookTextScaleSlider,
            WGGuidebookSettingsCVars.MinTextScale,
            WGGuidebookSettingsCVars.MaxTextScale);

        var starts = new List<OptionDropDownCVar<string>.ValueOption>();
        foreach (var start in WGGuideSettings.StartPages)
        {
            starts.Add(new(start, Loc.GetString($"wg-guidebook-settings-start-{start}")));
        }

        Control.AddOptionDropDown(WGGuidebookSettingsCVars.StartPage, GuidebookStartPageDropDown, starts);
        Control.AddOptionSlider(
            WGGuidebookSettingsCVars.TreeDepth,
            GuidebookTreeDepthSlider,
            0,
            WGGuidebookSettingsCVars.MaxTreeDepth,
            (_, value) => Loc.GetString("wg-guidebook-settings-tree-depth-value", ("depth", value)));
        Control.AddOptionCheckBox(WGGuidebookSettingsCVars.AutoOpenNewPlayers, GuidebookAutoOpenCheckBox);

        var ui = IoCManager.Resolve<IUserInterfaceManager>();
        var sections = ui.GetUIController<GuidebookUIController>().WGWindow?.SectionRoots;
        var prototypes = IoCManager.Resolve<IPrototypeManager>();

        // The options menu can be built with no entity systems running, such as before connecting.
        var stock = new List<ProtoId<GuideEntryPrototype>>();
        if (IoCManager.Resolve<IEntityManager>().TrySystem<WGLoreBookSystem>(out var lore))
            stock = WGGuideSettings.StockSections(prototypes, lore, ui);

        Control.AddOption(new WGGuideHiddenSectionsOption(
            Control,
            IoCManager.Resolve<IConfigurationManager>(),
            prototypes,
            GuidebookHiddenSectionsBox,
            sections is { Count: > 0 } ? sections : stock));
    }
}
