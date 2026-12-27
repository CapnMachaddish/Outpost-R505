using System.Linq;
using System.Numerics;
using Content.Shared._WG.CCVar;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Lobby.UI;

public sealed partial class HumanoidProfileEditor
{
    /// <summary>Robust uses one colour for all tab titles. Keep the native pages and use a wrapping button strip.</summary>
    private void RefreshCreatorTabs()
    {
        var adult = WolfgateCVars.AllowsAnatomy(_cfgManager);
        var index = GenitalsTab.GetPositionInParent();
        if (!adult && TabContainer.CurrentTab == index)
            TabContainer.CurrentTab = 0;

        TabContainer.SetTabVisible(index, adult);
        if (adult && TabContainer.TabsVisible)
            ForgetTabHeight();

        TabContainer.TabsVisible = !adult;
        CreatorTabStrip.Visible = adult;
        CreatorTabStrip.RemoveAllChildren();
        if (!adult)
            return;

        var group = new ButtonGroup();
        for (var i = 0; i < TabContainer.ChildCount; i++)
        {
            if (!TabContainer.GetTabVisible(i))
                continue;

            var page = i;
            var button = new Button
            {
                Name = i == index ? "NsfwTabButton" : $"CreatorPage{i}",
                Text = TabContainer.GetActualTabTitle(i),
                ToggleMode = true,
                Group = group,
                Pressed = TabContainer.CurrentTab == i,
                StyleClasses = { "CreatorToggle" },
            };
            if (i == index)
                button.Modulate = Color.FromHex("#FF93B9");

            button.OnPressed += _ => TabContainer.CurrentTab = page;
            CreatorTabStrip.AddChild(button);
        }
    }

    /// <summary>
    /// Has the native tabs measured with none shown. Once hidden, they keep the room they last took, which would stay
    /// empty under the strip. A window measures the creator as it opens, before the creator hides them.
    /// </summary>
    private void ForgetTabHeight()
    {
        var shown = TabContainer.Children.Where(page => TabContainer.GetTabVisible(page)).ToList();
        foreach (var page in shown)
        {
            TabContainer.SetTabVisible(page, false);
        }

        TabContainer.InvalidateMeasure();
        TabContainer.Measure(Vector2.Max(TabContainer.Size, new Vector2(500, 500)));
        foreach (var page in shown)
        {
            TabContainer.SetTabVisible(page, true);
        }
    }

    private void OnCreatorTabChanged(int index)
    {
        if (CreatorTabStrip.Visible && index < CreatorTabStrip.ChildCount)
            ((Button) CreatorTabStrip.GetChild(index)).Pressed = true;
    }

    private void OnAdultFlag(bool value)
    {
        RefreshCreatorTabs();
        UpdateInnateOrgans();
    }

    private void WatchAdultFlags()
    {
        _cfgManager.OnValueChanged(WolfgateCVars.IntimacyNsfwEnabled, OnAdultFlag);
        _cfgManager.OnValueChanged(WolfgateCVars.AnatomyEnabled, OnAdultFlag);
        _cfgManager.OnValueChanged(WolfgateCVars.IntimacyEnabled, OnAdultFlag);
        RefreshCreatorTabs();
    }

    private void UnwatchAdultFlags()
    {
        _cfgManager.UnsubValueChanged(WolfgateCVars.IntimacyNsfwEnabled, OnAdultFlag);
        _cfgManager.UnsubValueChanged(WolfgateCVars.AnatomyEnabled, OnAdultFlag);
        _cfgManager.UnsubValueChanged(WolfgateCVars.IntimacyEnabled, OnAdultFlag);
    }
}
