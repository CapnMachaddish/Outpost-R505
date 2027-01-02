using Content.Client._WG.PlayerPanel;
using Content.Shared._WG.Wolfden.Panel;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Wolfden.Panel.Tabs;

/// <summary>One tab about the zone that is open.</summary>
public abstract class WGDenZoneTab : ScrollContainer
{
    protected readonly WGDenPanelDesk Desk;

    /// <summary>Where the tab puts its blocks.</summary>
    protected readonly BoxContainer Body = WGPlayerPanelParts.Stack(WGPlayerPanelSizes.BlockGap);

    /// <summary>The zone the tab showed last.</summary>
    protected WGDenZoneDetail Zone { get; private set; } = new();

    protected WGDenZoneTab(WGDenPanelDesk desk, string title)
    {
        Desk = desk;
        HScrollEnabled = false;
        VerticalExpand = true;
        Body.Margin = new Thickness(WGPlayerPanelSizes.PagePadding, 8);
        AddChild(Body);
        TabContainer.SetTabTitle(this, Loc.GetString(title));
    }

    /// <summary>Whether the tab has anything to say about a zone.</summary>
    public virtual bool Fits(WGDenZoneDetail zone) => true;

    public void Update(WGDenZoneDetail zone)
    {
        var other = Zone.Id != zone.Id;
        Zone = zone;
        if (other)
        {
            // A first press meant for the last zone must not count for this one.
            WGDenPanelDesk.Disarm(Body);
            Cleared();
        }

        Show(zone);
    }

    /// <summary>Another zone is open. Empties what was typed for the one before.</summary>
    protected virtual void Cleared()
    {
    }

    /// <summary>Shows a zone. Runs each time something about it has changed, so what is typed has to stay.</summary>
    protected abstract void Show(WGDenZoneDetail zone);

    /// <summary>Something to be done with the zone that is open.</summary>
    protected WGDenPanelWish Wish(WGDenPanelAction action) => new(action) { Zone = Zone.Id };
}
