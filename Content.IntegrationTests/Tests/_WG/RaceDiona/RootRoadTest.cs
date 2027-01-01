#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Tests._WG.RaceVulpkanin;
using Content.Server._WG.RaceDiona;
using Content.Shared.Damage;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RaceDiona;

/// <summary>Cuttings only take in open ground away from ships, and the road takes its owner and nobody else, and no one who was just hurt.</summary>
[TestFixture]
[TestOf(typeof(WGRootRoadSystem))]
public sealed class RootRoadTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: WGRootCutting
  id: WGTestRootCutting
  components:
  - type: WGRoadTree
    growTime: 1

- type: entity
  parent: MobDiona
  id: WGTestDionaRoad
  components:
  - type: WGRootRoad
    cutting: WGTestRootCutting
    plantTime: 1
    sinkTime: 1
    riseTime: 1
    shipDistance: 0
";

    [Test]
    public async Task PlantsAndTravels()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await VulpkaninCacheTest.SetupGround(pair, lasts: true);
        var road = entMan.System<WGRootRoadSystem>();
        var transform = entMan.System<SharedTransformSystem>();
        var hands = entMan.System<SharedHandsSystem>();

        Entity<WGRootRoadComponent> diona = default;
        await server.WaitAssertion(() =>
        {
            // The test map's own grid stands in for a ship at the origin.
            var near = entMan.SpawnAttachedTo("MobDiona", At(map, 3, 3));
            Assert.That(road.TryPlant((near, entMan.GetComponent<WGRootRoadComponent>(near))), Is.False, "planted beside a ship");
            entMan.DeleteEntity(near);

            var body = entMan.SpawnAttachedTo("WGTestDionaRoad", At(map, 2, 2));
            DionaTestKit.Protect(entMan, body);
            diona = (body, entMan.GetComponent<WGRootRoadComponent>(body));
            Assert.That(road.TryPlant(diona), Is.True);
        });
        await pair.RunSeconds(1.5f);
        await server.WaitAssertion(() =>
        {
            transform.SetCoordinates(diona, At(map, 6, 6));
            Assert.That(road.TryPlant(diona), Is.True);
        });
        await pair.RunSeconds(8);

        Entity<WGRoadTreeComponent> first = default, second = default;
        EntityUid mouse = default, dragged = default;
        await server.WaitAssertion(() =>
        {
            var trees = Trees(entMan);
            Assert.That(trees, Has.Count.EqualTo(2));
            Assert.That(trees.All(tree => tree.Comp.GrowsInto == null), Is.True, "still a cutting");
            first = trees.Single(tree => tree.Comp.Number == 1);
            second = trees.Single(tree => tree.Comp.Number == 2);

            transform.SetCoordinates(diona, At(map, 5, 6));
            mouse = entMan.SpawnAttachedTo("MobMouse", At(map, 5, 6));
            var bag = entMan.SpawnAttachedTo("ClothingBackpackDuffel", At(map, 5, 6));
            Assert.That(entMan.System<SharedStorageSystem>().Insert(bag, mouse, out _, playSound: false), Is.True);
            Assert.That(hands.TryPickupAnyHand(diona, bag), Is.True);
            Assert.That(road.TryTravel(diona, second, first), Is.False, "took someone along in a bag");
            entMan.DeleteEntity(bag);

            var hurt = new DamageSpecifier();
            hurt.DamageDict["Blunt"] = 5;
            entMan.System<DamageableSystem>().TryChangeDamage(diona, hurt, ignoreResistances: true);
            Assert.That(road.TryTravel(diona, second, first), Is.False, "fled a fight");
            entMan.EventBus.RaiseLocalEvent(diona, new Content.Shared.Rejuvenate.RejuvenateEvent());

            dragged = entMan.SpawnAttachedTo("MobHuman", At(map, 4, 6));
            Assert.That(entMan.System<PullingSystem>().TryStartPull(diona, dragged), Is.True);
            Assert.That(road.TryTravel(diona, second, first), Is.True);
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(transform.InRange(entMan.GetComponent<TransformComponent>(diona).Coordinates, At(map, 5, 6), 0.5f), Is.True, "gone without a warning");
            Assert.That(entMan.GetComponent<WGRootTravellerComponent>(diona).To, Is.EqualTo(first.Owner));
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            var here = entMan.GetComponent<TransformComponent>(diona).Coordinates;
            Assert.That(transform.InRange(here, At(map, 2, 2), 1.6f), Is.True, "didn't come up at the other tree");
            Assert.That(transform.InRange(here, At(map, 2, 2), 0.5f), Is.False, "came up in the tree");
            Assert.That(entMan.HasComponent<WGRootTravellerComponent>(diona), Is.False);
            Assert.That(transform.InRange(entMan.GetComponent<TransformComponent>(dragged).Coordinates, At(map, 4, 6), 1.5f), Is.True, "dragged someone along");
            Assert.That(entMan.GetComponent<PullableComponent>(dragged).BeingPulled, Is.False);
        });
        await pair.CleanReturnAsync();
    }

    private static List<Entity<WGRoadTreeComponent>> Trees(IEntityManager entMan)
    {
        var trees = new List<Entity<WGRoadTreeComponent>>();
        var query = entMan.EntityQueryEnumerator<WGRoadTreeComponent>();
        while (query.MoveNext(out var uid, out var tree))
        {
            trees.Add((uid, tree));
        }

        return trees;
    }

    private static EntityCoordinates At(EntityUid map, int x, int y)
    {
        return VulpkaninCacheTest.At(map, new Vector2i(x, y));
    }
}
