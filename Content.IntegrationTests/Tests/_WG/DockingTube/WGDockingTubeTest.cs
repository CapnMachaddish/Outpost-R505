#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._Mono.ShipRepair;
using Content.Server._NF.Shipyard.Systems;
using Content.Server._WG.DockingTube;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Cargo.Systems;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._Mono.ShipRepair.Components;
using Content.Shared._WG.DockingTube;
using Content.Shared.Atmos;
using Content.Shared.Wires;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.DockingTube;

/// <summary>
/// A docking tube goes out, takes its air from the ship and gives it back, holds a dock, tears, and never leaves a tile,
/// a thing or a person behind.
/// </summary>
[TestFixture]
[TestOf(typeof(WGDockingTubeSystem))]
public sealed partial class WGDockingTubeTest
{
    private const string Thing = "Crowbar";

    /// <summary>The room's outer edge: walls at 0 and 6, floor between.</summary>
    private const int Edge = 6;

    /// <summary>The housing stands in the south wall and faces out.</summary>
    private static readonly Vector2i Hatch = new(3, 0);

    [Test]
    public async Task ExtendsFillsAndRetractsWithoutLosingAirOrTiles()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var tubes = server.System<WGDockingTubeSystem>();
        var (grid, tube) = await BuildShip(pair);
        var tilesBefore = 0;
        var airBefore = 0f;

        await server.WaitAssertion(() =>
        {
            tilesBefore = Tiles(server, grid).Count;
            airBefore = Air(server, grid, tube);
            Assert.That(airBefore, Is.GreaterThan(100f), "Precondition: the room has air.");
            Assert.That(entMan.GetComponent<WGDockingHatchComponent>(tube).Locked, Is.True, "The hatch opens onto space.");
            Assert.That(tubes.TryExtend(tube), Is.True);
        });
        await pair.RunSeconds(20);

        await server.WaitAssertion(() =>
        {
            Assert.That(tube.Comp.State, Is.EqualTo(WGDockingTubeState.Out));
            Assert.That(tube.Comp.Sections, Has.Count.EqualTo(4));
            Assert.That(Tiles(server, grid), Has.Count.EqualTo(tilesBefore + 4));
            Assert.That(tube.Comp.FittedPort, Is.Not.Null);
            var port = entMan.GetComponent<TransformComponent>(tube.Comp.FittedPort!.Value);
            Assert.That(port.LocalPosition, Is.EqualTo(new Vector2(3.5f, -3.5f)), "The port isn't at the far end.");
            Assert.That(entMan.GetComponent<WGDockingHatchComponent>(tube).Locked, Is.False);
            Assert.That(entMan.HasComponent<WGDockingTubeActiveComponent>(tube), Is.False, "It still runs while out and idle.");

            var inside = server.System<AtmosphereSystem>().GetTileMixture(grid.Owner, null, new Vector2i(3, -2), true);
            Assert.That(inside!.Pressure, Is.GreaterThan(50f), "The passage can't be breathed in.");
            Assert.That(Air(server, grid, tube), Is.EqualTo(airBefore).Within(1).Percent, "Extending made or lost air.");

            var pricing = server.System<PricingSystem>();
            Assert.That(tube.Comp.Sections.Sum(uid => pricing.GetPrice(uid)) + pricing.GetPrice(tube.Comp.FittedPort.Value), Is.Zero);
            Assert.That(tubes.TryRetract(tube), Is.True);
        });
        await pair.RunSeconds(8);

        await server.WaitAssertion(() =>
        {
            Assert.That(tube.Comp.State, Is.EqualTo(WGDockingTubeState.Stowed));
            Assert.That(tube.Comp.Torn, Is.False);
            Assert.That(Tiles(server, grid), Has.Count.EqualTo(tilesBefore));
            Assert.That(entMan.EntityQuery<WGDockingTubePartComponent>(true), Is.Empty);
            Assert.That(Air(server, grid, tube), Is.EqualTo(airBefore).Within(1).Percent, "Retracting made or lost air.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StopsShortOfAnotherHullWithoutMovingIt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var (grid, tube) = await BuildShip(pair);
        EntityUid other = default;
        Vector2 at = default;

        await server.WaitPost(() =>
        {
            other = Deck(server, grid, new Vector2(3f, -4f)).Grid;
            at = server.System<SharedTransformSystem>().GetWorldPosition(other);
            server.System<WGDockingTubeSystem>().TryExtend(tube);
        });
        await pair.RunSeconds(6);

        await server.WaitAssertion(() =>
        {
            Assert.That(tube.Comp.Sections.Count, Is.InRange(1, 3));
            Assert.That(tube.Comp.FittedPort, Is.Not.Null, "A short passage still gets its port.");
            Assert.That((server.System<SharedTransformSystem>().GetWorldPosition(other) - at).Length(), Is.LessThan(0.05f));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NeverRetractsOnAPersonOrAThing()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var tubes = server.System<WGDockingTubeSystem>();
        var (grid, tube) = await BuildShip(pair);
        await server.WaitPost(() => tubes.TryExtend(tube));
        await pair.RunSeconds(20);

        await server.WaitAssertion(() =>
        {
            foreach (var id in new[] { Thing, "MobHuman" })
            {
                var inside = entMan.SpawnAttachedTo(id, At(grid, new Vector2i(3, -2)));
                Assert.That(tubes.TryRetract(tube), Is.False, $"It retracted on {id}.");
                Assert.That(tube.Comp.State, Is.EqualTo(WGDockingTubeState.Out));
                entMan.DeleteEntity(inside);
            }

            Assert.That(tubes.TryRetract(tube), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LosingASectionTearsItAndLeavesThingsInSpace()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var tubes = server.System<WGDockingTubeSystem>();
        var (grid, tube) = await BuildShip(pair);
        var before = 0;
        EntityUid thing = default;
        await server.WaitPost(() =>
        {
            before = Tiles(server, grid).Count;
            tubes.TryExtend(tube);
        });
        await pair.RunSeconds(20);
        await server.WaitPost(() =>
        {
            thing = entMan.SpawnAttachedTo(Thing, At(grid, new Vector2i(3, -3)));
            entMan.DeleteEntity(tube.Comp.Sections[1]);
        });
        await pair.RunSeconds(8);

        await server.WaitAssertion(() =>
        {
            Assert.That(tube.Comp.Torn, Is.True);
            Assert.That(Tiles(server, grid), Has.Count.EqualTo(before));
            Assert.That(entMan.EntityQuery<WGDockingTubePartComponent>(true), Is.Empty);
            Assert.That(entMan.EntityExists(thing), Is.True, "What was inside is gone.");
            Assert.That(entMan.GetComponent<TransformComponent>(thing).GridUid, Is.Null, "What was inside isn't in space.");
            Assert.That(tubes.TryExtend(tube), Is.False, "It extends again without a repair.");
            Assert.That(entMan.GetComponent<WGDockingHatchComponent>(tube).Locked, Is.True);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>However the housing goes, the passage goes with it, and what was inside is in space.</summary>
    [Test]
    public async Task LosingTheHousingClearsThePassage()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (grid, tube) = await BuildShip(pair);
        var before = 0;
        EntityUid thing = default;
        await server.WaitPost(() =>
        {
            before = Tiles(server, grid).Count;
            server.System<WGDockingTubeSystem>().TryExtend(tube);
        });
        await pair.RunSeconds(20);
        await server.WaitPost(() =>
        {
            thing = entMan.SpawnAttachedTo(Thing, At(grid, new Vector2i(3, -3)));
            entMan.DeleteEntity(tube);
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(Tiles(server, grid), Has.Count.EqualTo(before));
            Assert.That(entMan.EntityQuery<WGDockingTubePartComponent>(true), Is.Empty);
            Assert.That(entMan.EntityExists(thing), Is.True);
            Assert.That(entMan.GetComponent<TransformComponent>(thing).GridUid, Is.Null);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The housing can't be opened up while its passage is out, nor extend while it is open.</summary>
    [Test]
    public async Task PanelAndPassageAreNeverOpenTogether()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var tubes = server.System<WGDockingTubeSystem>();
        var wires = server.System<SharedWiresSystem>();
        var (_, tube) = await BuildShip(pair);

        await server.WaitAssertion(() =>
        {
            var panel = entMan.GetComponent<WiresPanelComponent>(tube);
            Assert.That(wires.TogglePanel(tube, panel, true), Is.True);
            Assert.That(tubes.TryExtend(tube), Is.False, "It extended with its panel open.");
            Assert.That(wires.TogglePanel(tube, panel, false), Is.True);
            Assert.That(tubes.TryExtend(tube), Is.True);
            Assert.That(wires.TogglePanel(tube, panel, true), Is.False, "The panel opened with the passage on its way out.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Something that turns up at its end sends a retracting passage back out, and it can be retracted later.</summary>
    [Test]
    public async Task InterruptedRetractGoesBackOut()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var tubes = server.System<WGDockingTubeSystem>();
        var (grid, tube) = await BuildShip(pair);
        await server.WaitPost(() => tubes.TryExtend(tube));
        await pair.RunSeconds(20);
        await server.WaitPost(() => tubes.TryRetract(tube));
        for (var i = 0; i < 40 && tube.Comp.Sections.Count > 3; i++)
        {
            await pair.RunTicksSync(5);
        }

        EntityUid thing = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(tube.Comp.Sections, Has.Count.EqualTo(3), "Precondition: part of it is still out.");
            thing = entMan.SpawnAttachedTo(Thing, At(grid, new Vector2i(3, -tube.Comp.Sections.Count)));
        });
        await pair.RunSeconds(20);

        await server.WaitAssertion(() =>
        {
            Assert.That(tube.Comp.State, Is.EqualTo(WGDockingTubeState.Out), "It hangs half retracted.");
            Assert.That(tube.Comp.FittedPort, Is.Not.Null);
            Assert.That(entMan.EntityExists(thing), Is.True);
            entMan.DeleteEntity(thing);
            Assert.That(tubes.TryRetract(tube), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A repair snapshot taken while the passage is out holds none of its floor.</summary>
    [Test]
    public async Task RepairSnapshotLeavesThePassageOut()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (grid, tube) = await BuildShip(pair);
        await server.WaitPost(() => server.System<WGDockingTubeSystem>().TryExtend(tube));
        await pair.RunSeconds(20);

        await server.WaitAssertion(() =>
        {
            Assert.That(tube.Comp.Sections, Is.Not.Empty);
            server.System<ShipRepairSystem>().GenerateRepairData(grid);
            var floor = server.ResolveDependency<ITileDefinitionManager>()["WGDockingTubeFloor"].TileId;
            var tiles = entMan.GetComponent<ShipRepairDataComponent>(grid).Chunks.Values.SelectMany(chunk => chunk.Tiles).ToList();
            Assert.That(tiles, Is.Not.Empty);
            Assert.That(tiles, Has.None.EqualTo((int) floor));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Nor does it hold what is fixed to that floor, which a rebuild would put in space. What is on the hull stays in it.</summary>
    [Test]
    public async Task RepairSnapshotLeavesOutWhatStandsInThePassage()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (grid, tube) = await BuildShip(pair);
        await server.WaitPost(() => server.System<WGDockingTubeSystem>().TryExtend(tube));
        await pair.RunSeconds(20);

        await server.WaitAssertion(() =>
        {
            Assert.That(tube.Comp.Sections, Has.Count.EqualTo(4));
            var inside = entMan.SpawnAttachedTo("WallSolid", At(grid, new Vector2i(3, -2)));
            var aboard = entMan.SpawnAttachedTo("WallSolid", At(grid, new Vector2i(3, 3)));
            Assert.That(entMan.GetComponent<TransformComponent>(inside).Anchored, Is.True, "Precondition: it is fixed to the passage.");
            server.System<ShipRepairSystem>().GenerateRepairData(grid);
            var recorded = entMan.GetComponent<ShipRepairDataComponent>(grid).Chunks.Values
                .SelectMany(chunk => chunk.Entities.Values)
                .Select(spec => spec.OriginalEntity)
                .ToList();
            Assert.That(recorded, Does.Contain(entMan.GetNetEntity(aboard)));
            Assert.That(recorded, Does.Not.Contain(entMan.GetNetEntity(inside)));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A ship docked askew is pressed flush, and that alone must not count as a load.</summary>
    [TestCase(0f)]
    [TestCase(8f)]
    public async Task HoldsADockUntilAJump(float skew)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var tubes = server.System<WGDockingTubeSystem>();
        var docking = server.System<DockingSystem>();
        var (grid, tube) = await BuildShip(pair);
        await server.WaitPost(() => tubes.TryExtend(tube));
        await pair.RunSeconds(20);

        (EntityUid Grid, EntityUid Dock) other = default;
        await server.WaitAssertion(() =>
        {
            other = Deck(server, grid, new Vector2(3f, -5.1f), skew);
            var port = tube.Comp.FittedPort!.Value;
            var ours = new Entity<DockingComponent>(port, entMan.GetComponent<DockingComponent>(port));
            var theirs = new Entity<DockingComponent>(other.Dock, entMan.GetComponent<DockingComponent>(other.Dock));
            Assert.That(docking.CanDock(ours, theirs), Is.True, "The ports line up, but don't dock.");
            Assert.That(docking.GetDockingConfig(other.Grid, grid), Is.Null, "An autopilot would dock with the tube.");
            docking.Dock(ours, theirs);
            Assert.That(tubes.TryRetract(tube), Is.False, "It retracted while docked.");
        });
        await pair.RunSeconds(10);

        await server.WaitAssertion(() =>
        {
            Assert.That(tube.Comp.Torn, Is.False, "It tore with both ships at rest.");
            Assert.That(entMan.GetComponent<DockingComponent>(other.Dock).Docked, Is.True);

            entMan.SpawnAttachedTo(Thing, At(grid, new Vector2i(3, -3)));
            tubes.TearForJump(other.Grid);
            Assert.That(tube.Comp.Torn, Is.True, "The other ship's jump didn't tear it.");
            Assert.That(entMan.GetComponent<DockingComponent>(other.Dock).Docked, Is.False, "The ships are still joined.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SavedShipHasNoPassageAndKeepsWhatWasInIt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var shipyard = server.System<ShipyardSystem>();
        var (grid, tube) = await BuildShip(pair);
        var before = 0;
        await server.WaitPost(() =>
        {
            before = Tiles(server, grid).Count;
            server.System<WGDockingTubeSystem>().TryExtend(tube);
        });
        await pair.RunSeconds(20);

        await server.WaitAssertion(() =>
        {
            entMan.SpawnAttachedTo(Thing, At(grid, new Vector2i(3, -3)));
            Assert.That(shipyard.TrySaveShip(grid, out var data), Is.True);
            Assert.That(data, Does.Not.Contain("WGDockingTubeSection").And.Not.Contain("WGDockingTubePort"));

            Assert.That(shipyard.TryAddSavedShip(data!, out var loaded), Is.True);
            var copy = new Entity<MapGridComponent>(loaded!.Value, entMan.GetComponent<MapGridComponent>(loaded.Value));
            Assert.That(Tiles(server, copy), Has.Count.EqualTo(before));
            var aboard = new List<string?>();
            var children = entMan.GetComponent<TransformComponent>(copy).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                aboard.Add(entMan.GetComponent<MetaDataComponent>(child).EntityPrototype?.ID);
            }

            Assert.That(aboard, Does.Contain(Thing), "What was in the passage didn't come along.");
            Assert.That(aboard, Does.Contain("WGDockingTube"));
            entMan.DeleteEntity(copy);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A walled room full of air with a powered housing in its south wall.</summary>
    private static async Task<(Entity<MapGridComponent> Grid, Entity<WGDockingTubeComponent> Tube)> BuildShip(TestPair pair)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid tube = default;
        await server.WaitPost(() =>
        {
            var tiles = new List<(Vector2i, Tile)>();
            for (var x = 0; x <= Edge; x++)
            {
                for (var y = 0; y <= Edge; y++)
                {
                    tiles.Add((new Vector2i(x, y), map.Tile.Tile));
                }
            }

            server.System<SharedMapSystem>().SetTiles(map.Grid.Owner, map.Grid.Comp, tiles);
            foreach (var (index, _) in tiles)
            {
                if ((index.X is 0 or Edge || index.Y is 0 or Edge) && index != Hatch)
                    entMan.SpawnAttachedTo("WallSolid", At(map.Grid, index));
            }

            tube = entMan.SpawnAttachedTo("WGDockingTube", At(map.Grid, Hatch));
            var power = entMan.GetComponent<ApcPowerReceiverComponent>(tube);
            power.NeedsPower = false;
            power.Powered = true;
            entMan.EnsureComponent<GridAtmosphereComponent>(map.Grid);
        });

        await server.WaitRunTicks(30);
        await server.WaitPost(() =>
        {
            var atmos = server.System<AtmosphereSystem>();
            for (var x = 1; x < Edge; x++)
            {
                for (var y = 1; y < Edge; y++)
                {
                    atmos.GetTileMixture(map.Grid.Owner, null, new Vector2i(x, y), true)!.AdjustMoles(Gas.Nitrogen, Atmospherics.MolesCellStandard);
                }
            }
        });
        await pair.RunSeconds(2);

        return (map.Grid, (tube, entMan.GetComponent<WGDockingTubeComponent>(tube)));
    }

    /// <summary>A bare deck with a docking airlock facing north on its first tile, at a spot in another grid's frame.</summary>
    private static (EntityUid Grid, EntityUid Dock) Deck(Robust.UnitTesting.RobustIntegrationTest.ServerIntegrationInstance server,
        EntityUid beside, Vector2 at, float skew = 0f)
    {
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var xforms = server.System<SharedTransformSystem>();
        var deck = maps.CreateGridEntity(entMan.GetComponent<TransformComponent>(beside).MapID);
        for (var x = 0; x < 3; x++)
        {
            maps.SetTile(deck.Owner, deck.Comp, new Vector2i(x, 0), new Tile(1));
        }

        // Turned about the airlock, so the ports still line up.
        var turn = Angle.FromDegrees(skew);
        var middle = new Vector2(0.5f, 0.5f);
        xforms.SetWorldPositionRotation(deck.Owner, xforms.GetWorldPosition(beside) + at + middle - turn.RotateVec(middle), turn);
        var dock = entMan.SpawnAttachedTo("AirlockShuttle", At(deck.Owner, Vector2i.Zero));
        xforms.SetLocalRotation(dock, new Vector2(0f, 1f).ToWorldAngle());
        return (deck.Owner, dock);
    }

    internal static EntityCoordinates At(EntityUid grid, Vector2i tile) => new(grid, new Vector2(tile.X + 0.5f, tile.Y + 0.5f));

    private static List<TileRef> Tiles(Robust.UnitTesting.RobustIntegrationTest.ServerIntegrationInstance server, Entity<MapGridComponent> grid)
    {
        var all = new List<TileRef>();
        foreach (var tile in server.System<SharedMapSystem>().GetAllTiles(grid.Owner, grid.Comp))
        {
            all.Add(tile);
        }

        return all;
    }

    /// <summary>All the gas aboard, with what the housing keeps.</summary>
    private static float Air(Robust.UnitTesting.RobustIntegrationTest.ServerIntegrationInstance server, EntityUid grid, Entity<WGDockingTubeComponent> tube)
    {
        return server.System<AtmosphereSystem>().GetAllMixtures(grid).Where(mix => !mix.Immutable).Sum(mix => mix.TotalMoles) + tube.Comp.Reserve.TotalMoles;
    }
}
