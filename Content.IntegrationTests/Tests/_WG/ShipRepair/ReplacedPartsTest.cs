#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._Mono.ShipRepair;
using Content.Server._WG.Drydock;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._Crescent.Hardpoints;
using Content.Shared._Mono.ShipRepair.Components;
using Content.Shared._WG.Drydock;
using Content.Shared._WG.ShipRepair;
using Content.Shared.Atmos.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.ShipRepair;

/// <summary>
/// Repairs leave what a player built over the ship's own parts alone (report 2096), and rebuild a gun that was knocked
/// loose but is still aboard (reports 2143 and 2144).
/// </summary>
[TestFixture]
[TestOf(typeof(WGHullSectionSystem))]
public sealed class ReplacedPartsTest
{
    /// <summary>A large thruster stands on this tile and covers the one to its right and the two below.</summary>
    private static readonly Vector2i LargeTile = new(2, 3);

    private static readonly Vector2i UnderLeft = new(2, 2);
    private static readonly Vector2i UnderRight = new(3, 2);
    private static readonly Vector2i Beside = new(4, 2);

    /// <summary>A large thruster over a removed small one and a torn-out wall stops both coming back; a wall beside it still does.</summary>
    [Test]
    public async Task LargeThrusterCoversWhatItReplaced()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid grid = map.Grid;

        await server.WaitAssertion(() =>
        {
            SetFloor(pair, grid, 6);
            var gone = new[]
            {
                Spawn(pair, grid, "Thruster", UnderLeft),
                Spawn(pair, grid, "WallSolid", UnderRight),
                Spawn(pair, grid, "Grille", LargeTile),
                Spawn(pair, grid, "WallSolid", Beside),
            };
            server.System<ShipRepairSystem>().GenerateRepairData(grid);
            foreach (var uid in gone)
                em.DeleteEntity(uid);

            var large = Spawn(pair, grid, "ThrusterLarge", LargeTile);
            Assert.Multiple(() =>
            {
                Assert.That(Rebuilds(pair, grid), Is.EqualTo(new[] { "WallSolid" }), "Only the wall beside the large thruster should be rebuilt.");
                Assert.That(Taken(pair, grid, "Thruster"), Is.True, "The repair tool should refuse the thruster under it too.");
            });

            em.DeleteEntity(large);
            Assert.That(Rebuilds(pair, grid), Is.EquivalentTo(new[] { "Thruster", "WallSolid", "Grille", "WallSolid" }),
                "With the large thruster gone the ship's own parts should come back.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A wall built on any tile of the ship's own large thruster stops it coming back; one beside it doesn't.</summary>
    [Test]
    public async Task PartBuiltInALargeThrustersPlaceBlocksIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid grid = map.Grid;

        await server.WaitAssertion(() =>
        {
            SetFloor(pair, grid, 6);
            var large = Spawn(pair, grid, "ThrusterLarge", LargeTile);
            server.System<ShipRepairSystem>().GenerateRepairData(grid);
            em.DeleteEntity(large);

            Spawn(pair, grid, "WallSolid", Beside);
            Assert.That(Rebuilds(pair, grid), Is.EqualTo(new[] { "ThrusterLarge" }), "A wall beside the thruster is not in its way.");

            Spawn(pair, grid, "WallSolid", UnderRight);
            Assert.That(Rebuilds(pair, grid), Is.Empty, "The large thruster would be built through a wall.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Parts the ship was designed with overlap each other freely.</summary>
    [Test]
    public async Task DesignedOverlapIsRebuilt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        EntityUid grid = map.Grid;

        await server.WaitAssertion(() =>
        {
            SetFloor(pair, grid, 6);
            Spawn(pair, grid, "ThrusterLarge", LargeTile);
            var wall = Spawn(pair, grid, "WallSolid", UnderRight);
            server.System<ShipRepairSystem>().GenerateRepairData(grid);

            server.EntMan.DeleteEntity(wall);
            Assert.That(Rebuilds(pair, grid), Is.EqualTo(new[] { "WallSolid" }));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A gun knocked off its hardpoint but still aboard is rebuilt in place, and the loose one goes; a staff fix leaves it be.</summary>
    [Test]
    public async Task LooseGunAboardIsRebuilt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid grid = map.Grid;
        var drydock = server.System<WGDrydockSystem>();
        EntityUid gun = default, hardpoint = default;

        await server.WaitAssertion(() =>
        {
            SetFloor(pair, grid, 6);
            hardpoint = Spawn(pair, grid, "HardpointEnergyHeavy", UnderLeft);
            gun = Spawn(pair, grid, "WeaponTurretSunder", UnderLeft);
            server.System<ShipRepairSystem>().GenerateRepairData(grid);

            var xforms = server.System<SharedTransformSystem>();
            xforms.Unanchor(gun);
            xforms.SetLocalPosition(gun, new Vector2(4.5f, 4.5f));
            Assert.That(em.GetComponent<TransformComponent>(gun).GridUid, Is.EqualTo(grid), "Precondition: the gun is still aboard.");

            Assert.That(drydock.BuildFreeRepairItems(grid).Any(i => i.Kind == WGDrydockWorkKind.Entity), Is.False,
                "A staff fix must leave a part a player may have unbolted.");
            var items = drydock.BuildRepairItems(grid, new WGDrydockConsoleComponent { Berth = "T" })
                .Where(i => i.Kind == WGDrydockWorkKind.Entity).ToList();
            Assert.That(items, Has.Count.EqualTo(1), "A gun lying loose aboard should be listed for rebuild.");
            drydock.ApplyItem(grid, items[0]);
        });

        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            var mounted = em.GetComponent<HardpointComponent>(hardpoint).anchoring;
            Assert.Multiple(() =>
            {
                Assert.That(em.Deleted(gun), Is.True, "The loose gun should go when its replacement is built.");
                Assert.That(mounted, Is.Not.Null.And.Not.EqualTo(gun), "The rebuilt gun should take the hardpoint.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Anything but a gun lying loose aboard is left alone, full or empty: what it holds would be deleted with it.</summary>
    [TestCase("AmmoLoader")]
    [TestCase("SuitStorageBase")]
    public async Task LooseMachineIsLeftAlone(string proto)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid grid = map.Grid;

        await server.WaitAssertion(() =>
        {
            SetFloor(pair, grid, 6);
            var machine = Spawn(pair, grid, proto, UnderLeft);
            server.System<ShipRepairSystem>().GenerateRepairData(grid);
            server.System<SharedTransformSystem>().Unanchor(machine);
            Assert.That(Rebuilds(pair, grid), Is.Empty, "A loose machine would be replaced, and lost with what it holds.");

            em.DeleteEntity(machine);
            Assert.That(Rebuilds(pair, grid), Is.EqualTo(new[] { proto }), "Precondition: the ship's repair snapshot has the machine.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Fixed parts that ships are mapped with and that used to be left out of the repair snapshot.</summary>
    private static readonly string[] FixedParts =
    {
        "WGTractorBeamEmitter", "WGTractorBeamEmitterSmall", "WGComputerTractorBeam", "MachineSalvageRadar",
        "SinkEmpty", "Sink", "SinkWide", "WGShower", "FloorDrain", "AirSensor", "FireAlarm", "CrewMonitoringServer",
        "ComputerIFF", "ComputerTabletopIFF", "NuclearReactorMonitor", "GasTurbineMonitor", "Stairs", "StairStageDark",
    };

    /// <summary>
    /// Destroyed tractor beams, salvage radars, sinks and other fixed parts are rebuilt (reports 2212, 2213, 2254 and 2402).
    /// </summary>
    [Test]
    public async Task FixedPartsAreRebuilt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid grid = map.Grid;

        await server.WaitAssertion(() =>
        {
            SetFloor(pair, grid, 6);
            var sink = em.SpawnAttachedTo("SinkEmpty", new EntityCoordinates(grid, 5.5f, 5.5f));
            Assert.That(em.GetComponent<TransformComponent>(sink).Anchored, Is.True, "A sink has to spawn anchored: the snapshot skips loose parts.");
            em.DeleteEntity(sink);

            var parts = FixedParts.Select((proto, i) => Spawn(pair, grid, proto, new Vector2i(i % 6, i / 6))).ToArray();
            server.System<ShipRepairSystem>().GenerateRepairData(grid);
            foreach (var uid in parts)
                em.DeleteEntity(uid);

            Assert.That(Rebuilds(pair, grid), Is.EquivalentTo(FixedParts));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A rebuilt vent goes back on the pipe layer the ship was mapped with (report 2574).</summary>
    [Test]
    public async Task RebuiltVentKeepsItsPipeLayer()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid grid = map.Grid;

        await server.WaitAssertion(() =>
        {
            SetFloor(pair, grid, 6);
            var vent = Spawn(pair, grid, "GasVentPump", UnderLeft);
            server.System<AtmosPipeLayersSystem>().SetPipeLayer((vent, em.GetComponent<AtmosPipeLayersComponent>(vent)), AtmosPipeLayer.Secondary);
            server.System<ShipRepairSystem>().GenerateRepairData(grid);
            em.DeleteEntity(vent);

            var drydock = server.System<WGDrydockSystem>();
            var items = drydock.BuildRepairItems(grid, new WGDrydockConsoleComponent { Berth = "T" })
                .Where(i => i.Kind == WGDrydockWorkKind.Entity)
                .ToArray();
            Assert.That(items, Has.Length.EqualTo(1), "Precondition: the vent is listed for a rebuild.");
            drydock.ApplyItem(grid, items[0]);

            var spec = em.GetComponent<ShipRepairDataComponent>(grid).Chunks.Values.SelectMany(chunk => chunk.Entities.Values).Single();
            var rebuilt = em.GetEntity(spec.OriginalEntity!.Value);
            Assert.That(em.GetComponent<AtmosPipeLayersComponent>(rebuilt).CurrentPipeLayer, Is.EqualTo(AtmosPipeLayer.Secondary),
                "The rebuilt vent came back on another pipe layer.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The prototypes a drydock would rebuild on the ship, in the order it lists them.</summary>
    private static string[] Rebuilds(TestPair pair, EntityUid grid)
    {
        return pair.Server.System<WGDrydockSystem>()
            .BuildRepairItems(grid, new WGDrydockConsoleComponent { Berth = "T" })
            .Where(i => i.Kind == WGDrydockWorkKind.Entity)
            .Select(i => i.Prototype!.Value.Id)
            .ToArray();
    }

    /// <summary>Whether the repair tool's own check finds the spot of the snapshot's one part of a prototype taken.</summary>
    private static bool Taken(TestPair pair, EntityUid grid, string proto)
    {
        var em = pair.Server.EntMan;
        var data = em.GetComponent<ShipRepairDataComponent>(grid);
        var spec = data.Chunks.Values.SelectMany(chunk => chunk.Entities.Values).Single(s => data.EntityPalette[s.ProtoIndex].Id == proto);
        return pair.Server.System<WGHullSectionSystem>().IsSpotTaken((grid, em.GetComponent<MapGridComponent>(grid)), spec, data);
    }

    private static void SetFloor(TestPair pair, EntityUid grid, int size)
    {
        Drydock.DrydockTest.SetFloor(pair, grid, size);
    }

    private static EntityUid Spawn(TestPair pair, EntityUid grid, string proto, Vector2i tile)
    {
        return Drydock.DrydockTest.SpawnAnchored(pair, grid, proto, tile);
    }
}
