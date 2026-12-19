using Content.Shared.Atmos.Components;

namespace Content.Server.Atmos.Consoles;

/// <summary>Maps the pipes of a split grid only where a console shows them.</summary>
public sealed partial class AtmosMonitoringConsoleSystem
{
    /// <summary>
    /// Split grids whose pipes are not mapped. A change to one tile must not start a map of that tile alone, which a later
    /// console would take for the whole.
    /// </summary>
    private readonly HashSet<EntityUid> _wgUnmapped = new();

    /// <summary>
    /// Drops a split grid's pipe map if no console stands on the grid, and says whether it did. A console that comes to
    /// stand there finds no map and builds it whole.
    /// </summary>
    private bool WGDropPipeMap(EntityUid grid)
    {
        var consoles = AllEntityQuery<AtmosMonitoringConsoleComponent, TransformComponent>();
        while (consoles.MoveNext(out _, out _, out var xform))
        {
            if (xform.GridUid == grid)
                return false;
        }

        _gridAtmosPipeChunks.Remove(grid);
        _wgUnmapped.RemoveWhere(old => TerminatingOrDeleted(old));
        _wgUnmapped.Add(grid);
        return true;
    }

    /// <summary>For tests: whether a grid's pipes are mapped.</summary>
    internal bool WGHasPipeMap(EntityUid grid) => _gridAtmosPipeChunks.ContainsKey(grid);
}
