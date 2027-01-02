using Content.Client._WG.PlayerPanel;
using Content.Shared._WG.Wolfden.Panel;

namespace Content.Client._WG.Wolfden.Panel.Tabs;

/// <summary>What happens in a zone, what could, and what staff have happen there.</summary>
public sealed class WGDenEventsTab : WGDenZoneTab
{
    private readonly WGPanelLines _lines = WGDenPanelDesk.Lines();
    private readonly WGDenEventsPart _part;

    public WGDenEventsTab(WGDenPanelDesk desk) : base(desk, "wg-den-board-events")
    {
        var itself = WGDenPanelDesk.Block("wg-den-panel-by-itself", desk.Button("wg-den-panel-end-events", "stop", WGDenPanelAction.EndEvents, () => Wish(WGDenPanelAction.EndEvents), toolTip: "wg-den-panel-end-events-help",
            blocked: () => Zone.State == WGDenZoneState.Awake ? null : Loc.GetString("wg-den-panel-not-awake")));
        itself.AddChild(_lines);
        _part = new WGDenEventsPart(desk, () => Zone.State == WGDenZoneState.Awake && Zone.Players > 0);
        Body.AddChild(itself);
        Body.AddChild(_part);
    }

    protected override void Show(WGDenZoneDetail zone)
    {
        _part.Zone = zone.Id;
        _part.Show(zone.Planned);
        Desk.Fill(_lines, new List<(string, string)>
        {
            (Loc.GetString("wg-den-board-next"), zone.NextEvent is { } minutes ? Loc.GetString("wg-den-board-minutes", ("minutes", minutes)) : Loc.GetString("wg-den-panel-nothing-by-itself")),
            (Loc.GetString("wg-den-board-could"), zone.Fitting.Count > 0 ? string.Join(", ", zone.Fitting) : Loc.GetString("wg-den-panel-nothing-fits")),
        });
    }
}
