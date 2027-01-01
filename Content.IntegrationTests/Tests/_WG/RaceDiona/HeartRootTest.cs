#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server._WG.RaceDiona;
using Content.Server._WG.Shipyard;
using Content.Server.Cargo.Systems;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.RaceDiona;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RaceDiona;

/// <summary>Living wood closes what it covered and nothing else, and neither a sale nor the heart's death leaves any of it.</summary>
[TestFixture]
[TestOf(typeof(WGHeartRootSystem))]
public sealed class HeartRootTest
{
    private static readonly Vector2i Walled = new(3, 2);
    private static readonly Vector2i Bare = new(6, 6);

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: WGHeartRoot
  id: WGTestHeartRoot
  components:
  - type: WGHeartRoot
    spreadTime: 5
    floorTime: 5
    wallTime: 5
    hitWait: 5
    maxTiles: 6

- type: entity
  parent: MobDiona
  id: WGTestDionaPlanter
  components:
  - type: WGHeartPlanter
    heart: WGTestHeartRoot
    plantTime: 0.5

- type: entity
  id: WGTestHeartRootLamp
  components:
  - type: PointLight
    radius: 8
    energy: 8
";

    [Test]
    public async Task ClosesWhatItCoversAndSellsForNothing()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = entMan.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var (ship, heart, _) = await Plant(pair);
        await pair.RunSeconds(32);

        await server.WaitAssertion(() =>
        {
            Assert.That(heart.Comp!.Tiles, Has.Count.EqualTo(6), "didn't spread, or didn't stop");
            Assert.That(heart.Comp!.Tiles, Does.ContainKey(Walled));
            Assert.That(heart.Comp!.Tiles[Walled].Wall, Is.True, "didn't see the wall");
            Assert.That(heart.Comp!.Tiles, Does.Not.ContainKey(Bare));

            var blow = new DamageSpecifier();
            blow.DamageDict["Structural"] = 5000;
            foreach (var uid in On(entMan, ship, Walled).Where(uid => entMan.HasComponent<WGRootHeldWallComponent>(uid)))
            {
                entMan.System<DamageableSystem>().TryChangeDamage(uid, blow, ignoreResistances: true);
            }

            maps.SetTile(ship, Walled, Tile.Empty);
            maps.SetTile(ship, Bare, Tile.Empty);
        });
        await pair.RunSeconds(32);

        await server.WaitAssertion(() =>
        {
            Assert.That(maps.GetTileRef(ship, Walled).Tile.TypeId, Is.EqualTo(tiles["WGFloorRoot"].TileId), "didn't close the floor");
            Assert.That(maps.GetTileRef(ship, Bare).Tile.IsEmpty, Is.True, "closed a hole it never covered");
            var walls = On(entMan, ship, Walled).Where(uid => entMan.HasComponent<WGRootWallComponent>(uid)).ToList();
            Assert.That(walls, Has.Count.EqualTo(1), "didn't grow the wall back");
            Assert.That(entMan.System<PricingSystem>().GetPrice(walls[0]), Is.EqualTo(0));

            var sold = new ShipSoldEvent(ship, EntityUid.Invalid, EntityUid.Invalid, 0);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref sold);

            // On the same tick: the copy for the used ship lot may start on it.
            Assert.That(entMan.Deleted(heart), Is.True);
            Assert.That(entMan.EntityQuery<WGRootMatComponent>(true), Is.Empty);
            Assert.That(entMan.EntityQuery<WGRootWallComponent>(true), Is.Empty);
            Assert.That(maps.GetTileRef(ship, Walled).Tile.TypeId, Is.EqualTo(tiles["Lattice"].TileId), "sold a floor it grew");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ThirstStopsItAndDeathTakesItAll()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var solutions = entMan.System<SharedSolutionContainerSystem>();
        var (ship, heart, diona) = await Plant(pair);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<WGHeartRootSystem>().TryPlant(diona), Is.False, "planted a second");
            Assert.That(solutions.TryGetSolution(heart.Owner, "tank", out var tank, out _), Is.True);
            solutions.RemoveAllSolution(tank!.Value);
        });
        await pair.RunSeconds(6);

        var covered = 0;
        await server.WaitAssertion(() =>
        {
            Assert.That(heart.Comp!.Thrives, Is.False);
            covered = heart.Comp!.Tiles.Count;
            Assert.That(covered, Is.GreaterThan(0));
        });
        await pair.RunSeconds(11);

        await server.WaitAssertion(() =>
        {
            Assert.That(heart.Comp!.Tiles, Has.Count.EqualTo(covered), "grew without water");
            entMan.DeleteEntity(heart);
            var withering = entMan.GetComponent<WGRootedShipComponent>(ship).Withering;
            Assert.That(withering, Has.Count.EqualTo(covered));
            Assert.That(withering.Values.All(left => left <= 300f), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    private static List<EntityUid> On(IEntityManager entMan, Entity<MapGridComponent> ship, Vector2i tile)
    {
        var found = new List<EntityUid>();
        var anchored = entMan.System<SharedMapSystem>().GetAnchoredEntities(ship, tile);
        while (anchored.MoveNext(out var uid))
        {
            found.Add(uid.Value);
        }

        return found;
    }

    /// <summary>A lit deck with one wall, and a heart root planted beside it by a Diona that holds the ship's deed.</summary>
    private static async Task<(Entity<MapGridComponent> Ship, Entity<WGHeartRootComponent> Heart, Entity<WGHeartPlanterComponent> Diona)> Plant(TestPair pair)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var system = entMan.System<WGHeartRootSystem>();
        Entity<WGHeartPlanterComponent> diona = default;
        await server.WaitAssertion(() =>
        {
            DionaTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, "Plating");
            entMan.SpawnAttachedTo("WGTestHeartRootLamp", DionaTestKit.At(map.Grid, 1, 2));
            entMan.SpawnAttachedTo("WallSolid", DionaTestKit.At(map.Grid, Walled.X, Walled.Y));
            var body = entMan.SpawnAttachedTo("WGTestDionaPlanter", DionaTestKit.At(map.Grid, 2, 2));
            DionaTestKit.Protect(entMan, body);
            diona = (body, entMan.GetComponent<WGHeartPlanterComponent>(body));
            Assert.That(system.TryPlant(diona), Is.False, "planted on a grid that is nobody's ship");

            entMan.EnsureComponent<ShuttleDeedComponent>(map.Grid);
            Assert.That(system.TryPlant(diona), Is.False, "planted without the owner's word");

            var card = entMan.SpawnAttachedTo("PassengerIDCard", DionaTestKit.At(map.Grid, 2, 2));
#pragma warning disable RA0002
            entMan.EnsureComponent<ShuttleDeedComponent>(card).ShuttleUid = map.Grid;
#pragma warning restore RA0002
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(diona, card), Is.True);
            Assert.That(system.TryPlant(diona), Is.True);
        });
        await pair.RunSeconds(1);

        Entity<WGHeartRootComponent> heart = default;
        await server.WaitAssertion(() =>
        {
            var query = entMan.EntityQueryEnumerator<WGHeartRootComponent>();
            Assert.That(query.MoveNext(out var uid, out var comp), Is.True, "no heart root was planted");
            heart = (uid, comp!);
        });
        return (map.Grid, heart, diona);
    }
}
