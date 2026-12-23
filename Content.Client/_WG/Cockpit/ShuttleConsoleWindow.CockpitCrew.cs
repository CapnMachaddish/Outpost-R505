using System.Numerics;
using Content.Client._WG.Cockpit;
using Content.Shared._WG.Cockpit;
using Robust.Client.UserInterface;

namespace Content.Client.Shuttles.UI;

public sealed partial class ShuttleConsoleWindow
{
    private WGCockpitCrewPage? _wgCockpitCrew;

    /// <summary>The last crew news sent through this helm, so a cockpit opened again starts from it.</summary>
    private WGCockpitCrewMessage? _wgCockpitCrewState;

    /// <summary>The crew page is on show.</summary>
    public event Action? CockpitCrewWatching;

    /// <summary>The pilot wants a waypoint on someone the crew page lists.</summary>
    public event Action<string, Vector2>? CockpitCrewWaypointRequested;

    /// <summary>Builds the cockpit's crew page.</summary>
    private Control WgCockpitCrewPage(WGCockpitLease lease)
    {
        var page = new WGCockpitCrewPage();
        page.Watching += () => CockpitCrewWatching?.Invoke();
        page.WaypointRequested += (name, position) => CockpitCrewWaypointRequested?.Invoke(name, position);
        if (_wgCockpitCrewState is { } state)
            page.UpdateState(state);
        _wgCockpitCrew = page;
        lease.Remember(() =>
        {
            if (_wgCockpitCrew == page)
                _wgCockpitCrew = null;
        });
        return page;
    }

    /// <summary>Applies crew news sent through the helm to the cockpit's crew page.</summary>
    public void WgReceiveCockpitCrew(WGCockpitCrewMessage state)
    {
        _wgCockpitCrewState = state;
        _wgCockpitCrew?.UpdateState(state);
    }
}
