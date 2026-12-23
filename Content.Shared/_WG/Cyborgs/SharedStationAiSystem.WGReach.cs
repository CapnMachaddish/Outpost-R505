using Content.Shared.Holopad;
using Robust.Shared.Map.Components;

namespace Content.Shared.Silicons.StationAi;

public abstract partial class SharedStationAiSystem
{
    /// <summary>
    /// Whether an AI may still work a machine's window: one on its core's grid, and covered by its cameras if the machine
    /// asks for that. Holopad calls work across grids, and the door menu has its own rule (<see cref="WGDoorInReach"/>).
    /// </summary>
    private bool WGInReach(EntityUid ai, Entity<StationAiWhitelistComponent> machine, Enum key)
    {
        if (key is HolopadUiKey)
            return true;

        if (key is AiUi)
            return WGDoorInReach(ai, machine);

        var xform = Transform(machine);
        if (xform.GridUid != Transform(ai).GridUid)
            return false;

        if (!machine.Comp.WGNeedsCamera)
            return true;

        if (xform.GridUid is not { } ship
            || !_broadphaseQuery.TryComp(ship, out var broadphase)
            || !_gridQuery.TryComp(ship, out var grid))
            return false;

        lock (_vision)
        {
            return _vision.IsAccessible((ship, broadphase, grid), Maps.LocalToTile(ship, grid, xform.Coordinates), fastPath: true);
        }
    }

    /// <summary>Closes the windows every AI has open on a machine that no longer takes them.</summary>
    private void WGCloseAiWindows(EntityUid machine)
    {
        if (_net.IsClient)
            return;

        var ais = new List<EntityUid>();
        var query = EntityQueryEnumerator<StationAiHeldComponent>();
        while (query.MoveNext(out var ai, out _))
        {
            ais.Add(ai);
        }

        foreach (var ai in ais)
        {
            _uiSystem.CloseUis(machine, ai);
        }
    }
}
