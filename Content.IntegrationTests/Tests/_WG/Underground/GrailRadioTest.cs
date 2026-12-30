#nullable enable
using System.Numerics;
using Content.IntegrationTests.Tests._WG.PlanetComms;
using Content.Server.Radio.EntitySystems;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Underground;

/// <summary>The Grail carries the Underground channel for its whole sector from a server on its own power (report 2878).</summary>
// #1160 removed the Grail's server without a word on why, so that may have been intended. It was put back for report 2878.
[TestFixture]
[TestOf(typeof(RadioSystem))]
public sealed class GrailRadioTest
{
    private static ProtoId<RadioChannelPrototype> Channel => "Syndicate";

    [Test]
    public async Task UndergroundChannelReachesHeadsetsAwayFromTheGrail()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var radio = server.System<RadioSystem>();
        var spy = server.System<WGPlanetCommsTestSystem>();
        var map = await pair.CreateTestMap();
        EntityUid sender = default, receiver = default;

        await server.WaitPost(() =>
        {
            sender = em.SpawnAttachedTo(null, map.GridCoords);
            receiver = em.SpawnAttachedTo(null, map.GridCoords);
            em.EnsureComponent<ActiveRadioComponent>(receiver).Channels.Add(Channel);
            em.EnsureComponent<WGPlanetCommsTestReceiverComponent>(receiver);
            spy.Deliveries.Clear();
            radio.SendRadioMessage(sender, "before the grail", Channel, sender);
        });
        await pair.RunTicksSync(1);
        Assert.That(spy.Deliveries, Does.Not.Contain(receiver), "The channel worked with no server on the map.");

        await server.WaitAssertion(() =>
        {
            Assert.That(em.System<MapLoaderSystem>().TryLoadGrid(map.MapId, new ResPath("/Maps/_Mono/POI/underground.yml"),
                out Entity<MapGridComponent>? _, offset: new Vector2(500f, 500f)), Is.True, "The Grail didn't load.");
        });

        // The server needs the station's power net to settle first.
        for (var tick = 0; tick < 900 && !spy.Deliveries.Contains(receiver); tick++)
        {
            var text = $"grail radio check {tick}";
            await server.WaitPost(() => radio.SendRadioMessage(sender, text, Channel, sender));
            await pair.RunTicksSync(1);
        }

        Assert.That(spy.Deliveries, Does.Contain(receiver), "The Grail has no powered server for the Underground channel.");

        await pair.CleanReturnAsync();
    }
}
