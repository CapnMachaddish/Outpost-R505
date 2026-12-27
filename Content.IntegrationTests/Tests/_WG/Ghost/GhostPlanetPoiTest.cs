#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.PlanetPois;
using Content.Shared._WG.Ghost;
using Content.Shared.Follower;
using Content.Shared.Follower.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Ghost;

/// <summary>Planetary sites are one warp each for every ghost, and the warp goes down to the site, not its orbit signal.</summary>
[TestFixture]
public sealed class GhostPlanetPoiTest
{
    [Test]
    public async Task ASiteIsListedForGhostsAndWarpsToTheGround()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var ground = await pair.CreateTestMap();
        var orbit = await pair.CreateTestMap();

        EntityUid ghost = default, signal = default;
        await server.WaitPost(() =>
        {
            ghost = entMan.SpawnAttachedTo("MobObserver", orbit.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, ghost);
            signal = entMan.SpawnAttachedTo("WGPoiSignal", orbit.GridCoords);
            var comp = entMan.EnsureComponent<WGPoiSignalComponent>(signal);
            comp.Ground = ground.MapUid;
            comp.Origin = new Vector2i(3, 4);
            comp.Name = "wg-poi-carcinoma-fountain-of-life";
        });
        await pair.RunTicksSync(10);

        List<GhostOrbitTarget>? received = null;
        // Pooled clients keep their systems, so the handler comes off again below.
        Action<GhostOrbitTargetsEvent> listen = ev => received = ev.Targets;
        var orbitUi = client.System<Content.Client._WG.Ghost.GhostOrbitSystem>();
        await client.WaitPost(() =>
        {
            orbitUi.TargetsReceived += listen;
            client.EntMan.EntityNetManager!.SendSystemNetworkMessage(new GhostOrbitRequestEvent());
        });
        await pair.RunTicksSync(10);
        await client.WaitPost(() => orbitUi.TargetsReceived -= listen);

        var netSignal = entMan.GetNetEntity(signal);
        Assert.That(received, Is.Not.Null, "The server never answered the ghost.");
        var site = received!.SingleOrDefault(target => target.Entity == netSignal);
        Assert.That(site.Category, Is.EqualTo(GhostOrbitCategory.PlanetPoi), "A non-admin ghost should see the site under Planetary POIs.");
        Assert.That(site.Name, Is.EqualTo("Fountain of Life"));

        // The ghost was orbiting something, and that ends with the warp.
        await server.WaitPost(() => entMan.System<FollowerSystem>().StartFollowingEntity(ghost, entMan.SpawnAttachedTo("MobHuman", orbit.GridCoords)));
        await pair.RunTicksSync(10);
        await client.WaitPost(() => client.EntMan.EntityNetManager!.SendSystemNetworkMessage(new GhostOrbitWarpEvent(netSignal)));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            Assert.That(orbitUi.Watched, Is.EqualTo(netSignal), "The menu never heard the ghost got there.");
            Assert.That(orbitUi.Watching, Is.False, "Nothing is orbited at a site.");
            Assert.That(orbitUi.Model.Recent.FirstOrDefault(), Is.EqualTo(netSignal));
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<FollowerComponent>(ghost), Is.False, "The old orbit goes on.");
            var xform = entMan.GetComponent<TransformComponent>(ghost);
            Assert.That(xform.MapUid, Is.EqualTo(ground.MapUid), "The warp should take the ghost down to the site.");
            Assert.That(entMan.System<SharedTransformSystem>().GetWorldPosition(xform), Is.EqualTo(new Vector2(3.5f, 4.5f)).Using<Vector2>((a, b) => Vector2.Distance(a, b) < 0.01f));
        });

        await pair.CleanReturnAsync();
    }
}
