#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Ghost;
using Content.Server.Administration.Managers;
using Content.Shared._WG.Ghost;
using Content.Shared.Mind;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Player;
using static Content.IntegrationTests.Tests._WG.Planets.PlanetFixture;

namespace Content.IntegrationTests.Tests._WG.Ghost;

/// <summary>A planet is one entry in the ghost menu. Its own map, and who is there, are for admins.</summary>
[TestFixture]
[TestOf(typeof(GhostOrbitSystem))]
public sealed class GhostPlanetLayersTest
{
    [Test]
    public async Task APlanetIsOneEntryWithItsLayers()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var orbit = server.System<GhostOrbitSystem>();
        var admins = server.ResolveDependency<IAdminManager>();

        await EnableFeature(pair);
        var (layers, body, space) = await BuildOwnedStack(pair);
        EntityUid ghost = default;
        var players = new Queue<ICommonSession>(await server.AddDummySessions(5));

        await server.WaitAssertion(() =>
        {
            var session = pair.Player!;
            Spawn(space, new Vector2(30f, 0f));
            Spawn(space, new Vector2(9000f, 0f));
            Spawn(layers[^1], Vector2.Zero);
            Spawn(layers[0], Vector2.Zero);
            Spawn(layers[0], new Vector2(5f, 0f));
            foreach (var isAdmin in new[] { false, true })
            {
                var targets = orbit.BuildTargets(EntityUid.Invalid, isAdmin);
                Assert.That(targets.Any(target => target.Prototype == "WGOrbitBeacon"), Is.False, "The orbital marker is listed beside its planet.");
                var people = targets.Single(target => target.Entity == entMan.GetNetEntity(body)).Planet;
                Assert.That(people, Is.EqualTo(isAdmin
                    ? new GhostPlanetPeople { Surface = true, Space = 1, Orbit = 1, Planetside = 2 }
                    : new GhostPlanetPeople { Space = 1 }), $"Admin: {isAdmin}.");
            }

            ghost = entMan.SpawnAttachedTo("MobObserver", new EntityCoordinates(space, 50f, 50f));
            server.PlayerMan.SetAttachedEntity(session, ghost);
            if (admins.IsAdmin(session))
                admins.DeAdmin(session);
        });

        // For anybody else than an admin the server says no.
        foreach (var layer in new[] { GhostPlanetLayer.Orbit, GhostPlanetLayer.Planetside })
        {
            await Ask(layer);
            await server.WaitAssertion(() => Assert.That(entMan.GetComponent<TransformComponent>(ghost).MapUid, Is.EqualTo(space), $"A player got to {layer}."));
        }

        await server.WaitPost(() =>
        {
            if (admins.IsAdmin(pair.Player!, includeDeAdmin: true))
                admins.ReAdmin(pair.Player!);
            else
                admins.PromoteHost(pair.Player!);
        });
        foreach (var (layer, map) in new[] { (GhostPlanetLayer.Orbit, layers[^1]), (GhostPlanetLayer.Planetside, layers[0]), (GhostPlanetLayer.Space, space) })
        {
            await Ask(layer);
            await server.WaitAssertion(() => Assert.That(entMan.GetComponent<TransformComponent>(ghost).MapUid, Is.EqualTo(map), $"An admin didn't get to {layer}."));
        }

        await server.WaitPost(() => entMan.DeleteEntity(ghost));
        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
        return;

        async Task Ask(GhostPlanetLayer layer)
        {
            await pair.RunTicksSync(10);
            await pair.Client.WaitPost(() =>
                pair.Client.EntMan.EntityNetManager!.SendSystemNetworkMessage(new GhostOrbitLayerEvent(entMan.GetNetEntity(body), layer)));
            await pair.RunTicksSync(10);
        }

        // With a mind that is somebody's, a body is listed among the people.
        void Spawn(EntityUid map, Vector2 at)
        {
            var minds = entMan.System<SharedMindSystem>();
            var person = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(map, at));
            minds.TransferTo(minds.CreateMind(players.Dequeue().UserId).Owner, person);
        }
    }
}
