namespace Content.Server.Atmos.EntitySystems;

public sealed partial class AtmosphereSystem
{
    /// <summary>A room smaller than this venting is an airlock being used.</summary>
    private const int WGVentingTiles = 8;

    /// <summary>How long a room must have been venting before it is a breach and not a door opened and shut.</summary>
    private static readonly TimeSpan WGVentingTime = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Adds the given grids that have a room venting into space now, by the record the AtmosBreach module keeps. A
    /// room that has been leaking for minutes, or one with an exhaust in it, isn't one.
    /// </summary>
    public void WGFindVenting(IReadOnlyDictionary<EntityUid, int> grids, List<EntityUid> venting)
    {
        var now = _gameTiming.CurTime;
        foreach (var (grid, breaches) in _wgBreaches)
        {
            if (!grids.ContainsKey(grid) || TerminatingOrDeleted(grid))
                continue;

            foreach (var breach in breaches)
            {
                if (breach.Looped || now - breach.Last > WGBreachGap || breach.Last - breach.Start < WGVentingTime
                    || breach.Room.Count < WGVentingTiles || WGIsExhaust(grid, breach))
                    continue;

                venting.Add(grid);
                break;
            }
        }
    }
}
