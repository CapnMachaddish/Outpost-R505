#nullable enable
using Content.Server.DeviceNetwork.Systems;
using Content.Server.Medical.CrewMonitoring;
using Content.Shared.DeviceNetwork.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.SuitSensors;

/// <summary>Reports 2694, 2709: a crew server that sleeps with its base leaves the network, so suits find another one.</summary>
[TestFixture]
[TestOf(typeof(SingletonDeviceNetServerSystem))]
public sealed class WGPausedCrewServerTest
{
    [Test]
    public async Task PausedServerHandsOver()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var singleton = entMan.System<SingletonDeviceNetServerSystem>();
            var network = entMan.System<DeviceNetworkSystem>();
            var meta = entMan.System<MetaDataSystem>();
            var one = entMan.SpawnAtPosition("CrewMonitoringServer", map.GridCoords);
            var two = entMan.SpawnAtPosition("CrewMonitoringServer", map.GridCoords);
            var netId = entMan.GetComponent<DeviceNetworkComponent>(one).DeviceNetId;

            Assert.That(singleton.TryGetActiveServerAddress<CrewMonitoringServerComponent>(map.MapId, out var first));
            var asleep = singleton.IsActiveServer(one) ? one : two;
            var awake = asleep == one ? two : one;

            meta.SetEntityPaused(asleep, true);
            Assert.That(network.IsAddressPresent(netId, first), Is.False, "suits would stay linked to a server that is asleep.");

            Assert.That(singleton.TryGetActiveServerAddress<CrewMonitoringServerComponent>(map.MapId, out var second));
            Assert.That(second, Is.Not.EqualTo(first));

            meta.SetEntityPaused(asleep, false);
            Assert.That(singleton.IsActiveServer(awake));
            Assert.That(singleton.IsActiveServer(asleep), Is.False, "two servers would overwrite each other's list.");

            entMan.DeleteEntity(one);
            entMan.DeleteEntity(two);
        });

        await pair.CleanReturnAsync();
    }
}
