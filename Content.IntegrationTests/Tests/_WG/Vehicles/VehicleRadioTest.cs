#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.PlanetComms;
using Content.Server.Radio.EntitySystems;
using Content.Shared._WG.Vehicles.Core;
using Content.Shared.Inventory;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Vehicles;

/// <summary>A headset in a vehicle's cabin, which is a map of its own, works as if it were where the hull is.</summary>
[TestFixture]
[TestOf(typeof(RadioSystem))]
public sealed class VehicleRadioTest
{
    private const string Server = "WGVehicleRadioTestServer";
    /// <summary>A channel that needs a telecom server on the sender's map.</summary>
    private const string ServerChannel = "Common";
    /// <summary>Shortband, which has a range and needs no server.</summary>
    private const string RangedChannel = "Traffic";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGVehicleRadioTestServer
  components:
  - type: ApcPowerReceiver
    needsPower: false
  - type: EncryptionKeyHolder
  - type: TelecomServer
";

    [Test]
    public async Task TheCabinSendsAndHearsFromTheHull()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var radio = server.System<RadioSystem>();
        var spy = server.System<WGPlanetCommsTestSystem>();
        var outside = await pair.CreateTestMap();
        var cabin = await pair.CreateTestMap();
        EntityUid vehicle = default, telecom = default;
        (EntityUid Mob, EntityUid Headset) crew = default, walker = default;
        var sent = 0;

        (EntityUid, EntityUid) SpawnWithHeadset(EntityCoordinates coords)
        {
            var mob = entMan.SpawnAttachedTo("MobHuman", coords);
            var headset = entMan.SpawnAttachedTo("ClothingHeadsetGrey", coords);
            Assert.That(server.System<InventorySystem>().TryEquip(mob, headset, "ears", silent: true, force: true), Is.True);
            var active = entMan.EnsureComponent<ActiveRadioComponent>(headset);
            active.Channels.Add(ServerChannel);
            active.Channels.Add(RangedChannel);
            entMan.EnsureComponent<WGPlanetCommsTestReceiverComponent>(headset);
            return (mob, headset);
        }

        async Task<List<EntityUid>> Send((EntityUid Mob, EntityUid Headset) from, string channel)
        {
            spy.Deliveries.Clear();
            await server.WaitPost(() => radio.SendRadioMessage(from.Mob, $"vehicle radio check {sent++}",
                server.ProtoMan.Index<RadioChannelPrototype>(channel), from.Headset));
            await server.WaitRunTicks(1);
            return spy.Deliveries.ToList();
        }

        await server.WaitPost(() =>
        {
            vehicle = entMan.SpawnAttachedTo(null, outside.GridCoords);
#pragma warning disable RA0002 // A test links the cabin to its hull directly.
            entMan.EnsureComponent<VehicleInteriorLinkComponent>(cabin.MapUid).Vehicle = vehicle;
#pragma warning restore RA0002
            telecom = entMan.SpawnAttachedTo(Server, outside.GridCoords);
            entMan.GetComponent<EncryptionKeyHolderComponent>(telecom).Channels.Add(ServerChannel);
            crew = SpawnWithHeadset(cabin.GridCoords);
            walker = SpawnWithHeadset(outside.GridCoords.Offset(new Vector2(3f, 0f)));
        });
        // The power net runs twice a second.
        await server.WaitRunTicks(60);

        Assert.That(await Send(walker, ServerChannel), Does.Contain(crew.Headset), "The cabin didn't hear the server's channel.");
        Assert.That(await Send(crew, ServerChannel), Does.Contain(walker.Headset),
            "A message from the cabin found no telecom server, though the hull is on a map with one.");
        Assert.That(await Send(crew, RangedChannel), Does.Contain(walker.Headset), "Range wasn't measured from the hull when sending.");
        Assert.That(await Send(walker, RangedChannel), Does.Contain(crew.Headset), "Range wasn't measured from the hull when listening.");

        await server.WaitPost(() =>
        {
            entMan.RemoveComponent<VehicleInteriorLinkComponent>(cabin.MapUid);
        });
        Assert.That(await Send(crew, ServerChannel), Does.Not.Contain(walker.Headset),
            "A map that is no vehicle's cabin borrowed another map's telecom server.");

        await server.WaitPost(() =>
        {
            foreach (var uid in new[] { crew.Mob, walker.Mob, telecom, vehicle })
                entMan.DeleteEntity(uid);
        });
        await pair.CleanReturnAsync();
    }
}
