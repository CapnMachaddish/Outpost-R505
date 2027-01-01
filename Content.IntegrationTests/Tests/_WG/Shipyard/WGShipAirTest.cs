#nullable enable
using System;
using System.Numerics;
using Content.Server._WG.Shipyard;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Piping.Unary.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Shipyard;

/// <summary>Picked air changes what is at room temperature aboard and leaves what is cold on purpose.</summary>
[TestFixture]
[TestOf(typeof(WGShipAirSystem))]
public sealed class WGShipAirTest
{
    [Test]
    public async Task ColdAirReachesCanistersAndThermostats()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var grid = map.Grid.Owner;

        await server.WaitAssertion(() =>
        {
            EntityUid Place(string proto) => em.SpawnAttachedTo(proto, new EntityCoordinates(grid, new Vector2(0.5f, 0.5f)));

            var supply = em.GetComponent<GasCanisterComponent>(Place("AirCanister"));
            var chilled = em.GetComponent<GasCanisterComponent>(Place("AirCanister"));
            chilled.Air.Temperature = 80f;
            var heater = em.GetComponent<GasThermoMachineComponent>(Place("GasThermoMachineHeater"));

            em.System<WGShipAirSystem>().Apply(grid, WGShipAirSystem.ColdAir);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(supply.Air.Temperature, Is.EqualTo(WGShipAirSystem.ColdAir).Within(0.01f));
                Assert.That(chilled.Air.Temperature, Is.EqualTo(80f).Within(0.01f), "A canister cold on purpose was warmed.");
                Assert.That(heater.TargetTemperature, Is.EqualTo(Math.Clamp(WGShipAirSystem.ColdAir, heater.MinTemperature, heater.MaxTemperature)).Within(0.01f));
            }
        });

        await pair.CleanReturnAsync();
    }
}
