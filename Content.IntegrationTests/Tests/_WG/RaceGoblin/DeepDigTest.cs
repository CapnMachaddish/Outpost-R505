#nullable enable
using System.Linq;
using Content.Server._WG.RaceGoblin.DigDeep;
using Content.Server.Cargo.Systems;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.RaceGoblin.DigDeep;
using Content.Shared.EntityTable;
using Content.Shared.Eye.Blinding.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceGoblin;

/// <summary>A deep dig pays once for each bin that came with its map, blinds the digger meanwhile, and finds nothing dear.</summary>
[TestFixture]
[TestOf(typeof(WGDeepDigSystem))]
public sealed class DeepDigTest
{
    private const string Bin = "DisposalUnit";

    [Test]
    public async Task DigsOnceAndBlind()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await GoblinTestKit.Deck(pair);
        var digs = server.System<WGDeepDigSystem>();

        EntityUid bin = default;
        Entity<WGDeepDiggerComponent> goblin = default, second = default;
        await server.WaitAssertion(() =>
        {
            goblin = Digger(1, 1);
            second = Digger(3, 1);
            bin = GoblinTestKit.Place(entMan, map, Bin, 2, 1);

            // Spawned in the round, as a built one is, on a grid that was made in the round too.
            Assert.That(entMan.HasComponent<WGDeepBinComponent>(bin), Is.False);
            Assert.That(digs.TryStart(goblin, bin), Is.False, "a bin built in the round gave a dig");

            // One that came with a ship: not while it is somebody's, not after the deed is gone, and not when it was carried off.
            var maps = server.System<SharedMapSystem>();
            var ship = maps.CreateGridEntity(map.MapId);
            maps.SetTile(ship.Owner, ship.Comp, Vector2i.Zero, new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId));
            var shipBin = entMan.SpawnAttachedTo(Bin, new EntityCoordinates(ship.Owner, 0.5f, 0.5f));
            entMan.EnsureComponent<WGDeepBinComponent>(shipBin).Home = ship.Owner;
            entMan.EnsureComponent<ShuttleDeedComponent>(ship.Owner);
            Assert.That(digs.TryStart(goblin, shipBin), Is.False, "a bin on a bought ship gave a dig");
            entMan.RemoveComponent<ShuttleDeedComponent>(ship.Owner);
            Assert.That(entMan.HasComponent<WGOnceOwnedShipComponent>(ship.Owner), Is.True, "a ship that lost its deed is as good as new");
            Assert.That(digs.TryStart(goblin, shipBin), Is.False, "a bin on a ship that lost its deed gave a dig");

            entMan.EnsureComponent<WGDeepBinComponent>(bin).Home = ship.Owner;
            Assert.That(digs.TryStart(goblin, bin), Is.False, "a bin from another grid gave a dig");
            entMan.GetComponent<WGDeepBinComponent>(bin).Home = map.Grid.Owner;
            entMan.DeleteEntity(ship.Owner);

            // Shortened, since the test map has no air. The promise is 15 seconds.
            var digger = entMan.GetComponent<WGDeepDiggerComponent>(goblin);
            Assert.That(digger.DigTime, Is.EqualTo(TimeSpan.FromSeconds(15)));
            digger.DigTime = TimeSpan.FromSeconds(5);
            Assert.That(digs.TryStart(goblin, bin), Is.True);
            Assert.That(entMan.GetComponent<BlindableComponent>(goblin).IsBlind, Is.True, "you can see from inside a bin");
        });
        await pair.RunSeconds(3);

        await server.WaitAssertion(() =>
            Assert.That(entMan.GetComponent<WGDeepBinComponent>(bin).Dug, Is.False, "it was over too soon"));
        await pair.RunSeconds(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGDeepBinComponent>(bin).Dug, Is.True);
            Assert.That(entMan.HasComponent<WGDeepDiggingComponent>(goblin), Is.False);
            Assert.That(entMan.GetComponent<BlindableComponent>(goblin).IsBlind, Is.False, "still blind after the dig");
            Assert.That(digs.TryStart(second, bin), Is.False, "one bin gave two digs");

            var other = GoblinTestKit.Place(entMan, map, Bin, 2, 2);
            entMan.EnsureComponent<WGDeepBinComponent>(other).Home = map.Grid.Owner;
            Assert.That(digs.TryStart(goblin, other), Is.False, "there is no wait between digs");
            Assert.That(digs.TryStart(second, other), Is.True, "the wait holds for others too");
        });

        await pair.CleanReturnAsync();

        Entity<WGDeepDiggerComponent> Digger(int x, int y)
        {
            var body = GoblinTestKit.PlaceBody(entMan, map, GoblinTestKit.Goblin, x, y);
            return (body, entMan.GetComponent<WGDeepDiggerComponent>(body));
        }
    }

    [Test]
    public async Task OnlyBinsOfTheMapCount()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var maps = server.System<SharedMapSystem>();
            maps.CreateMap(out var mapId, runMapInit: false);
            var grid = maps.CreateGridEntity(mapId);
            maps.SetTile(grid.Owner, grid.Comp, Vector2i.Zero, new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId));
            var here = new EntityCoordinates(grid.Owner, 0.5f, 0.5f);

            var mapped = entMan.SpawnAttachedTo(Bin, here);
            Assert.That(entMan.HasComponent<WGDeepBinComponent>(mapped), Is.False, "a map that is being made got the mark");
            maps.InitializeMap(mapId);
            Assert.That(entMan.TryGetComponent<WGDeepBinComponent>(mapped, out var deep), Is.True, "a bin that came with its map isn't one to dig in");
            Assert.That(deep!.Home, Is.EqualTo(grid.Owner));
            Assert.That(entMan.HasComponent<WGDeepBinComponent>(entMan.SpawnAttachedTo(Bin, here)), Is.False, "a new bin is one to dig in");
            maps.DeleteMap(mapId);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NothingDearIsDown()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await GoblinTestKit.Deck(pair);

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var prototypes = server.ResolveDependency<IPrototypeManager>();
            var pricing = server.System<PricingSystem>();
            var table = prototypes.Index<EntityTablePrototype>("WGGoblinDeepDig");
            foreach (var id in server.System<EntityTableSystem>().ListSpawns(table).Select(spawn => spawn.spawn).Distinct())
            {
                var item = GoblinTestKit.Place(entMan, map, id, 1, 1);
                Assert.That(pricing.GetPrice(item), Is.LessThan(200), id.Id);
                entMan.DeleteEntity(item);
            }
        });

        await pair.CleanReturnAsync();
    }
}
