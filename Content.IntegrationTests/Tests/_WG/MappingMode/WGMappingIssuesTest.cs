#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.MappingMode;
using Content.Server._WG.MappingMode.Issues;
using Content.Server.Atmos.Components;
using Content.Server.Singularity.Components;
using Content.Shared._WG.MappingMode.Issues;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using static Content.IntegrationTests.Tests._WG.MappingMode.WGMappingModeTestUtil;

namespace Content.IntegrationTests.Tests._WG.MappingMode;

/// <summary>
/// The issues checker on a session: a bare grid fails every ship rule and each clears as its part is placed; the map
/// rules find doubled, loose, unsaved and denied entities; a second grid turns the ship check into a grid count.
/// </summary>
[TestFixture]
public sealed class WGMappingIssuesTest
{
    private const string Mob = "WGMappingIssuesTestMob";
    private const string Spawner = "WGMappingIssuesTestSpawner";

    // A prototype the map file drops, and the spawner that places it; live mobs all carry a denied ghost role.
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGMappingIssuesTestMob
  save: false

- type: entity
  id: WGMappingIssuesTestSpawner
  components:
  - type: ConditionalSpawner
    prototypes:
    - WGMappingIssuesTestMob
";

    private static readonly string[] ShipErrors =
    {
        WGMappingIssueCatalog.ShipNoConsole,
        WGMappingIssueCatalog.ShipNoDock,
        WGMappingIssueCatalog.ShipNoThruster,
        WGMappingIssueCatalog.ShipNoGyroscope,
        WGMappingIssueCatalog.ShipNoPowerSource,
        WGMappingIssueCatalog.ShipNoApc,
        WGMappingIssueCatalog.ShipNoBattery,
    };

    /// <summary>The part that clears each ship rule, placed in order along the grid's middle row.</summary>
    private static readonly (string Rule, string Prototype)[] Parts =
    {
        (WGMappingIssueCatalog.ShipNoConsole, "ComputerShuttle"),
        (WGMappingIssueCatalog.ShipNoDock, "AirlockShuttle"),
        (WGMappingIssueCatalog.ShipNoThruster, "Thruster"),
        (WGMappingIssueCatalog.ShipNoGyroscope, "Gyroscope"),
        (WGMappingIssueCatalog.ShipNoPowerSource, "GeneratorBasic"),
        (WGMappingIssueCatalog.ShipNoApc, "APCBasic"),
        (WGMappingIssueCatalog.ShipNoBattery, "SMESBasic"),
        (WGMappingIssueCatalog.ShipNoSpawnPoint, "SpawnPointLatejoin"),
    };

    private static List<string> Ids(IEnumerable<WGMappingIssue> issues)
    {
        return issues.Select(issue => issue.RuleId).ToList();
    }

    private static Entity<MapGridComponent> MakeGrid(IEntityManager entMan, MapSystem mapSys,
        ITileDefinitionManager tileDefs, EntityUid map, int width, int height)
    {
        var grid = mapSys.CreateGridEntity(entMan.GetComponent<MapComponent>(map).MapId);
        var plating = new Tile(tileDefs["Plating"].TileId);
        var cells = new List<(Vector2i, Tile)>();
        for (var x = 0; x < width; x++)
        {
            for (var y = 0; y < height; y++)
            {
                cells.Add((new Vector2i(x, y), plating));
            }
        }

        mapSys.SetTiles(grid, grid.Comp, cells);
        return grid;
    }

    [Test]
    public async Task ShipRulesClearAsPartsArePlaced()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var server = pair.Server;
        var entMan = server.EntMan;
        var mapping = entMan.System<WGMappingModeSystem>();
        var issues = entMan.System<WGMappingIssuesSystem>();
        var mapSys = entMan.System<MapSystem>();
        var meta = entMan.System<MetaDataSystem>();
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        await Enable(pair);
        var a = (await AddMappers(pair, 1))[0];

        await server.WaitAssertion(() =>
        {
            Assert.That(mapping.TryCreateSession(a, "Issues Ship", out var created), Is.True);
            var session = created!;

            // An empty level is a map issue and a ship grid count.
            Assert.That(Ids(issues.Check(session, WGMappingIssueScope.Map)),
                Is.EqualTo(new[] { WGMappingIssueCatalog.MapLevelEmpty }));
            Assert.That(Ids(issues.Check(session, WGMappingIssueScope.Ship)),
                Is.EqualTo(new[] { WGMappingIssueCatalog.ShipGridCount }));

            // A bare 9x3 plating grid: every ship error, the name and spawn warnings and the atmos note.
            var grid = MakeGrid(entMan, mapSys, tileDefs, session.RootMap, 9, 3);
            var found = issues.Check(session, WGMappingIssueScope.Ship, out var summary);
            Assert.Multiple(() =>
            {
                Assert.That(Ids(found), Is.SupersetOf(ShipErrors));
                Assert.That(Ids(found), Does.Contain(WGMappingIssueCatalog.ShipNoName));
                Assert.That(Ids(found), Does.Contain(WGMappingIssueCatalog.ShipNoSpawnPoint));
                Assert.That(Ids(found), Does.Contain(WGMappingIssueCatalog.ShipNoAtmos));
                Assert.That(Ids(found), Does.Contain(WGMappingIssueCatalog.ShipAppraisalZero), "Bare plating appraises at nothing.");
                Assert.That(Ids(found), Does.Not.Contain(WGMappingIssueCatalog.ShipGridCount));
                Assert.That(Ids(found), Does.Not.Contain(WGMappingIssueCatalog.ShipNoFloor));
                Assert.That(found.Select(issue => issue.Severity), Is.Ordered, "Errors come first, then warnings, then notes.");
                Assert.That(issues.HasErrors(session, WGMappingIssueScope.Ship), Is.True);
                Assert.That(summary.Levels, Is.EqualTo(1));
                Assert.That(summary.Grids, Is.EqualTo(1));
                Assert.That(summary.Tiles, Is.EqualTo(27));
                Assert.That(summary.Entities, Is.Zero);
            });

            meta.SetEntityName(grid, "Issues Ship");
            Assert.That(Ids(issues.Check(session, WGMappingIssueScope.Ship)),
                Does.Not.Contain(WGMappingIssueCatalog.ShipNoName));

            // Each part clears its rule and no other rule appears.
            var x = 0;
            foreach (var (rule, prototype) in Parts)
            {
                var before = Ids(issues.Check(session, WGMappingIssueScope.Ship));
                Assert.That(before, Does.Contain(rule), $"{rule} should stand before {prototype} is placed.");
                entMan.SpawnAttachedTo(prototype, new EntityCoordinates(grid, x++ + 0.5f, 1.5f));
                var after = Ids(issues.Check(session, WGMappingIssueScope.Ship));
                Assert.That(after, Does.Not.Contain(rule), $"{prototype} should clear {rule}.");
                Assert.That(after.Except(before), Is.Empty, $"{prototype} should raise nothing new.");
            }

            found = issues.Check(session, WGMappingIssueScope.Ship, out summary);
            Assert.Multiple(() =>
            {
                Assert.That(issues.HasErrors(session, WGMappingIssueScope.Ship), Is.False, string.Join(", ", Ids(found)));
                Assert.That(Ids(found), Is.EqualTo(new[] { WGMappingIssueCatalog.ShipNoAtmos }));
                Assert.That(summary.Appraisal, Is.Positive);
                Assert.That(summary.Entities, Is.AtLeast(Parts.Length), "Parts and whatever they hold.");
            });

            // A pipe is enough for the atmos note.
            entMan.SpawnAttachedTo("GasPipeStraight", new EntityCoordinates(grid, 8.5f, 0.5f));
            Assert.That(issues.Check(session, WGMappingIssueScope.Ship), Is.Empty);

            // A price under the appraisal fails the shipyard's floor; the generated price passes.
            var floorIssues = issues.Check(session, WGMappingIssueScope.Ship, price: 1);
            Assert.That(Ids(floorIssues), Is.EqualTo(new[] { WGMappingIssueCatalog.ShipPriceFloor }));
            Assert.That(issues.HasErrors(session, WGMappingIssueScope.Ship, price: 1), Is.True);

            // A second grid is one ship issue; the map check still passes.
            MakeGrid(entMan, mapSys, tileDefs, session.RootMap, 2, 2);
            Assert.That(Ids(issues.Check(session, WGMappingIssueScope.Ship)),
                Is.EqualTo(new[] { WGMappingIssueCatalog.ShipGridCount }));
            Assert.That(issues.Check(session, WGMappingIssueScope.Map), Is.Empty);

            // The network request from a present member is accepted and throttled without throwing.
            RaiseAs(entMan, a, new WGMappingIssuesRequest(WGMappingIssueScope.Ship));
            RaiseAs(entMan, a, new WGMappingIssuesRequest(WGMappingIssueScope.Map));
        });

        await pair.RunTicksSync(2);
        await Disable(pair);
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Any two walls on a tile are doubles, as are pipes on one layer whose openings overlap; directional windows on
    /// different edges of one tile are not.
    /// </summary>
    [Test]
    public async Task DoublesCoverWallsAndPipes()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var server = pair.Server;
        var entMan = server.EntMan;
        var mapping = entMan.System<WGMappingModeSystem>();
        var issues = entMan.System<WGMappingIssuesSystem>();
        var mapSys = entMan.System<MapSystem>();
        var xformSys = entMan.System<SharedTransformSystem>();
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        await Enable(pair);
        var a = (await AddMappers(pair, 1))[0];

        await server.WaitAssertion(() =>
        {
            Assert.That(mapping.TryCreateSession(a, "Issues Doubles", out var created), Is.True);
            var session = created!;
            var grid = MakeGrid(entMan, mapSys, tileDefs, session.RootMap, 4, 2);

            entMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(grid, 0.5f, 0.5f));
            var reinforced = entMan.SpawnAttachedTo("WallReinforced", new EntityCoordinates(grid, 0.5f, 0.5f));

            // A straight pipe (north-south) and a bend (south-west) share the south opening on layer one. The overlap
            // guard unanchors the bend as it spawns; a map file can still hold both, so drop the guard and re-anchor.
            entMan.SpawnAttachedTo("GasPipeStraight", new EntityCoordinates(grid, 1.5f, 0.5f));
            var bend = entMan.SpawnAttachedTo("GasPipeBend", new EntityCoordinates(grid, 1.5f, 0.5f));
            entMan.RemoveComponent<PipeRestrictOverlapComponent>(bend);
            Assert.That(xformSys.AnchorEntity(bend), Is.True);

            entMan.SpawnAttachedTo("WindowDirectional", new EntityCoordinates(grid, 2.5f, 0.5f));
            var east = entMan.SpawnAttachedTo("WindowDirectional", new EntityCoordinates(grid, 2.5f, 0.5f));
            xformSys.SetLocalRotation(east, Angle.FromDegrees(90));

            var found = issues.Check(session, WGMappingIssueScope.Map);
            Assert.That(Ids(found), Is.EqualTo(new[] { WGMappingIssueCatalog.MapDoubled, WGMappingIssueCatalog.MapDoubled }),
                "A wall over a reinforced wall and two overlapping pipes are doubles; windows on two edges aren't.");
            Assert.That(found.Select(issue => issue.Where?.Position),
                Is.EquivalentTo(new Vector2?[] { new Vector2(0.5f, 0.5f), new Vector2(1.5f, 0.5f) }));

            entMan.DeleteEntity(reinforced);
            entMan.DeleteEntity(bend);
            Assert.That(issues.Check(session, WGMappingIssueScope.Map), Is.Empty, "Erasing the extras clears them.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MapRulesFindWrongPlacements()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var server = pair.Server;
        var entMan = server.EntMan;
        var mapping = entMan.System<WGMappingModeSystem>();
        var issues = entMan.System<WGMappingIssuesSystem>();
        var mapSys = entMan.System<MapSystem>();
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        await Enable(pair);
        var a = (await AddMappers(pair, 1))[0];

        await server.WaitAssertion(() =>
        {
            Assert.That(mapping.TryCreateSession(a, "Issues Map", out var created), Is.True);
            var session = created!;
            var grid = MakeGrid(entMan, mapSys, tileDefs, session.RootMap, 4, 4);
            Assert.That(issues.Check(session, WGMappingIssueScope.Map), Is.Empty);

            // Two walls on one tile, one wall beside them, a cable pair of one voltage.
            entMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(grid, 0.5f, 0.5f));
            var doubled = entMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(grid, 0.5f, 0.5f));
            entMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(grid, 1.5f, 0.5f));
            entMan.SpawnAttachedTo("CableApcExtension", new EntityCoordinates(grid, 2.5f, 0.5f));
            var doubledCable = entMan.SpawnAttachedTo("CableApcExtension", new EntityCoordinates(grid, 2.5f, 0.5f));
            entMan.SpawnAttachedTo("CableHV", new EntityCoordinates(grid, 3.5f, 0.5f));
            entMan.SpawnAttachedTo("CableMV", new EntityCoordinates(grid, 3.5f, 0.5f));

            var found = issues.Check(session, WGMappingIssueScope.Map);
            Assert.Multiple(() =>
            {
                Assert.That(Ids(found), Is.EqualTo(new[] { WGMappingIssueCatalog.MapDoubled, WGMappingIssueCatalog.MapDoubled }),
                    "Two tiles hold doubles; cables of different voltages don't count.");
                Assert.That(found[0].Where?.Position, Is.EqualTo(new Vector2(0.5f, 0.5f)), "Issues on one rule follow the grid position.");
                Assert.That(found[1].Where?.Position, Is.EqualTo(new Vector2(2.5f, 0.5f)));
                Assert.That(found[0].Depth, Is.EqualTo(0));
                Assert.That(found[0].Entity, Is.Not.Null);
                Assert.That(found[0].LocArgs.Select(arg => arg.Name), Is.EquivalentTo(new[] { "name", "count" }));
            });

            entMan.DeleteEntity(doubled);
            entMan.DeleteEntity(doubledCable);
            Assert.That(issues.Check(session, WGMappingIssueScope.Map), Is.Empty, "Erasing the extras clears the doubles.");

            // Loose in space, a mob the map file drops, and a denied component.
            var loose = entMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(session.RootMap, 40f, 40f));
            var mouse = entMan.SpawnAttachedTo(Mob, new EntityCoordinates(grid, 1.5f, 1.5f));
            var well = entMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(grid, 2.5f, 2.5f));
            entMan.EnsureComponent<GravityWellComponent>(well);

            found = issues.Check(session, WGMappingIssueScope.Map, out var summary);
            Assert.Multiple(() =>
            {
                Assert.That(Ids(found), Is.EqualTo(new[]
                {
                    WGMappingIssueCatalog.MapDenied,
                    WGMappingIssueCatalog.MapUnsaved,
                    WGMappingIssueCatalog.MapLooseEntity,
                }));
                Assert.That(found[0].Entity, Is.EqualTo(entMan.GetNetEntity(well)));
                Assert.That(found[1].Entity, Is.EqualTo(entMan.GetNetEntity(mouse)));
                Assert.That(found[1].LocArgs.Single(arg => arg.Name == "spawner").Text, Is.EqualTo(Spawner),
                    "The spawner index names the spawner that places the mob.");
                Assert.That(found[2].Entity, Is.EqualTo(entMan.GetNetEntity(loose)));
                Assert.That(summary.Entities, Is.EqualTo(8),
                    "Two walls, three cables, the mob and the well on the grid plus the loose wall; the observer doesn't count.");
                Assert.That(issues.HasErrors(session, WGMappingIssueScope.Map), Is.True);
            });

            // The same rules fire for a ship check, with its own rules on top.
            Assert.That(Ids(issues.Check(session, WGMappingIssueScope.Ship)), Is.SupersetOf(Ids(found)));

            // A long list is cut at the cap and closed with a count.
            for (var i = 0; i < WGMappingIssueCatalog.MaxIssues + 5; i++)
            {
                entMan.SpawnAttachedTo(Mob, new EntityCoordinates(grid, 0.5f, 3.5f));
            }

            found = issues.Check(session, WGMappingIssueScope.Map);
            Assert.Multiple(() =>
            {
                Assert.That(found, Has.Count.EqualTo(WGMappingIssueCatalog.MaxIssues + 1));
                Assert.That(found[^1].RuleId, Is.EqualTo(WGMappingIssueCatalog.More));
                Assert.That(found[^1].LocArgs.Single().Number, Is.EqualTo(8), "208 issues minus the 200 shown.");
            });
        });

        await pair.RunTicksSync(2);
        await Disable(pair);
        await pair.CleanReturnAsync();
    }
}
