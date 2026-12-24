#nullable enable
using System.Collections.Generic;
using Content.IntegrationTests.Tests._WG.RaceOni;
using Content.Server._WG.Planets;
using Content.Server._WG.Planets.Hop;
using Content.Server._WG.RaceOni.HoldOn;
using Content.Shared._WG.RaceOni.HoldOn;
using Content.Shared.Gravity;
using Content.Shared.Stunnable;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Planets;

public sealed partial class OrbitEntryTest
{
    /// <summary>A hop puts the crew on the floor, but not an Oni with a grip on the deck and whoever hangs on to them.</summary>
    [Test]
    public async Task AHopKnocksNobodyDownWhoHoldsOnToAnOni()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var orbits = server.System<WGOrbitEntrySystem>();
        var holds = server.System<WGHoldOnSystem>();

        var site = await BuildSite(pair);
        await Sweep(pair);
        EntityUid oni = default, friend = default, loner = default;

        await server.WaitPost(() =>
        {
            var plating = server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId;
            var deck = new List<(Vector2i, Tile)>();
            for (var x = 0; x < 5; x++)
            for (var y = 0; y < 5; y++)
            {
                deck.Add((new Vector2i(x, y), new Tile(plating)));
            }

            server.System<SharedMapSystem>().SetTiles(site.Hull, entMan.GetComponent<MapGridComponent>(site.Hull), deck);
            var gravity = entMan.EnsureComponent<GravityComponent>(site.Hull);
            gravity.Enabled = true;
            gravity.Inherent = true;
            oni = OniTestFloor.Body(entMan, "MobOni", new EntityCoordinates(site.Hull, 1.5f, 0.5f));
            friend = OniTestFloor.Body(entMan, "MobHuman", new EntityCoordinates(site.Hull, 2.5f, 0.5f));
            loner = OniTestFloor.Body(entMan, "MobHuman", new EntityCoordinates(site.Hull, 4.5f, 4.5f));
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(holds.TryAnchor((oni, entMan.GetComponent<WGOniAnchorComponent>(oni))), Is.True);
            Assert.That(holds.TryCling((oni, entMan.GetComponent<WGOniAnchoredComponent>(oni)), friend), Is.True);
            Assert.That(orbits.TryEnterOrbit(site.Console, site.Body, out var reason), Is.True, $"Refused: {reason}");
        });
        await server.WaitRunTicks(pair.SecondsToTicks(WGPlanetHopSystem.StartupTime + 0.2f));

        await server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(entMan.HasComponent<KnockedDownComponent>(loner), Is.True, "The hop knocked nobody down, so this proves nothing.");
                Assert.That(entMan.HasComponent<KnockedDownComponent>(oni), Is.False, "The Oni went down with a grip on the deck.");
                Assert.That(entMan.HasComponent<KnockedDownComponent>(friend), Is.False, "The friend went down while hanging on.");
                Assert.That(entMan.HasComponent<WGOniClingingComponent>(friend), Is.True, "The friend lost their grip.");
            }
        });

        await server.WaitRunTicks(pair.SecondsToTicks(WGPlanetHopSystem.TravelTime + 2f));
        await Teardown(pair, site);
        await pair.CleanReturnAsync();
    }
}
