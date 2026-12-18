#nullable enable
using Content.Server._WG.Numob;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>A squad member or hive body that goes down is dropped from its squad and hive, and joins them again once revived.</summary>
[TestFixture]
[TestOf(typeof(MobSquadSystem))]
public sealed class NumobRejoinTest
{
    // A hive xeno: a simple mob with no wound host, so only the test changes its state.
    private const string Body = "MobXeno";

    /// <summary>A body that goes critical leaves its squad and hive at their next update and is back in both once alive.</summary>
    [Test]
    public async Task RevivedMemberRejoinsSquadAndHiveTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid up = default, down = default;

        await server.WaitPost(() =>
        {
            NumobTestKit.Floor(pair, map, 10, 5);
            up = Spawn(entMan, NumobTestKit.Tile(map, 2, 2));
            down = Spawn(entMan, NumobTestKit.Tile(map, 4, 2));
        });

        await pair.RunSeconds(1.5f);
        await server.WaitAssertion(() =>
        {
            var squads = entMan.System<MobSquadSystem>();
            var hives = entMan.System<MobHiveSystem>();
            Assert.That(squads.TryGetGroup(up, out var squad), Is.True, "Precondition: the bodies formed a squad.");
            Assert.That(squad!.Members, Does.Contain(down), "Precondition: the two are one squad.");
            Assert.That(hives.TryGetHive(up, out var hive), Is.True, "Precondition: the bodies formed a hive.");
            Assert.That(hive!.Members, Does.Contain(down), "Precondition: the two are one hive.");

            var mobState = entMan.System<MobStateSystem>();
            mobState.ChangeMobState(down, MobState.Critical);
            Assert.That(mobState.IsCritical(down), Is.True, "Precondition: the body is down.");
        });

        await pair.RunSeconds(1.5f);
        await server.WaitAssertion(() =>
        {
            var squads = entMan.System<MobSquadSystem>();
            var hives = entMan.System<MobHiveSystem>();
            Assert.Multiple(() =>
            {
                Assert.That(squads.TryGetGroup(down, out _), Is.False, "a downed body stayed in a squad");
                Assert.That(squads.TryGetGroup(up, out var squad) && squad!.Members.Contains(down), Is.False);
                Assert.That(hives.TryGetHive(down, out _), Is.False, "a downed body stayed in a hive");
                Assert.That(hives.TryGetHive(up, out var hive) && hive!.Members.Contains(down), Is.False);
            });

            entMan.System<MobStateSystem>().ChangeMobState(down, MobState.Alive);
        });

        await pair.RunSeconds(1.5f);
        await server.WaitAssertion(() =>
        {
            var squads = entMan.System<MobSquadSystem>();
            var hives = entMan.System<MobHiveSystem>();
            Assert.Multiple(() =>
            {
                Assert.That(squads.TryGetGroup(down, out var squad), Is.True, "the revived body joined no squad");
                Assert.That(squad?.Members, Does.Contain(up), "the revived body is not back in its old squad");
                Assert.That(hives.TryGetHive(down, out var hive), Is.True, "the revived body joined no hive");
                Assert.That(hive?.Members, Does.Contain(up), "the revived body is not back in its hive");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Spawns a sleeping hive body that can go critical and is a squad member.</summary>
    private static EntityUid Spawn(IEntityManager entMan, Robust.Shared.Map.EntityCoordinates at)
    {
        var body = NumobTestKit.Mob(entMan, Body, at);
        Assert.That(entMan.HasComponent<MobHiveComponent>(body), "Precondition: a xeno is a hive body.");
#pragma warning disable RA0002 // A xeno only lives or dies; the test lets it be downed too.
        entMan.GetComponent<MobStateComponent>(body).AllowedStates.Add(MobState.Critical);
#pragma warning restore RA0002
        entMan.EnsureComponent<MobSquadComponent>(body);
        return body;
    }
}
