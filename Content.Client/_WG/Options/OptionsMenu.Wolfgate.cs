using Content.Client._WG.Options;
using Content.Client.Options.UI.Tabs;
using Content.Client.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Options.UI;

/// <summary>The SS14 and Wolfgate master tabs of the options window, and the search bar that spans both.</summary>
public sealed partial class OptionsMenu
{
    /// <summary>Master page holding the stock SS14 tabs.</summary>
    public const int WgStockPage = 0;

    /// <summary>Master page holding the Wolfgate tabs.</summary>
    public const int WgWolfgatePage = 1;

    private OptionsSearch _wgSearch = default!;

    private void WgInitialize()
    {
        WgMaster.SetTabTitle(WgStockPage, Loc.GetString("wg-options-master-ss14"));
        WgMaster.SetTabTitle(WgWolfgatePage, Loc.GetString("wg-options-master-wolfgate"));
        // Each page draws its own tab panel.
        WgMaster.PanelStyleBoxOverride = new StyleBoxEmpty();
        WgMasterStrip.Bind(WgMaster);

        _wgSearch = new OptionsSearch(WgMaster);
        WgSearchBar.OnTextChanged += args => WgFilter(args.Text);
    }

    /// <summary>Shows a stock SS14 tab, as the <c>options</c> command does.</summary>
    public void WgShowStockTab(int tab)
    {
        WgClearSearch();
        WgMaster.CurrentTab = WgStockPage;
        Tabs.CurrentTab = tab;
    }

    /// <summary>Shows one of the Wolfgate tabs, such as <see cref="ConsentTabIndex"/>.</summary>
    public void WgShowWolfgateTab(int tab)
    {
        WgClearSearch();
        WgMaster.CurrentTab = WgWolfgatePage;
        WolfgateTabs.CurrentTab = tab;
    }

    /// <summary>Every named setting in the window, in the order shown, for links to them.</summary>
    public List<WGOptionsSetting> WgSettings()
    {
        var found = new List<WGOptionsSetting>();
        WgCollectTabs(WgMaster, string.Empty, string.Empty, found);
        return found;
    }

    /// <summary>Shows one setting: its tab, with the search narrowed to its text. False if there is no such setting.</summary>
    public bool WgShowSetting(string key)
    {
        WGOptionsSetting? setting = null;
        foreach (var candidate in WgSettings())
        {
            if (candidate.Key != key)
                continue;

            setting = candidate;
            break;
        }

        if (setting is not { } shown)
            return false;

        WgSearchBar.Text = shown.Label;
        WgFilter(shown.Label);

        // The search turns to the first tab with a match, which may not be the setting's own.
        TabContainer tabs = WgMaster;
        foreach (var name in key.Split('.'))
        {
            var index = WgTabIndex(tabs, name);
            if (index < 0)
                return false;

            tabs.CurrentTab = index;
            if (tabs.GetChild(index) is not TabContainer inner)
                break;

            tabs = inner;
        }

        return true;
    }

    private void WgCollectTabs(TabContainer tabs, string key, string path, List<WGOptionsSetting> found)
    {
        for (var i = 0; i < tabs.ChildCount; i++)
        {
            var tab = tabs.GetChild(i);

            // Skips tabs the window hides itself, such as the admin tab for players, but not those the search hides.
            if (string.IsNullOrEmpty(tab.Name) || tab is KeyRebindTab
                || !tabs.GetTabVisible(i) && !_wgSearch.HiddenBySearch(tab))
                continue;

            var tabKey = WgJoinKey(key, tab.Name);
            var tabPath = WgJoinPath(path, tabs.GetActualTabTitle(i));
            if (tab is TabContainer inner)
            {
                WgCollectTabs(inner, tabKey, tabPath, found);
                continue;
            }

            string? section = null;
            WgCollectSettings(tab, tabKey, tabPath, ref section, found);
        }
    }

    /// <summary>Settings under a tab, depth first; a section header names the settings after it.</summary>
    private static void WgCollectSettings(Control control, string key, string path, ref string? section, List<WGOptionsSetting> found)
    {
        foreach (var child in control.Children)
        {
            if (child is Label header && header.HasStyleClass(StyleNano.StyleClassLabelKeyText))
            {
                section = header.Text;
                continue;
            }

            var text = child switch
            {
                CheckBox box => box.Text,
                OptionSlider slider => slider.Title,
                OptionDropDown dropDown => dropDown.Title,
                OptionColorSlider color => color.Title,
                _ => null,
            };

            if (text == null)
            {
                if (child is not OptionsTabControlRow)
                    WgCollectSettings(child, key, path, ref section, found);
                continue;
            }

            if (!string.IsNullOrEmpty(child.Name) && !string.IsNullOrWhiteSpace(text))
                found.Add(new WGOptionsSetting(WgJoinKey(key, child.Name), section == null ? path : WgJoinPath(path, section), text));
        }
    }

    private static int WgTabIndex(TabContainer tabs, string name)
    {
        for (var i = 0; i < tabs.ChildCount; i++)
        {
            if (tabs.GetChild(i).Name == name)
                return i;
        }

        return -1;
    }

    private static string WgJoinKey(string key, string name)
    {
        return key.Length == 0 ? name : $"{key}.{name}";
    }

    private static string WgJoinPath(string path, string? title)
    {
        if (string.IsNullOrEmpty(title))
            return path;

        return path.Length == 0 ? title : Loc.GetString("wg-options-setting-path", ("path", path), ("title", title));
    }

    private void WgFilter(string query)
    {
        WgSearchEmpty.Visible = !_wgSearch.Filter(query);
        WgMasterStrip.Refresh(query.Trim().Length > 0 && !WgSearchEmpty.Visible);
    }

    private void WgClearSearch()
    {
        if (WgSearchBar.Text.Length == 0)
            return;

        WgSearchBar.Text = string.Empty;
        WgFilter(string.Empty);
    }
}
