using Content.Server.Atmos.EntitySystems;
using Content.Server.NodeContainer.EntitySystems;
using Content.Server.NodeContainer.NodeGroups;
using Content.Server.NodeContainer.Nodes;
using Content.Shared.Atmos;
using Content.Shared.NodeContainer;

namespace Content.Server._WG.Shipyard;

/// <summary>Carries the gas in a sold ship's pipes over to its copy.</summary>
public sealed partial class UsedShipReinitSystem
{
    [Dependency] private AtmosphereSystem _atmosphere = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSavedPipeGasComponent, NodeGroupsRebuilt>(OnPipesRebuilt);
    }

    /// <summary>
    /// Notes the gas in every pipe network aboard on one of its pipes, for the copy about to be made. A network that
    /// runs on into a docked neighbour counts only for the pipes on this ship.
    /// </summary>
    public void StorePipeGas(EntityUid grid)
    {
        var nets = new Dictionary<PipeNet, (EntityUid Pipe, string Node, float Volume)>();
        var children = Transform(grid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (!TryComp<NodeContainerComponent>(child, out var container))
                continue;

            foreach (var (name, node) in container.Nodes)
            {
                if (node is not PipeNode { NodeGroup: PipeNet net } pipe)
                    continue;

                if (!nets.TryGetValue(net, out var known))
                    nets[net] = (child, name, pipe.Volume);
                // A pipe the copy leaves behind can't carry the network's gas across.
                else if (HasComp<WGRespawnedPartComponent>(known.Pipe) && !HasComp<WGRespawnedPartComponent>(child))
                    nets[net] = (child, name, known.Volume + pipe.Volume);
                else
                    nets[net] = known with { Volume = known.Volume + pipe.Volume };
            }
        }

        foreach (var (net, (pipe, node, volume)) in nets)
        {
            if (net.Air.TotalMoles <= Atmospherics.GasMinMoles || net.Air.Volume <= 0f)
                continue;

            var gas = new GasMixture(net.Air);
            gas.Multiply(Math.Min(1f, volume / net.Air.Volume));
            EnsureComp<WGSavedPipeGasComponent>(pipe).Gas[node] = gas;
        }
    }

    /// <summary>Drops the notes of a grid that goes on itself, so the next copy doesn't get the gas twice.</summary>
    public void ForgetPipeGas(EntityUid grid)
    {
        var children = Transform(grid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            RemComp<WGSavedPipeGasComponent>(child);
        }
    }

    /// <summary>
    /// Puts the saved gas back into a grid that was loaded over several ticks. Its pipes may have joined up before the
    /// load was over, and then <see cref="OnPipesRebuilt"/> never hears of it. False while some haven't joined up yet.
    /// </summary>
    public bool RestorePipeGas(EntityUid grid)
    {
        var done = true;
        var children = Transform(grid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (!TryComp<WGSavedPipeGasComponent>(child, out var saved) || !saved.Loaded)
                continue;

            TryComp<NodeContainerComponent>(child, out var container);
            foreach (var name in new List<string>(saved.Gas.Keys))
            {
                if (container != null && container.Nodes.TryGetValue(name, out var node))
                {
                    if (node.NodeGroup is not PipeNet net)
                        continue;

                    _atmosphere.Merge(net.Air, saved.Gas[name]);
                }

                saved.Gas.Remove(name);
            }

            if (saved.Gas.Count == 0)
                RemComp<WGSavedPipeGasComponent>(child);
            else
                done = false;
        }

        return done;
    }

    /// <summary>Puts the saved gas back once the loaded ship's pipes have joined up.</summary>
    private void OnPipesRebuilt(Entity<WGSavedPipeGasComponent> ent, ref NodeGroupsRebuilt args)
    {
        if (!ent.Comp.Loaded || !TryComp<NodeContainerComponent>(ent, out var container))
            return;

        foreach (var (name, gas) in ent.Comp.Gas)
        {
            if (container.Nodes.TryGetValue(name, out var node) && node.NodeGroup is PipeNet net)
                _atmosphere.Merge(net.Air, gas);
        }

        RemCompDeferred<WGSavedPipeGasComponent>(ent);
        ent.Comp.Loaded = false;
    }
}
