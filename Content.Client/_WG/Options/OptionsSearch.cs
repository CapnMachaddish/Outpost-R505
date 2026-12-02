using Content.Client.Options.UI;
using Content.Client.Options.UI.Tabs;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Options;

/// <summary>
/// Filters every tab of the options window by setting name, hiding tabs with nothing left. Tabs that are tab
/// containers themselves (the SS14 and Wolfgate master pages) are searched the same way, one level down.
/// </summary>
public sealed class OptionsSearch
{
    private readonly TabContainer _tabs;
    private readonly HashSet<Control> _hidden = new();
    private readonly HashSet<Control> _hiddenTabs = new();

    public OptionsSearch(TabContainer tabs)
    {
        _tabs = tabs;
    }

    /// <summary>
    /// Shows the settings whose text contains <paramref name="query"/> and the headers above them; a matching header
    /// or tab title keeps its whole section or tab. In each container whose current tab has no match, switches to the
    /// first tab with one. Returns whether anything matched. An empty query restores everything.
    /// </summary>
    public bool Filter(string query)
    {
        query = query.Trim();
        Restore();

        var all = query.Length == 0;
        var any = FilterTabs(_tabs, query, all);

        if (all)
            return true;

        if (!any)
        {
            // Nothing matched: keep the tab strips so the window isn't left without one.
            RestoreTabs();
            return false;
        }

        return true;
    }

    /// <summary>
    /// Filters the tabs of <paramref name="tabs"/>, hiding those with no match, and returns whether any matched.
    /// With <paramref name="all"/> it only resets what isn't tracked, such as the keybind rows.
    /// </summary>
    private bool FilterTabs(TabContainer tabs, string query, bool all)
    {
        // TabContainer only rebuilds its tab strip on a measure, and changing a tab's visibility doesn't trigger one.
        tabs.InvalidateMeasure();

        var firstMatch = -1;

        for (var i = 0; i < tabs.ChildCount; i++)
        {
            var tab = tabs.GetChild(i);

            // Hidden by its owner, such as the admin tab for players.
            if (!tabs.GetTabVisible(i))
                continue;

            var titleHit = all || Contains(tabs.GetActualTabTitle(i), query);
            bool hit;

            switch (tab)
            {
                case KeyRebindTab keys:
                    hit = keys.FindControl<BoxContainer>("KeybindsContainer") is { } binds
                          && KeybindSearch.Filter(binds, titleHit ? string.Empty : query) || titleHit;
                    break;
                case TabContainer inner when titleHit:
                    FilterTabs(inner, string.Empty, true);
                    hit = true;
                    break;
                case TabContainer inner:
                    hit = FilterTabs(inner, query, false);
                    break;
                default:
                    hit = titleHit || FilterChildren(tab, query);
                    break;
            }

            if (!hit)
                HideTab(tab);
            else if (firstMatch < 0)
                firstMatch = i;
        }

        if (firstMatch >= 0 && _hiddenTabs.Contains(tabs.GetChild(tabs.CurrentTab)))
            tabs.CurrentTab = firstMatch;

        return firstMatch >= 0;
    }

    /// <summary>Whether a tab is hidden only because the current search has no match in it.</summary>
    public bool HiddenBySearch(Control tab)
    {
        return _hiddenTabs.Contains(tab);
    }

    private void Restore()
    {
        foreach (var control in _hidden)
        {
            control.Visible = true;
        }

        _hidden.Clear();
        RestoreTabs();
    }

    private void RestoreTabs()
    {
        foreach (var tab in _hiddenTabs)
        {
            TabContainer.SetTabVisible(tab, true);
            tab.Parent?.InvalidateMeasure();
        }

        _hiddenTabs.Clear();
    }

    private void HideTab(Control tab)
    {
        TabContainer.SetTabVisible(tab, false);
        _hiddenTabs.Add(tab);
    }

    /// <summary>
    /// Hides the children of <paramref name="container"/> that don't match. A section header (a key-text label) that
    /// matches keeps every sibling up to the next header. Returns whether any child is left shown.
    /// </summary>
    private bool FilterChildren(Control container, string query)
    {
        var any = false;
        Control? header = null;
        var headerHit = false;
        var sectionShown = false;

        foreach (var child in container.Children)
        {
            // Hidden by the tab itself, or the apply/save strip, which stays put.
            if (!child.Visible || child is OptionsTabControlRow or StripeBack)
                continue;

            if (child is Label label && label.HasStyleClass(StyleNano.StyleClassLabelKeyText))
            {
                CloseSection(header, headerHit || sectionShown);
                header = child;
                headerHit = Contains(label.Text, query);
                sectionShown = false;
                any |= headerHit;
                continue;
            }

            bool shown;
            if (headerHit)
                shown = true;
            else if (child is BoxContainer or ScrollContainer or PanelContainer)
                shown = FilterChildren(child, query);
            else
                shown = Matches(child, query);

            if (!shown)
                Hide(child);

            sectionShown |= shown;
            any |= shown;
        }

        CloseSection(header, headerHit || sectionShown);
        return any;
    }

    private void CloseSection(Control? header, bool shown)
    {
        if (header != null && !shown)
            Hide(header);
    }

    private void Hide(Control control)
    {
        control.Visible = false;
        _hidden.Add(control);
    }

    /// <summary>Whether any label or checkbox text inside <paramref name="control"/> contains the query.</summary>
    private static bool Matches(Control control, string query)
    {
        switch (control)
        {
            case Label label when Contains(label.Text, query):
            case CheckBox box when Contains(box.Text, query):
                return true;
        }

        foreach (var child in control.Children)
        {
            if (Matches(child, query))
                return true;
        }

        return false;
    }

    private static bool Contains(string? text, string query)
    {
        return text?.Contains(query, StringComparison.OrdinalIgnoreCase) == true;
    }
}
