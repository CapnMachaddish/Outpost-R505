using System.Numerics;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.Rests;
using Content.Shared._WG.Vehicles.Core;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Encounters;

/// <summary>A vehicle's interior and a pocket behind a rift are no open space: encounters never spawn there.</summary>
[TestFixture]
[TestOf(typeof(WGEncounterSchedulerSystem))]
public sealed class WGEncounterVehicleInteriorTest
{
    [Test]
    public async Task VehicleInteriorIsNotOpenSpaceTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var scheduler = server.EntMan.System<WGEncounterSchedulerSystem>();
            var far = new Vector2(60000f, -60000f);
            Assert.That(scheduler.IsClearSpace(map.MapId, far, 100f, 0f), Is.True, "a plain map is not clear space");

            server.EntMan.AddComponent<VehicleInteriorLinkComponent>(map.MapUid);
            Assert.That(scheduler.IsClearSpace(map.MapId, far, 100f, 0f), Is.False, "a vehicle interior counts as open space");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RiftPocketIsNotOpenSpaceTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var scheduler = server.EntMan.System<WGEncounterSchedulerSystem>();
            var far = new Vector2(60000f, -60000f);
            Assert.That(scheduler.IsClearSpace(map.MapId, far, 100f, 0f), Is.True, "a plain map is not clear space");

            server.EntMan.AddComponent<WGPocketComponent>(map.MapUid);
            Assert.That(scheduler.IsClearSpace(map.MapId, far, 100f, 0f), Is.False, "a pocket behind a rift counts as open space");
            server.EntMan.RemoveComponent<WGPocketComponent>(map.MapUid);
        });

        await pair.CleanReturnAsync();
    }
}
