using System.Linq;
using Content.Client._WG.PlayerPanel;
using Content.Shared._WG.Wolfden.Panel;

namespace Content.Client._WG.Wolfden.Panel.Tabs;

/// <summary>What a zone is, who is there, and what its work cost the server.</summary>
public sealed class WGDenOverviewTab : WGDenZoneTab
{
    private readonly WGPanelLines _lines = WGDenPanelDesk.Lines();
    private readonly WGPanelLines _people = WGDenPanelDesk.Lines();
    private readonly WGPanelLines _costs = WGDenPanelDesk.Lines();
    private readonly WGPanelBlock _here;

    public WGDenOverviewTab(WGDenPanelDesk desk) : base(desk, "wg-den-panel-tab-overview")
    {
        var state = WGDenPanelDesk.Block("wg-den-panel-zone",
            desk.Button("wg-den-panel-wake", "sun", WGDenPanelAction.Wake, () => Wish(WGDenPanelAction.Wake), toolTip: "wg-den-panel-wake-help",
                blocked: () => Zone.State == WGDenZoneState.Asleep ? null : Loc.GetString("wg-den-panel-not-asleep")),
            desk.Button("wg-den-panel-sleep", "moon", WGDenPanelAction.Sleep, () => Wish(WGDenPanelAction.Sleep), toolTip: "wg-den-panel-sleep-help", blocked: WhyNotSleep),
            desk.Button("wg-den-panel-save", "floppy-disk", WGDenPanelAction.Save, () => Wish(WGDenPanelAction.Save), toolTip: "wg-den-panel-save-help",
                blocked: () => Zone.State == WGDenZoneState.Awake ? null : Loc.GetString("wg-den-panel-not-awake")));
        state.AddChild(_lines);
        _here = WGDenPanelDesk.Block("wg-den-panel-who");
        _here.AddChild(_people);
        var work = WGDenPanelDesk.Block("wg-den-panel-costs");
        work.AddChild(WGDenPanelDesk.Note("wg-den-panel-costs-help"));
        work.AddChild(_costs);
        Body.AddChild(state);
        Body.AddChild(_here);
        Body.AddChild(work);
    }

    private string? WhyNotSleep()
    {
        if (!Zone.Kept)
            return Loc.GetString("wg-den-panel-hub-stays");
        if (Zone.State != WGDenZoneState.Awake)
            return Loc.GetString("wg-den-panel-not-awake");

        return Zone.Players > 0 ? Loc.GetString("wg-den-panel-sleep-refused") : null;
    }

    protected override void Show(WGDenZoneDetail zone)
    {
        var lines = new List<(string, string)>
        {
            (Loc.GetString("wg-den-panel-line-state"), WGDenPanelText.State(zone.State)),
            (Loc.GetString("wg-den-panel-line-kind"), zone.KindName),
        };
        if (zone.Home is { } home)
        {
            lines.Add((Loc.GetString("wg-den-board-owner"), home.OwnerName));
            lines.Add((Loc.GetString("wg-den-board-visited"), WGDenPanelText.Ago(home.Visited)));
        }

        lines.Add((Loc.GetString("wg-den-panel-line-saved"), WGDenPanelText.Ago(zone.SavedAt)));
        lines.Add((Loc.GetString("wg-den-panel-line-size"), Loc.GetString(zone.SavedAt == null ? "wg-den-panel-size-unsaved" : "wg-den-panel-size", ("size", zone.Size), ("things", zone.Things))));
        lines.Add((Loc.GetString("wg-den-panel-line-seed"), zone.Seed.ToString()));
        lines.Add((Loc.GetString("wg-den-panel-line-id"), zone.Id.ToString()));
        if (zone.Fault.Length > 0)
            lines.Add((Loc.GetString("wg-den-panel-line-fault"), zone.Fault));
        Desk.Fill(_lines, lines);

        _here.Count = zone.People.ToString();
        var people = zone.Occupants.ConvertAll(one => (one.Name, one.Username.Length == 0
            ? Loc.GetString("wg-den-panel-unknown-player")
            : Loc.GetString(one.Online ? "wg-den-panel-occupant" : "wg-den-panel-occupant-asleep", ("player", one.Username))));
        if (zone.People == 0)
            people.Add((Loc.GetString("wg-den-panel-nobody"), string.Empty));
        else if (people.Count == 0)
            people.Add((Loc.GetString("wg-den-panel-asleep", ("count", zone.People)), string.Empty));
        else if (zone.People > people.Count)
            people.Add((Loc.GetString("wg-den-panel-more", ("count", zone.People - people.Count)), string.Empty));
        Desk.Fill(_people, people);

        var costs = zone.Costs.Select(cost => (Loc.GetString($"wg-den-panel-cost-{cost.Phase}"),
            Loc.GetString("wg-den-panel-cost", ("ms", cost.Ms), ("ticks", cost.Ticks), ("longest", WGDenPanelText.Number(cost.Longest)), ("mb", cost.Megabytes)))).ToList();
        if (costs.Count == 0)
            costs.Add((Loc.GetString("wg-den-panel-no-costs"), string.Empty));
        Desk.Fill(_costs, costs);
    }
}
