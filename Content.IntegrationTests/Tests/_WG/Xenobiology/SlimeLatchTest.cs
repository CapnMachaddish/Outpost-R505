#nullable enable
using System.Numerics;
using System.Threading;
using Content.Server._WG.WildSlimes;
using Content.Server._WG.Xenobiology.NPC;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Shared._WG.WildSlimes;
using Content.Shared._WG.Xenobiology.Components;
using Content.Shared._WG.Xenobiology.Systems;
using Content.Shared.NPC.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Xenobiology;

/// <summary>Report 1924: slimes never latch onto other slimes, and still latch onto other prey.</summary>
[TestFixture]
public sealed class SlimeLatchTest
{
    private const string Habitat = "WGWildSlimesCarcinoma";
    private const string RangeKey = "SlimeLatchTestRange";

    /// <summary>
    /// A slime tamed on its world hunts the Passive faction, which wild slimes are in: it neither picks nor latches onto
    /// one, nor the wild slime onto it, but it still latches onto a monkey.
    /// </summary>
    [Test]
    public async Task SlimesDoNotLatchOntoSlimes()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var protos = server.ResolveDependency<IPrototypeManager>();
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        var map = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var xeno = server.System<XenobiologySystem>();
        var wildSlimes = server.System<WGWildSlimeSystem>();
        var latch = server.System<SlimeLatchSystem>();
        var htn = server.System<HTNSystem>();
        var habitat = protos.Index<WGWildSlimeHabitatPrototype>(Habitat);

        void Hold(EntityUid uid)
        {
            if (entMan.TryGetComponent<HTNComponent>(uid, out var comp))
                htn.SetHTNEnabled((uid, comp), false);
        }

        EntityUid tamed = default, wild = default, monkey = default;
        await server.WaitPost(() =>
        {
            var floor = new Tile(tileDefs["Plating"].TileId);
            for (var x = -3; x <= 3; x++)
            for (var y = -3; y <= 3; y++)
            {
                maps.SetTile(map.Grid, new Vector2i(x, y), floor);
            }

            tamed = xeno.SpawnSlimeAt(new EntityCoordinates(map.Grid, 0.5f, 0.5f), habitat.AdultPrototype, habitat.Breed)!.Value;
            wild = xeno.SpawnSlimeAt(new EntityCoordinates(map.Grid, 1.5f, 0.5f), habitat.BabyPrototype, habitat.Breed)!.Value;
            foreach (var slime in new[] { tamed, wild })
            {
                wildSlimes.MakeWild(slime, habitat, map.MapUid, new Vector2(0.5f, 0.5f), 4f);
            }

            wildSlimes.Release((tamed, entMan.GetComponent<WGWildSlimeComponent>(tamed)));
            Hold(tamed);
            Hold(wild);
        });

        await server.WaitAssertion(() =>
        {
            var tamedEnt = new Entity<SlimeComponent>(tamed, entMan.GetComponent<SlimeComponent>(tamed));
            var wildEnt = new Entity<SlimeComponent>(wild, entMan.GetComponent<SlimeComponent>(wild));
            Assert.That(server.System<NpcFactionSystem>().GetNearbyHostiles(tamed, 5f), Does.Contain(wild),
                "The tamed slime no longer takes the wild one for prey, so this test checks nothing.");

            var pick = new PickSlimeLatchTargetOperator
            {
                RangeKey = RangeKey,
                TargetKey = "TargetCoordinates",
                LatchKey = "LatchTarget",
            };
            pick.Initialize(server.ResolveDependency<IEntitySystemManager>());
            var blackboard = new NPCBlackboard();
            blackboard.SetValue(NPCBlackboard.Owner, tamed);
            blackboard.SetValue(RangeKey, 5f);
            var plan = pick.Plan(blackboard, CancellationToken.None);

            Assert.Multiple(() =>
            {
                Assert.That(plan.IsCompleted, Is.True, "The slime looked for a path to a slime.");
#pragma warning disable RA0004
                Assert.That(plan.IsCompleted && plan.Result.Valid, Is.False, "The slime picked a slime to latch onto.");
#pragma warning restore RA0004
                Assert.That(latch.CanLatch(tamedEnt, wild), Is.False, "A tamed slime can latch onto a wild one.");
                Assert.That(latch.NpcTryLatch(tamedEnt, wild), Is.False, "An NPC slime started latching onto a slime.");
                Assert.That(latch.CanLatch(wildEnt, tamed), Is.False, "A wild slime can latch onto a tamed one.");
                Assert.That(entMan.HasComponent<BeingLatchedComponent>(wild), Is.False);
            });

            monkey = entMan.SpawnAttachedTo("MobMonkey", new EntityCoordinates(map.Grid, -0.5f, 0.5f));
            Hold(monkey);
            Assert.That(latch.CanLatch(tamedEnt, monkey), Is.True, "A slime can't latch onto a monkey.");
            Assert.That(latch.NpcTryLatch(tamedEnt, monkey), Is.True, "An NPC slime didn't start latching onto a monkey.");
        });

        await pair.RunSeconds(2);

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<SlimeComponent>(tamed);
            Assert.That(comp.LatchedTarget, Is.EqualTo(monkey), "The slime didn't latch onto the monkey.");
            Assert.That(entMan.GetComponent<SlimeComponent>(wild).LatchedTarget, Is.Null, "The wild slime latched on.");
            latch.Unlatch((tamed, comp));
        });

        await pair.CleanReturnAsync();
    }
}
