#nullable enable
using System.Numerics;
using Content.Shared._Goobstation.Factory;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;

namespace Content.IntegrationTests.Tests._WG.EngineCompat;

/// <summary>
/// An open door that leaves a client's view and comes back stays passable for that client. Since engine v297 the client
/// re-applies only components the server changed when an entity re-enters view, so a collision flag the client set
/// while detaching the door was never put back, and players rubber-banded through open firelocks and airlocks.
/// </summary>
[TestFixture]
[TestOf(typeof(AutomationSystem))]
public sealed class WGDoorReentryTest
{
    [Test]
    public async Task OpenDoorStaysPassableAfterLeavingAndReenteringView()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var cEm = pair.Client.EntMan;

        await server.WaitPost(() => server.CfgMan.SetCVar(CVars.NetPVS, true));
        await pair.RunTicksSync(5);

        var map = await pair.CreateTestMap();
        NetEntity door = default;
        EntityUid player = default;
        await server.WaitPost(() =>
        {
            door = em.GetNetEntity(em.SpawnAttachedTo("Firelock", map.GridCoords.Offset(new Vector2(0.5f, 0.5f))));
            player = em.Spawn(null, new MapCoordinates(new Vector2(0.5f, 2.5f), map.MapId));
            server.PlayerMan.SetAttachedEntity(pair.Player!, player);
        });
        await pair.RunTicksSync(30);

        try
        {
            await server.WaitAssertion(() =>
            {
                var uid = em.GetEntity(door);
                Assert.That(em.GetComponent<TransformComponent>(uid).Anchored, "the firelock isn't anchored, so its detach isn't tested");
                Assert.That(em.GetComponent<PhysicsComponent>(uid).CanCollide, Is.False,
                    "the firelock isn't open on the server, so an open door isn't tested");
            });
            await AssertClientMatchesServer(pair, door, "before leaving");

            await server.WaitPost(() =>
                server.System<SharedTransformSystem>().SetWorldPosition(player, new Vector2(500f, 500f)));
            await pair.RunTicksSync(30);

            await pair.Client.WaitAssertion(() =>
            {
                var uid = cEm.GetEntity(door);
                Assert.That(cEm.GetComponent<MetaDataComponent>(uid).Flags & MetaDataFlags.Detached, Is.Not.EqualTo(MetaDataFlags.None),
                    "the firelock didn't leave the client's view, so re-entry isn't tested");
                Assert.That(cEm.GetComponent<PhysicsComponent>(uid).CanCollide, Is.False,
                    "leaving view turned the open firelock's collision on");
            });

            await server.WaitPost(() =>
                server.System<SharedTransformSystem>().SetWorldPosition(player, new Vector2(0.5f, 2.5f)));
            await pair.RunTicksSync(30);

            await AssertClientMatchesServer(pair, door, "after coming back");
        }
        finally
        {
            await server.WaitPost(() => server.CfgMan.SetCVar(CVars.NetPVS, false));
            await pair.RunTicksSync(10);
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>Checks the client has the door in view, anchored, with the server's collision flag.</summary>
    private static async Task AssertClientMatchesServer(Pair.TestPair pair, NetEntity door, string when)
    {
        var em = pair.Server.EntMan;
        var cEm = pair.Client.EntMan;
        var expected = false;

        await pair.Server.WaitPost(() => expected = em.GetComponent<PhysicsComponent>(em.GetEntity(door)).CanCollide);

        await pair.Client.WaitAssertion(() =>
        {
            Assert.That(cEm.TryGetEntity(door, out var uid), $"the client has no firelock {when}");
            Assert.That(cEm.GetComponent<MetaDataComponent>(uid!.Value).Flags & MetaDataFlags.Detached, Is.EqualTo(MetaDataFlags.None),
                $"the firelock isn't in the client's view {when}");
            Assert.That(cEm.GetComponent<TransformComponent>(uid.Value).Anchored, $"the firelock isn't anchored on the client {when}");
            Assert.That(cEm.GetComponent<PhysicsComponent>(uid.Value).CanCollide, Is.EqualTo(expected),
                $"the client's firelock collision differs from the server's {when}");
        });
    }
}
