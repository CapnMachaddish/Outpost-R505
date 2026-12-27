#nullable enable
using System.Linq;
using Content.Server._WG.Cleaning;
using Content.Server.Decals;
using Content.Server.Fluids.Components;
using Content.Server.Fluids.EntitySystems;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids;
using Content.Shared.Interaction;
using Content.Shared.Timing;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Cleaning;

/// <summary>
/// Mapped grime saved with its cleanable flag off still washes off, a mop scrubs every cleanable decal, and a
/// cleanbot finds dirty tiles.
/// </summary>
[TestFixture]
[TestOf(typeof(WGDecalCleaningSystem))]
public sealed class DecalCleaningTest
{
    private static readonly ProtoId<ReagentPrototype> SpaceCleanerProto = "SpaceCleaner";

    private const string Dirt = "Dirt";
    private const string Splatter = "splatter";
    // A floor marking: not cleanable by default, so it must stay.
    private const string Marking = "WarnLineN";
    private static readonly Box2 Floor = new(-2, -2, 4, 4);

    [Test]
    public async Task SpaceCleanerTakesMappedGrime()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var decals = entMan.System<DecalSystem>();
        var mapSys = entMan.System<SharedMapSystem>();

        await server.WaitAssertion(() =>
        {
            LayFloor(entMan, map);
            var at = new EntityCoordinates(map.Grid, 0, 0);
            Assert.That(decals.TryAddDecal(Dirt, at, out _), Is.True);
            Assert.That(decals.TryAddDecal(Splatter, at, out _), Is.True);
            Assert.That(decals.TryAddDecal(Marking, at, out _), Is.True);
            Assert.That(decals.GetDecalsIntersecting(map.Grid, Floor).All(d => !d.Decal.Cleanable), Is.True);

            var grid = entMan.GetComponent<MapGridComponent>(map.Grid);
            server.ProtoMan.Index<ReagentPrototype>(SpaceCleanerProto)
                .ReactionTile(mapSys.GetTileRef(map.Grid, grid, Vector2i.Zero), FixedPoint2.New(5), entMan, null);

            var left = decals.GetDecalsIntersecting(map.Grid, Floor).Select(d => d.Decal.Id).ToList();
            Assert.That(left, Is.EquivalentTo(new[] { Marking }));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MopScrubsBareFloor()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var decals = entMan.System<DecalSystem>();
        var solutions = entMan.System<SharedSolutionContainerSystem>();

        await server.WaitAssertion(() =>
        {
            LayFloor(entMan, map);
            var at = new EntityCoordinates(map.Grid, 0, 0);
            Assert.That(decals.TryAddDecal(Dirt, at, out _), Is.True);
            Assert.That(decals.TryAddDecal(Splatter, at, out _, cleanable: true), Is.True);
            Assert.That(decals.TryAddDecal(Marking, at, out _), Is.True);

            var user = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid, 0.5f, 1.5f));
            var mop = entMan.SpawnAttachedTo("MopItem", new EntityCoordinates(map.Grid, 0.5f, 1.5f));
            entMan.RemoveComponent<UseDelayComponent>(mop);
            Assert.That(solutions.TryGetSolution(mop, AbsorbentComponent.SolutionName, out var soln, out _), Is.True);
            Assert.That(solutions.TryAddReagent(soln!.Value, "Water", 20), Is.True);

            entMan.System<SharedInteractionSystem>()
                .InteractDoAfter(user, mop, null, new EntityCoordinates(map.Grid, 0.5f, 0.5f), true);

            var left = decals.GetDecalsIntersecting(map.Grid, Floor).Select(d => d.Decal.Id).ToList();
            Assert.That(left, Is.EquivalentTo(new[] { Marking }));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A mop used on a wall, window or door takes the blood off it, with no dirty floor nearby; a clean wall costs no water.</summary>
    [TestCase("WallSolid", "WGWolfmedBloodSplatWall")]
    [TestCase("WallSolid", "RMCWallPropBloodWall")]
    [TestCase("Window", "WGWolfmedBloodSplatWall")]
    [TestCase("AirlockGlass", "WGWolfmedBloodSplatWall")]
    public async Task MopScrubsBloodOffWalls(string target, string blood)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var solutions = entMan.System<SharedSolutionContainerSystem>();

        await server.WaitAssertion(() =>
        {
            LayFloor(entMan, map);
            var wall = entMan.SpawnAttachedTo(target, new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            Assert.That(entMan.GetComponent<TransformComponent>(wall).Anchored, Is.True, "Precondition: the wall is fixed in place.");
            // Off the middle of its tile, as a mapped one can be, and one on the next tile, which stays.
            var splat = entMan.SpawnAttachedTo(blood, new EntityCoordinates(map.Grid, 0.5f, 0.9f));
            var next = entMan.SpawnAttachedTo(blood, new EntityCoordinates(map.Grid, 1.1f, 0.5f));

            var user = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid, 0.5f, 1.5f));
            var mop = entMan.SpawnAttachedTo("MopItem", new EntityCoordinates(map.Grid, 0.5f, 1.5f));
            entMan.RemoveComponent<UseDelayComponent>(mop);
            Assert.That(solutions.TryGetSolution(mop, AbsorbentComponent.SolutionName, out var soln, out var solution), Is.True);
            Assert.That(solutions.TryAddReagent(soln!.Value, "Water", 20), Is.True);

            bool Gone(EntityUid uid) => entMan.Deleted(uid) || entMan.IsQueuedForDeletion(uid);

            void MopWall()
            {
                entMan.System<SharedInteractionSystem>()
                    .InteractDoAfter(user, mop, wall, new EntityCoordinates(map.Grid, 0.5f, 0.5f), true);
            }

            MopWall();
            Assert.That(Gone(splat), Is.True, $"The mop left {blood} on the {target}.");
            Assert.That(Gone(next), Is.False, "The mop washed the next tile too.");

            var left = solution!.Volume;
            Assert.That(left, Is.LessThan(FixedPoint2.New(20)), "The wash used no water.");
            MopWall();
            Assert.That(solution.Volume, Is.EqualTo(left), "Mopping a clean wall used water.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A spray bottle of space cleaner takes the blood off the wall, window or door it is sprayed at.</summary>
    [TestCase("WallSolid", "WGWolfmedBloodSplatWall")]
    [TestCase("WallSolid", "RMCWallPropBloodWall")]
    [TestCase("Window", "WGWolfmedBloodSplatWall")]
    [TestCase("AirlockGlass", "WGWolfmedBloodSplatWall")]
    public async Task SprayedCleanerTakesBloodOffWalls(string target, string blood)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            LayFloor(entMan, map);
            var wall = new EntityCoordinates(map.Grid, 2.5f, 0.5f);
            entMan.SpawnAttachedTo(target, wall);
            var splat = entMan.SpawnAttachedTo(blood, wall);
            var user = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            var bottle = entMan.SpawnAttachedTo("SprayBottleSpaceCleaner", new EntityCoordinates(map.Grid, 0.5f, 0.5f));

            entMan.System<SpraySystem>().Spray((bottle, entMan.GetComponent<SprayComponent>(bottle)), user,
                entMan.System<SharedTransformSystem>().ToMapCoordinates(wall));
            Assert.That(entMan.Deleted(splat) || entMan.IsQueuedForDeletion(splat), Is.True, $"The spray left {blood} on the {target}.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The blood the Remade Director leaves on floors washes off, whether the mop is used on the mark or on the floor by it.</summary>
    [TestCase("WGRemadeSmear", true)]
    [TestCase("WGRemadeSmear", false)]
    [TestCase("WGRemadeSplatter", true)]
    [TestCase("WGRemadeSplatter", false)]
    public async Task MopScrubsRemadeBlood(string mark, bool onMark)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var solutions = entMan.System<SharedSolutionContainerSystem>();

        await server.WaitAssertion(() =>
        {
            LayFloor(entMan, map);
            var blood = entMan.SpawnAttachedTo(mark, new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            var user = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid, 0.5f, 1.5f));
            var mop = entMan.SpawnAttachedTo("MopItem", new EntityCoordinates(map.Grid, 0.5f, 1.5f));
            entMan.RemoveComponent<UseDelayComponent>(mop);
            Assert.That(solutions.TryGetSolution(mop, AbsorbentComponent.SolutionName, out var soln, out _), Is.True);
            Assert.That(solutions.TryAddReagent(soln!.Value, "Water", 20), Is.True);

            entMan.System<SharedInteractionSystem>()
                .InteractDoAfter(user, mop, onMark ? blood : null, new EntityCoordinates(map.Grid, 0.5f, 0.5f), true);
            Assert.That(entMan.Deleted(blood) || entMan.IsQueuedForDeletion(blood), Is.True, $"The mop left {mark} on the floor.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CleanbotPicksDirtyTile()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var decals = entMan.System<DecalSystem>();
        var cleaning = entMan.System<WGDecalCleaningSystem>();

        await server.WaitAssertion(() =>
        {
            LayFloor(entMan, map);
            Assert.That(decals.TryAddDecal(Marking, new EntityCoordinates(map.Grid, 1, 0), out _), Is.True);
            Assert.That(cleaning.TryPickDirtyTile(map.Grid, new System.Numerics.Vector2(0.5f, 0.5f), 10f, 4, out _), Is.False,
                "a floor marking is not dirt.");

            Assert.That(decals.TryAddDecal(Dirt, new EntityCoordinates(map.Grid, 3, 2), out _), Is.True);
            Assert.That(cleaning.TryPickDirtyTile(map.Grid, new System.Numerics.Vector2(0.5f, 0.5f), 10f, 4, out var tile), Is.True);
            Assert.That(tile, Is.EqualTo(new Vector2i(3, 2)));

            var grid = entMan.GetComponent<MapGridComponent>(map.Grid);
            Assert.That(cleaning.CleanTile(map.Grid, grid, tile, 10f), Is.GreaterThan(0f));
            Assert.That(cleaning.TryPickDirtyTile(map.Grid, new System.Numerics.Vector2(0.5f, 0.5f), 10f, 4, out _), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    private static void LayFloor(IEntityManager entMan, TestMapData map)
    {
        var mapSys = entMan.System<SharedMapSystem>();
        for (var x = 0; x < 4; x++)
        {
            for (var y = 0; y < 4; y++)
                mapSys.SetTile(map.Grid, new Vector2i(x, y), map.Tile.Tile);
        }
    }
}
