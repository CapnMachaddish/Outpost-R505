using Content.Shared.Power;

namespace Content.Server.Power.EntitySystems;

/// <summary>Maps the cables of a split grid only where a console shows them.</summary>
internal sealed partial class PowerMonitoringConsoleSystem
{
    /// <summary>
    /// Drops a split grid's cable map if no console stands on the grid, and says whether it did. A console that comes to
    /// stand there finds no map and builds it whole.
    /// </summary>
    private bool WGDropCableMap(EntityUid grid)
    {
        var consoles = AllEntityQuery<PowerMonitoringCableNetworksComponent, TransformComponent>();
        while (consoles.MoveNext(out _, out _, out var xform))
        {
            if (xform.GridUid == grid)
                return false;
        }

        _gridPowerCableChunks.Remove(grid);
        return true;
    }

    /// <summary>For tests: whether a grid's cables are mapped.</summary>
    internal bool WGHasCableMap(EntityUid grid) => _gridPowerCableChunks.ContainsKey(grid);
}
