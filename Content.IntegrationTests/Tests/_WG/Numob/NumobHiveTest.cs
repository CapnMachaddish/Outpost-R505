#nullable enable
using System.Linq;
using Content.Server._WG.Numob;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>
/// One hive body seeing a hostile makes the whole hive know it, and the hive sends only its bodies-per-hostile at it,
/// never more than its most committed bodies.
/// </summary>
[TestFixture]
[TestOf(typeof(MobHiveSystem))]
public sealed class NumobHiveTest
{
    // A hive xeno: the Xenos family, with the Hivemind trait.
    private const string Body = "MobXeno";
    private const int Bodies = 8;

    [Test]
    public async Task HiveCommitsCappedBodiesTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var map = await pair.CreateTestMap();
        var bodies = new EntityUid[Bodies];
        EntityUid hostile = default;

        int Committed() => bodies.Count(body => entMan.GetComponent<MobHiveComponent>(body).SentAt == hostile
            || entMan.GetComponent<MobSensesComponent>(body).Hostile == hostile);

        void Tune(int perHostile, int maxCommitted)
        {
            foreach (var body in bodies)
            {
                var hive = entMan.GetComponent<MobHiveComponent>(body);
                hive.BodiesPerHostile = perHostile;
                hive.GunBonus = 0;
                hive.MaxCommitted = maxCommitted;
                hive.MaxShare = 1f;
            }
        }

        await NumobTestKit.StayAwake(pair, async () =>
        {
            await server.WaitPost(() =>
            {
                NumobTestKit.Floor(pair, map, 16, 12);
                // The hostile in a closet no body can see into, so only the test tells the hive of it.
                for (var x = 11; x <= 15; x++)
                {
                    for (var y = 5; y <= 9; y++)
                    {
                        if (x is 11 or 15 || y is 5 or 9)
                            entMan.SpawnAttachedTo("WallSolid", NumobTestKit.Tile(map, x, y));
                    }
                }

                hostile = entMan.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 13, 7));
                for (var i = 0; i < Bodies; i++)
                {
                    bodies[i] = NumobTestKit.Mob(entMan, Body, NumobTestKit.Tile(map, 1 + i, 2), awake: true);
                    Assert.That(entMan.HasComponent<MobHiveComponent>(bodies[i]), "Precondition: a xeno is a hive body.");
                    var senses = entMan.GetComponent<MobSensesComponent>(bodies[i]);
                    senses.NextSense = timing.CurTime + TimeSpan.FromHours(1);
                }
            });

            await pair.RunSeconds(1.5f);
            await server.WaitAssertion(() =>
            {
                var hives = entMan.System<MobHiveSystem>();
                Assert.That(hives.TryGetHive(bodies[0], out var hive), Is.True, "the xenos formed no hive");
                Assert.That(hive!.Members, Is.EquivalentTo(bodies), "Precondition: the eight are one hive.");
                Assert.That(hive.Known, Is.Empty);
                Tune(2, 6);

                // The first body sees it with its own eyes.
                var position = entMan.System<NumobSystem>().Anchor(entMan.System<SharedTransformSystem>().GetMapCoordinates(hostile));
                var senses = entMan.GetComponent<MobSensesComponent>(bodies[0]);
                senses.Known.Add(new MobKnownHostile
                {
                    Uid = hostile,
                    Position = position,
                    SeenPosition = position,
                    Visible = true,
                    LastSeen = timing.CurTime,
                    PositionAt = timing.CurTime,
                    KnownUntil = timing.CurTime + TimeSpan.FromHours(1),
                });
                NumobTestKit.Freeze(entMan, timing, bodies[0], hostile);
            });

            await pair.RunSeconds(1.5f);
            await server.WaitAssertion(() =>
            {
                Assert.That(entMan.System<MobHiveSystem>().TryGetHive(bodies[0], out var hive), Is.True);
                Assert.That(hive!.Known.ContainsKey(hostile), Is.True, "one body's sighting is not the hive's");
                Assert.That(Committed(), Is.EqualTo(2), "the hive sent other than its bodies per hostile");

                // Wants more than it may commit.
                Tune(10, 3);
            });

            await pair.RunSeconds(1.5f);
            await server.WaitAssertion(() =>
            {
                Assert.That(Committed(), Is.EqualTo(3), "the hive sent other than its most committed bodies");
                Assert.That(entMan.System<MobHiveSystem>().TryGetHive(bodies[0], out var hive) && hive!.Committed <= 3);
            });
        });

        await pair.CleanReturnAsync();
    }
}
