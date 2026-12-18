using Content.Shared.Pinpointer;

namespace Content.Server.Pinpointer;

public sealed partial class NavMapSystem
{
    /// <summary>
    /// Where a machine stands, for a silo's machine list: the nearest beacon on its own grid, or the grid's name where
    /// it has none. A beacon on another grid says nothing about it, such as a station's for a ship flying past.
    /// </summary>
    public string WgMachinePlace(EntityUid machine)
    {
        var xform = Transform(machine);
        if (xform.GridUid is not { } grid)
            return GetNearestBeaconString(machine, onlyName: true);

        var at = _transformSystem.GetWorldPosition(xform);
        string? nearest = null;
        var best = float.PositiveInfinity;
        var beacons = EntityQueryEnumerator<ConfigurableNavMapBeaconComponent, NavMapBeaconComponent, TransformComponent>();
        while (beacons.MoveNext(out _, out _, out var beacon, out var beaconXform))
        {
            if (!beacon.Enabled || beacon.Text == null || beaconXform.GridUid != grid)
                continue;

            var distance = (_transformSystem.GetWorldPosition(beaconXform) - at).LengthSquared();
            if (distance >= best)
                continue;

            best = distance;
            nearest = beacon.Text;
        }

        return nearest ?? Name(grid);
    }
}
