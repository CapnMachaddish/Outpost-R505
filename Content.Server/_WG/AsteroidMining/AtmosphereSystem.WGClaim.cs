using Content.Server.Atmos.Components;
using Content.Server.Atmos.Piping.Components;
using Content.Server.Atmos.Piping.EntitySystems;
using Content.Server.NodeContainer.NodeGroups;
using Content.Shared.NodeContainer;
using Robust.Shared.Map.Components;

namespace Content.Server.Atmos.EntitySystems;

public sealed partial class AtmosphereSystem
{
    /// <summary>Gives a grid an atmosphere if it has none, and joins the atmos devices, pipe nets and windows already built on it.</summary>
    public void WgGiveAtmosphere(EntityUid grid)
    {
        if (HasAtmosphere(grid) || !HasComp<MapGridComponent>(grid))
            return;

        AddComp<GridAtmosphereComponent>(grid);

        var devices = EntityManager.System<AtmosDeviceSystem>();
        var children = Transform(grid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            // Joined straight, not rejoined: leaving an atmosphere first would switch filters, mixers and pumps off.
            // The device system moves the ones it runs off-grid over by itself.
            if (TryComp<AtmosDeviceComponent>(child, out var device) && device.JoinedGrid == null && !device.JoinedSystem)
                devices.JoinAtmosphere((child, device));

            if (TryComp<DeltaPressureComponent>(child, out var window))
                TryAddDeltaPressureEntity(grid, (child, window));

            if (!TryComp<NodeContainerComponent>(child, out var container))
                continue;

            foreach (var node in container.Nodes.Values)
            {
                if (node.NodeGroup is PipeNet net && net.Grid == grid)
                    AddPipeNet(grid, net);
            }
        }
    }
}
