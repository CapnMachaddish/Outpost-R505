using System.Linq;
using Content.Server.Atmos.EntitySystems;
using Content.Server.NodeContainer.NodeGroups;
using Content.Server.NodeContainer.Nodes;
using Content.Shared._WG.Shipyard;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Piping.Unary.Components;
using Content.Shared.NodeContainer;
using Robust.Shared.Timing;

namespace Content.Server._WG.Shipyard;

/// <summary>
/// Cold, normal or warm air picked at the shipyard: once, a few seconds after delivery, the air in a ship's rooms, pipes and
/// canisters that is at room temperature is brought to the one picked, and its thermostats with it so they hold it there.
/// </summary>
public sealed partial class WGShipAirSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private IGameTiming _timing = default!;

    /// <summary>10 C and 30 C: a clear difference to an Avali or a lizard, and harmless to everyone else aboard.</summary>
    public const float ColdAir = Atmospherics.T0C + 10f;
    public const float WarmAir = Atmospherics.T0C + 30f;

    /// <summary>Air further than this from room temperature is cold or hot on purpose, as in a freezer or an engine.</summary>
    private const float RoomBand = 8f;

    /// <summary>Time for the new ship's pipes to join into networks.</summary>
    private static readonly TimeSpan Settle = TimeSpan.FromSeconds(3);

    /// <summary>Orders a bought ship's air.</summary>
    public void Order(EntityUid ship, WGShipAir air)
    {
        if (air is not (WGShipAir.Cold or WGShipAir.Warm))
            return;

        var order = EnsureComp<WGShipAirComponent>(ship);
        order.Temperature = air == WGShipAir.Cold ? ColdAir : WarmAir;
        order.At = _timing.CurTime + Settle;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<WGShipAirComponent>();
        while (query.MoveNext(out var ship, out var order))
        {
            if (_timing.CurTime < order.At)
                continue;

            RemCompDeferred<WGShipAirComponent>(ship);
            Apply(ship, order.Temperature);
        }
    }

    /// <summary>Brings a ship's room-temperature air, pipes, canisters and thermostats to a temperature.</summary>
    public void Apply(EntityUid ship, float temperature)
    {
        foreach (var air in _atmosphere.GetAllMixtures(ship))
            Set(air, temperature);

        var seen = new HashSet<PipeNet>();
        var children = Transform(ship).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (TryComp<GasCanisterComponent>(child, out var canister))
                Set(canister.Air, temperature);

            if (TryComp<GasThermoMachineComponent>(child, out var machine) && AtRoom(machine.TargetTemperature))
            {
                machine.TargetTemperature = Math.Clamp(temperature, machine.MinTemperature, machine.MaxTemperature);
                Dirty(child, machine);
            }

            if (!TryComp<NodeContainerComponent>(child, out var container))
                continue;

            foreach (var node in container.Nodes.Values)
            {
                // Pipes joined through a dock to the shipyard's own are left alone.
                if (node is PipeNode { NodeGroup: PipeNet net } && seen.Add(net)
                    && net.Nodes.All(pipe => Transform(pipe.Owner).GridUid == ship))
                    Set(net.Air, temperature);
            }
        }
    }

    private static bool AtRoom(float temperature) => MathF.Abs(temperature - Atmospherics.T20C) <= RoomBand;

    private static void Set(GasMixture air, float temperature)
    {
        if (!air.Immutable && AtRoom(air.Temperature))
            air.Temperature = temperature;
    }
}
