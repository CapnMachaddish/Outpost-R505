#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._WG.RaceVulpkanin;
using Content.Server.Parallax;
using Content.Shared._WG.Planets;
using Content.Shared._WG.RaceVulpkanin;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceVulpkanin;

/// <summary>
/// A cache is dug in soft ground that lasts, holds six small things, outlives its terrain unloading, is found by
/// other noses close by, and leaves its contents on the ground when it is dug up.
/// </summary>
[TestFixture]
[TestOf(typeof(WGBuriedCacheSystem))]
public sealed class VulpkaninCacheTest
{
    public const string Digger = "WGTestPawDigger";
    public const string Earth = "WGTestEarth";
    private const string Small = "Pen";
    private static readonly Vector2i Spot = new(4, 4);

    [TestPrototypes]
    private const string Prototypes = @"
- type: biomeTemplate
  id: WGTestEarth
  layers:
  - !type:BiomeTileLayer
    tile: FloorPlanetDirt
    threshold: -1

- type: entity
  id: WGTestPawDigger
  parent: MobVulpkanin
  components:
  - type: WGPawDigger
    cacheDigDelay: 1
    cacheCoverDelay: 1
";

    [Test]
    public async Task CacheKeepsItsThings()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SetupGround(pair, lasts: true);
        var storage = server.System<SharedStorageSystem>();
        EntityUid vulp = default, hole = default, cache = default;
        var items = Array.Empty<EntityUid>();

        await server.WaitPost(() => vulp = entMan.SpawnAttachedTo(Digger, At(map, Spot)));
        await pair.RunTicksSync(5);
        await Dig(pair, vulp);

        await server.WaitAssertion(() =>
        {
            hole = entMan.GetComponent<WGPawDiggerComponent>(vulp).Cache ?? EntityUid.Invalid;
            Assert.That(entMan.HasComponent<WGPawHoleComponent>(hole), Is.True, "No hole was dug.");

            var mouse = entMan.SpawnAttachedTo("MobMouse", At(map, Spot));
            Assert.That(storage.Insert(hole, mouse, out _, playSound: false), Is.False, "A creature went in the hole.");
            entMan.DeleteEntity(mouse);

            items = Enumerable.Range(0, 7).Select(_ => entMan.SpawnAttachedTo(Small, At(map, Spot))).ToArray();
            Assert.That(items.Count(item => storage.Insert(hole, item, out _, playSound: false)), Is.EqualTo(6));

            // Covered from the far corner of the tile diagonal to it.
            entMan.System<SharedTransformSystem>().SetCoordinates(vulp, new EntityCoordinates(map, new Vector2(5.95f, 5.95f)));
        });

        await Dig(pair, vulp);

        await server.WaitAssertion(() =>
        {
            cache = entMan.GetComponent<WGPawDiggerComponent>(vulp).Cache ?? EntityUid.Invalid;
            Assert.That(entMan.HasComponent<WGBuriedCacheComponent>(cache), Is.True, "The hole wasn't covered.");
            Assert.That(entMan.Deleted(hole), Is.True);
            Assert.That(Contents(server.System<SharedContainerSystem>(), cache), Is.EqualTo(6));

            // The terrain goes, and the cache with its tile stays. The digger waits on that tile, not over the gap.
            entMan.System<SharedTransformSystem>().SetCoordinates(vulp, At(map, Spot));
            var ground = (map, entMan.GetComponent<BiomeComponent>(map), entMan.GetComponent<MapGridComponent>(map));
            server.System<BiomeSystem>().WgUnloadChunk(ground, Vector2i.Zero);
            var maps = server.System<SharedMapSystem>();
            Assert.Multiple(() =>
            {
                Assert.That(maps.GetTileRef(map, ground.Item3, Spot).Tile.IsEmpty, Is.False);
                Assert.That(maps.GetTileRef(map, ground.Item3, Spot + new Vector2i(2, 2)).Tile.IsEmpty, Is.True, "Precondition: nothing unloaded.");
                Assert.That(entMan.Deleted(cache), Is.False);
                Assert.That(Contents(server.System<SharedContainerSystem>(), cache), Is.EqualTo(6));
            });
            server.System<BiomeSystem>().WgLoadChunk(ground, Vector2i.Zero);
            entMan.System<SharedTransformSystem>().SetCoordinates(vulp, new EntityCoordinates(map, new Vector2(3.05f, 3.05f)));
        });

        await Dig(pair, vulp);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(cache), Is.True, "The cache wasn't dug up.");
            Assert.That(items.All(item => entMan.GetComponent<TransformComponent>(item).ParentUid == map), Is.True, "Something didn't come out.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A creature or a ghost role that got into a bag in the hole stays on top when it is covered.</summary>
    [Test]
    public async Task NobodyIsBuried()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SetupGround(pair, lasts: true);
        EntityUid vulp = default;
        var bags = Array.Empty<EntityUid>();

        await server.WaitPost(() => vulp = entMan.SpawnAttachedTo(Digger, At(map, Spot)));
        await pair.RunTicksSync(5);
        await Dig(pair, vulp);

        await server.WaitAssertion(() =>
        {
            var containers = server.System<SharedContainerSystem>();
            var hole = entMan.GetComponent<WGPawDiggerComponent>(vulp).Cache!.Value;
            bags = Enumerable.Range(0, 3).Select(_ => entMan.SpawnAttachedTo(Small, At(map, Spot))).ToArray();
            Assert.That(bags.All(bag => server.System<SharedStorageSystem>().Insert(hole, bag, out _, playSound: false)), Is.True);

            foreach (var (bag, proto) in new[] { (bags[0], "MobMouse"), (bags[1], "PositronicBrain") })
            {
                var inside = containers.EnsureContainer<Container>(bag, "test");
                Assert.That(containers.Insert(entMan.SpawnAttachedTo(proto, At(map, Spot)), inside, force: true), Is.True);
            }
        });
        await Dig(pair, vulp);

        await server.WaitAssertion(() =>
        {
            var cache = entMan.GetComponent<WGPawDiggerComponent>(vulp).Cache!.Value;
            Assert.Multiple(() =>
            {
                Assert.That(Contents(server.System<SharedContainerSystem>(), cache), Is.EqualTo(1));
                Assert.That(entMan.GetComponent<TransformComponent>(bags[0]).ParentUid, Is.EqualTo(map), "A mouse was buried.");
                Assert.That(entMan.GetComponent<TransformComponent>(bags[1]).ParentUid, Is.EqualTo(map), "A positronic brain was buried.");
                Assert.That(entMan.GetComponent<TransformComponent>(bags[2]).ParentUid, Is.EqualTo(cache));
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Two diggers on one spot make one hole between them.</summary>
    [Test]
    public async Task OneHoleToASpot()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SetupGround(pair, lasts: true);

        await server.WaitPost(() =>
        {
            // On one tile, but not touching, so neither pushes the other off its digging.
            entMan.SpawnAttachedTo(Digger, new EntityCoordinates(map, new Vector2(4.1f, 4.1f)));
            entMan.SpawnAttachedTo(Digger, new EntityCoordinates(map, new Vector2(4.9f, 4.9f)));
        });
        await pair.RunTicksSync(5);
        await server.WaitPost(() =>
        {
            var diggers = entMan.EntityQueryEnumerator<WGPawDiggerComponent>();
            while (diggers.MoveNext(out var uid, out _))
            {
                entMan.EventBus.RaiseLocalEvent(uid, new WGDigActionEvent());
            }
        });
        await pair.RunSeconds(1.5f);
        await server.WaitAssertion(() => Assert.That(entMan.Count<WGPawHoleComponent>(), Is.EqualTo(1)));

        await pair.CleanReturnAsync();
    }

    /// <summary>One at a time, only where the ground lasts, and another nose finds it within five tiles.</summary>
    [Test]
    public async Task LimitsHold()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SetupGround(pair, lasts: false);
        EntityUid vulp = default;

        await server.WaitPost(() => vulp = entMan.SpawnAttachedTo(Digger, At(map, Spot)));
        await pair.RunTicksSync(5);
        await Dig(pair, vulp);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Count<WGPawHoleComponent>(), Is.Zero, "A hole was dug on ground that goes away.");
            entMan.EnsureComponent<WGPlanetLayerComponent>(map);
        });

        await Dig(pair, vulp);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Count<WGPawHoleComponent>(), Is.EqualTo(1));
            entMan.System<SharedTransformSystem>().SetCoordinates(vulp, At(map, new Vector2i(1, 6)));
        });
        await Dig(pair, vulp);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Count<WGPawHoleComponent>(), Is.EqualTo(1), "A second hole was dug.");

            entMan.SpawnAttachedTo("WGBuriedCache", At(map, new Vector2i(6, 6)));
            Assert.That(SniffsSomething(entMan, entMan.SpawnAttachedTo(Digger, At(map, new Vector2i(4, 6)))), Is.True);
            Assert.That(SniffsSomething(entMan, entMan.SpawnAttachedTo(Digger, At(map, new Vector2i(6, 0)))), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    private static bool SniffsSomething(IEntityManager entMan, EntityUid nose)
    {
        var sniffed = new WGGroundSniffedEvent();
        entMan.EventBus.RaiseLocalEvent(nose, ref sniffed);
        return sniffed.Found;
    }

    private static int Contents(SharedContainerSystem containers, EntityUid cache)
    {
        return containers.GetContainer(cache, WGBuriedCacheComponent.ContainerId).ContainedEntities.Count;
    }

    /// <summary>Uses the Dig action and waits for the digging to end.</summary>
    public static async Task Dig(TestPair pair, EntityUid digger)
    {
        await pair.Server.WaitPost(() => pair.Server.EntMan.EventBus.RaiseLocalEvent(digger, new WGDigActionEvent()));
        await pair.RunSeconds(1.5f);
    }

    /// <summary>The middle of a tile of a ground map.</summary>
    public static EntityCoordinates At(EntityUid map, Vector2i tile)
    {
        return new EntityCoordinates(map, tile.X + 0.5f, tile.Y + 0.5f);
    }

    /// <summary>A map of bare earth with air and gravity, its first chunk loaded.</summary>
    public static async Task<EntityUid> SetupGround(TestPair pair, bool lasts)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = (await pair.CreateTestMap()).MapUid;

        await server.WaitPost(() =>
        {
            var biomes = server.System<BiomeSystem>();
            biomes.EnsurePlanet(map, server.ResolveDependency<IPrototypeManager>().Index<BiomeTemplatePrototype>(Earth), 1);
            entMan.EnsureComponent<WGPlanetLayerComponent>(map);
            biomes.WgLoadChunk((map, entMan.GetComponent<BiomeComponent>(map), entMan.GetComponent<MapGridComponent>(map)), Vector2i.Zero);

            // The planet unloader keeps the held chunk either way.
            if (!lasts)
                entMan.RemoveComponent<WGPlanetLayerComponent>(map);
        });
        return map;
    }
}
