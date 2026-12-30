#nullable enable
using Content.IntegrationTests.Pair;
using Content.Shared.Follower;
using Content.Shared.Follower.Components;
using Content.Shared.Interaction;
using Content.Shared.Medical.CrewMonitoring;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Ghost;

/// <summary>A ghost orbiting someone keeps orbiting while they use a console.</summary>
[TestFixture]
public sealed class GhostOrbitConsoleTest
{
    private const string ConsoleProto = "ComputerCrewMonitoring";

    /// <summary>The orbiting ghost is the connected player; the console user is a server-side mob.</summary>
    [Test]
    public async Task GhostPlayerKeepsOrbitWhenTargetOpensConsole()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid ghost = default, user = default, console = default;
        await server.WaitPost(() =>
        {
            console = SpawnConsole(entities, map.GridCoords);
            user = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            ghost = entities.SpawnAttachedTo("MobObserver", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, ghost);
            entities.System<FollowerSystem>().StartFollowingEntity(ghost, user);
        });
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() => AssertFollowing(entities, ghost, user, "before the console opens (server)"));
        await client.WaitAssertion(() =>
            AssertFollowing(client.EntMan, client.EntMan.GetEntity(entities.GetNetEntity(ghost)),
                client.EntMan.GetEntity(entities.GetNetEntity(user)), "before the console opens (client)"));

        await OpenConsole(pair, user, console);

        await server.WaitAssertion(() => AssertFollowing(entities, ghost, user, "after the console opens (server)"));
        await client.WaitAssertion(() =>
            AssertFollowing(client.EntMan, client.EntMan.GetEntity(entities.GetNetEntity(ghost)),
                client.EntMan.GetEntity(entities.GetNetEntity(user)), "after the console opens (client)"));

        // Losing the target still ends the orbit.
        await server.WaitPost(() => entities.DeleteEntity(user));
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.EntityExists(ghost), "The ghost outlives its target.");
            Assert.That(entities.HasComponent<FollowerComponent>(ghost), Is.False, "A deleted target ends the orbit.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The console user is the connected player, so their client opens the window; the ghost is server-side.</summary>
    [Test]
    public async Task GhostKeepsOrbitWhenPlayerOpensConsole()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid ghost = default, user = default, console = default;
        await server.WaitPost(() =>
        {
            console = SpawnConsole(entities, map.GridCoords);
            user = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, user);
            ghost = entities.SpawnAttachedTo("MobObserver", map.GridCoords);
            entities.System<FollowerSystem>().StartFollowingEntity(ghost, user);
        });
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() => AssertFollowing(entities, ghost, user, "before the console opens"));
        await OpenConsole(pair, user, console);
        await server.WaitAssertion(() => AssertFollowing(entities, ghost, user, "after the console opens"));

        await pair.CleanReturnAsync();
    }

    private static EntityUid SpawnConsole(IEntityManager entities, EntityCoordinates coords)
    {
        var console = entities.SpawnAttachedTo(ConsoleProto, coords);
        entities.System<SharedPowerReceiverSystem>().SetNeedsPower(console, false);
        return console;
    }

    private static async Task OpenConsole(TestPair pair, EntityUid user, EntityUid console)
    {
        var entities = pair.Server.EntMan;

        // Power is recalculated on the next tick.
        await pair.RunTicksSync(5);
        await pair.Server.WaitPost(() =>
            entities.System<SharedInteractionSystem>().UserInteraction(user, entities.GetComponent<TransformComponent>(console).Coordinates, console));
        await pair.RunTicksSync(30);

        await pair.Server.WaitAssertion(() =>
            Assert.That(entities.System<SharedUserInterfaceSystem>().IsUiOpen(console, CrewMonitoringUIKey.Key, user),
                "The console should open for its user."));
    }

    private static void AssertFollowing(IEntityManager entities, EntityUid ghost, EntityUid target, string when)
    {
        Assert.Multiple(() =>
        {
            Assert.That(entities.TryGetComponent<FollowerComponent>(ghost, out var follower), Is.True, $"The ghost lost its orbit {when}.");
            Assert.That(follower?.Following, Is.EqualTo(target), $"The ghost orbits something else {when}.");
            Assert.That(entities.GetComponent<TransformComponent>(ghost).ParentUid, Is.EqualTo(target), $"The ghost left its target {when}.");
        });
    }
}
