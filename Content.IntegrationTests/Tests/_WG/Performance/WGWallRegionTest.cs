#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._CE.ZLevels.Core;
using Content.Shared._CE.ZLevels.Core.EntitySystems;
using Content.Shared.Tools.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using static Content.IntegrationTests.Tests._WG.Planets.PlanetFixture;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>The z-level wall region cache sees a wall that appears inside an already scanned region at once.</summary>
[TestFixture]
public sealed class WGWallRegionTest
{
    [Test]
    public async Task WallAnchoredAfterTheScanMakesAContact()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        await EnableFeature(pair);
        var layers = await BuildStandalone(pair);
        var ground = layers[0];
        await LayTiles(pair, ground, new Vector2i(-8, -8), new Vector2i(16, 16));
        var hull = await BuildDebris(pair, entMan.GetComponent<MapComponent>(ground).MapId, size: 5);

        await server.WaitAssertion(() =>
        {
            var zLevels = server.System<CEZLevelsSystem>();
            var contacts = new List<CESharedZLevelsSystem.CEWallContact>();

            zLevels.GetWallContacts(hull, contacts);
            Assert.That(contacts, Is.Empty, "Precondition: no wall under the hull yet.");

            // Same tick as the scan, so only the anchor hook, not the refresh timer, can pick it up.
            var wall = entMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(ground, new Vector2(2.5f, 2.5f)));
            Assert.That(entMan.GetComponent<TransformComponent>(wall).Anchored, Is.True);

            zLevels.GetWallContacts(hull, contacts);
            Assert.That(contacts, Is.Not.Empty, "A wall built inside the cached region made no contact.");
        });

        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }

    /// <summary>An anchored fixture that turns hard after the scan, as a closing door or deploying barrier does, counts at once.</summary>
    [Test]
    public async Task FixtureHardenedAfterTheScanMakesAContact()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        await EnableFeature(pair);
        var layers = await BuildStandalone(pair);
        var ground = layers[0];
        await LayTiles(pair, ground, new Vector2i(-8, -8), new Vector2i(16, 16));
        var hull = await BuildDebris(pair, entMan.GetComponent<MapComponent>(ground).MapId, size: 5);

        await server.WaitAssertion(() =>
        {
            var zLevels = server.System<CEZLevelsSystem>();
            var physics = server.System<SharedPhysicsSystem>();
            var contacts = new List<CESharedZLevelsSystem.CEWallContact>();

            // Anchored soft first, as a barrier anchors before it hardens.
            var wall = entMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(ground, new Vector2(2.5f, 2.5f)));
            var fixtures = entMan.GetComponent<FixturesComponent>(wall);
            foreach (var fixture in fixtures.Fixtures.Values.ToList())
            {
                physics.SetHard(wall, fixture, false, fixtures);
            }

            zLevels.GetWallContacts(hull, contacts);
            Assert.That(contacts, Is.Empty, "Precondition: a soft fixture makes no contact.");

            foreach (var fixture in fixtures.Fixtures.Values.ToList())
            {
                physics.SetHard(wall, fixture, true, fixtures);
            }

            // Same tick and no anchor change, so only the contact-time check can see it.
            zLevels.GetWallContacts(hull, contacts);
            Assert.That(contacts, Is.Not.Empty, "A fixture that hardened inside the cached region made no contact.");
        });

        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }

    /// <summary>An airlock welded shut after the scan moves onto the wall layer with no anchor change, and counts at once.</summary>
    [Test]
    public async Task AirlockWeldedAfterTheScanMakesAContact()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        await EnableFeature(pair);
        var layers = await BuildStandalone(pair);
        var ground = layers[0];
        await LayTiles(pair, ground, new Vector2i(-8, -8), new Vector2i(16, 16));
        var hull = await BuildDebris(pair, entMan.GetComponent<MapComponent>(ground).MapId, size: 5);

        await server.WaitAssertion(() =>
        {
            var zLevels = server.System<CEZLevelsSystem>();
            var contacts = new List<CESharedZLevelsSystem.CEWallContact>();

            var airlock = entMan.SpawnAttachedTo("Airlock", new EntityCoordinates(ground, new Vector2(2.5f, 2.5f)));
            Assert.That(entMan.GetComponent<TransformComponent>(airlock).Anchored, Is.True);

            zLevels.GetWallContacts(hull, contacts);
            Assert.That(contacts, Is.Empty, "Precondition: an unwelded airlock isn't on the wall layer.");

            // Same tick and no anchor change, so only caching what welding turns into a wall can see it.
            server.System<WeldableSystem>().SetWeldedState(airlock, true);
            zLevels.GetWallContacts(hull, contacts);
            Assert.That(contacts, Is.Not.Empty, "An airlock welded inside the cached region made no contact.");
        });

        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }
}
