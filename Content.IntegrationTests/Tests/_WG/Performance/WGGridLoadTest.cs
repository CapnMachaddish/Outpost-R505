#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._NF.Shipyard.Systems;
using Content.Server._WG.Performance;
using Content.Server.Spawners.Components;
using Content.Server.Traitor.Uplink.SurplusBundle;
using Content.Shared._WG.CCVar;
using Content.Shared.Containers;
using Content.Shared.DeviceLinking;
using Content.Shared.DeviceLinking.Components;
using Content.Shared.Doors.Components;
using Content.Shared.GameTicking;
using Content.Shared.Interaction;
using Content.Shared.Storage.Components;
using Robust.Shared.Audio.Components;
using Robust.Shared.Containers;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>A grid loaded over many ticks comes out as one loaded in a single call, and one given up leaves nothing.</summary>
[TestFixture]
[TestOf(typeof(WGGridLoadSystem))]
public sealed class WGGridLoadTest
{
    private const string Button = "SignalButtonExt1";
    private const string Shutter = "BlastDoorExterior1Open";
    private const string PlainShip = "/SharedMaps/_WG/Shipyard/Shuttles/Mieyo/dredger.yml";
    private const string SpawnerShip = "/SharedMaps/_WG/Shipyard/Shuttles/Reaver/minerva.yml";
    private const string Station = "/Maps/_Mono/Outpost/caelestinus_central.yml";
    private static readonly ResPath Hull = new(PlainShip);

    [Test]
    public async Task LoadsOverTicksAndLandsWhole()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var loads = server.System<WGGridLoadSystem>();
        var map = await pair.CreateTestMap();

        WGGridLoad load = default!;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(PerformanceCVars.GridLoadBudgetMs, 0.5f);
            load = loads.Begin(Hull);
        });

        await Finish(pair, load);
        await server.WaitAssertion(() =>
        {
            Assert.That(load.State, Is.EqualTo(WGGridLoadState.Done));
            Assert.That(load.Ticks, Is.GreaterThan(5), "The load was not spread over ticks.");
            var grid = load.Grid!.Value;
            var holding = entMan.GetComponent<TransformComponent>(grid).MapUid!.Value;
            Assert.That(entMan.GetComponent<MetaDataComponent>(grid).EntityPaused, Is.True, "It should wait on a paused map.");

            Assert.That(loads.Place(load, new EntityCoordinates(map.MapUid, new Vector2(1000f, 0f))), Is.True);
            Assert.That(entMan.Deleted(holding), Is.True, "The map it was built on was left behind.");
            Assert.That(entMan.GetComponent<TransformComponent>(grid).MapUid, Is.EqualTo(map.MapUid));

            foreach (var uid in Aboard(entMan, grid))
            {
                var meta = entMan.GetComponent<MetaDataComponent>(uid);
                Assert.That(meta.EntityLifeStage, Is.EqualTo(EntityLifeStage.MapInitialized), entMan.ToPrettyString(uid).ToString());
                Assert.That(meta.EntityPaused, Is.False, entMan.ToPrettyString(uid).ToString());
            }

            entMan.DeleteEntity(grid);
            server.CfgMan.SetCVar(PerformanceCVars.GridLoadBudgetMs, PerformanceCVars.GridLoadBudgetMs.DefaultValue);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A ship loaded over many ticks is the ship a one-call load makes: the same things, in the same places and
    /// containers, anchored alike, on the same tiles.
    /// </summary>
    [Test]
    public async Task ComesOutAsAOneCallLoad([Values(PlainShip, SpawnerShip)] string file)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        await Compare(pair, new ResPath(file));
        await pair.CleanReturnAsync();
    }

    /// <summary>The same for a ship saved out of a round, as the used lot keeps it.</summary>
    [Test]
    public async Task ASavedShipComesOutAsAOneCallLoad()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var path = new ResPath("/wg_grid_load_saved_ship.yml");

        EntityUid ship = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<MapLoaderSystem>().TryLoadGrid(map.MapId, Hull, out var loaded, offset: new Vector2(500f, 0f)), Is.True);
            ship = loaded!.Value.Owner;
        });

        // Lived in for a while, and with something of its owner's lying about.
        await pair.RunTicksSync(30);
        await server.WaitAssertion(() =>
        {
            var door = Aboard(entMan, ship).First(uid => entMan.HasComponent<DoorComponent>(uid));
            entMan.SpawnAttachedTo("Crowbar", entMan.GetComponent<TransformComponent>(door).Coordinates);
            Assert.That(server.System<ShipyardSystem>().TrySaveShip(ship, out var data), Is.True, "The ship should save.");
            using (var writer = server.ResolveDependency<IResourceManager>().UserData.OpenWriteText(path))
            {
                writer.Write(data);
            }

            entMan.DeleteEntity(ship);
        });

        await Compare(pair, path);
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A grid built without map init and kept waiting is, once its map is initialised, the grid a one-call load onto that
    /// map gives: whole, running, and with no timer put off by the wait.
    /// </summary>
    [Test]
    public async Task AWaitingGridIsInitialisedWithItsMap()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var metas = server.System<MetaDataSystem>();
        var loads = server.System<WGGridLoadSystem>();
        var running = await pair.CreateTestMap();

        WGGridLoad load = default!;
        await server.WaitPost(() => load = loads.Begin(PlainShip,
            WGGridFileReader.ReadAsync(server.ResolveDependency<IResourceManager>(), Hull), mapInit: false));
        await Finish(pair, load);
        await pair.RunTicksSync(pair.SecondsToTicks(5f));

        await server.WaitAssertion(() =>
        {
            Assert.That(load.State, Is.EqualTo(WGGridLoadState.Done));
            var grid = load.Grid!.Value;
            Assert.That(entMan.GetComponent<MetaDataComponent>(grid).EntityLifeStage, Is.LessThan(EntityLifeStage.MapInitialized));
            Assert.That(loads.Place(load, new EntityCoordinates(running.MapUid, Vector2.Zero)), Is.False,
                "It was put on a map that runs, where nothing would ever initialise it.");

            List<Thing> Start(Action<MapId, EntityUid> fill, out EntityUid sector)
            {
                sector = maps.CreateMap(out var id, runMapInit: false);
                fill(id, sector);
                maps.InitializeMap(id);
                var children = entMan.GetComponent<TransformComponent>(sector).ChildEnumerator;
                while (children.MoveNext(out var child))
                {
                    if (entMan.HasComponent<MapGridComponent>(child))
                        return Describe(entMan, child);
                }

                Assert.Fail("There is no grid on the map.");
                return new List<Thing>();
            }

            var direct = Start((id, unused) => Assert.That(server.System<MapLoaderSystem>().TryLoadGrid(id, Hull, out _, offset: new Vector2(100f, 0f)), Is.True),
                out var directMap);
            var waited = Start((_, sector) =>
            {
                Assert.That(loads.Place(load, new EntityCoordinates(sector, entMan.GetComponent<TransformComponent>(grid).LocalPosition + new Vector2(100f, 0f))), Is.True);
                foreach (var uid in Aboard(entMan, grid))
                {
                    Assert.That(metas.GetPauseTime(uid), Is.EqualTo(TimeSpan.Zero), $"{entMan.ToPrettyString(uid)} still counts its wait.");
                }
            }, out var waitedMap);

            direct = direct.Where(thing => !thing.Filled).ToList();
            waited = waited.Where(thing => !thing.Filled).ToList();
            Assert.That(Without(direct, waited).Select(thing => thing.Line), Is.Empty, "Missing from the grid that waited.");
            Assert.That(Without(waited, direct).Select(thing => thing.Line), Is.Empty, "Only on the grid that waited.");
            foreach (var uid in Aboard(entMan, grid))
            {
                Assert.That(entMan.GetComponent<MetaDataComponent>(uid).EntityPaused, Is.False, entMan.ToPrettyString(uid).ToString());
            }

            entMan.DeleteEntity(directMap);
            entMan.DeleteEntity(waitedMap);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Loads a ship twice in one call and once over many ticks, and compares them as they arrive.</summary>
    /// <remarks>
    /// A ship without spawners has to match exactly, both ways. On one with spawners only what the map file itself puts
    /// there has to, and whatever else is about may be anything, or nothing. Fills that roll are left out on both.
    /// </remarks>
    private static async Task Compare(TestPair pair, ResPath file)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var loads = server.System<WGGridLoadSystem>();
        var loader = server.System<MapLoaderSystem>();
        var map = await pair.CreateTestMap();

        // As mapped, with nothing map-initialised yet.
        List<Thing> plan = default!;
        await server.WaitAssertion(() =>
        {
            var drawing = maps.CreateMap(out var drawingId, runMapInit: false);
            Assert.That(loader.TryLoadGrid(drawingId, file, out var drawn), Is.True);
            plan = Describe(entMan, drawn!.Value.Owner);
            entMan.DeleteEntity(drawing);
        });

        var direct = new List<List<Thing>>();
        for (var i = 0; i < 2; i++)
        {
            await server.WaitAssertion(() =>
            {
                Assert.That(loader.TryLoadGrid(map.MapId, file, out var loaded, offset: new Vector2(1000f, 0f)), Is.True);
                direct.Add(Describe(entMan, loaded!.Value.Owner));
                entMan.DeleteEntity(loaded.Value.Owner);
            });
            await pair.RunTicksSync(2);
        }

        WGGridLoad load = default!;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(PerformanceCVars.GridLoadBudgetMs, 0.5f);
            load = loads.Begin(file);
        });

        await Finish(pair, load);
        await server.WaitAssertion(() =>
        {
            Assert.That(loads.Place(load, new EntityCoordinates(map.MapUid, new Vector2(1000f, 0f))), Is.True);
            var staged = Describe(entMan, load.Grid!.Value);
            entMan.DeleteEntity(load.Grid.Value);
            server.CfgMan.SetCVar(PerformanceCVars.GridLoadBudgetMs, PerformanceCVars.GridLoadBudgetMs.DefaultValue);

            var (first, second, got) = (direct[0], direct[1], staged);
            if (plan.Any(thing => thing.Spawner))
            {
                var every = new[] { first, second, staged };
                (first, second, got) = (FromFile(plan, first, every), FromFile(plan, second, every), FromFile(plan, staged, every));
            }

            first = first.Where(thing => !thing.Filled).ToList();
            second = second.Where(thing => !thing.Filled).ToList();
            got = got.Where(thing => !thing.Filled).ToList();
            Assert.That(Without(first, second).Concat(Without(second, first)).Select(thing => thing.Line), Is.Empty,
                "Two one-call loads differ here, so this test takes something for fixed that is rolled.");
            Assert.That(Without(first, got).Select(thing => $"{thing.Line}; there now: {At(staged, thing.Tile)}"), Is.Empty,
                "Missing from the ship loaded over ticks.");
            Assert.That(Without(got, first).Select(thing => $"{thing.Line}; in one call: {At(direct[0], thing.Tile)}"), Is.Empty,
                "Only on the ship loaded over ticks.");

            // A spawner that stays or goes after its roll does so whatever it rolled.
            var spawners = plan.Where(thing => thing.Spawner).Select(thing => thing.Line).ToHashSet();
            List<string> Standing(List<Thing> things) =>
                things.Where(thing => thing.Spawner && spawners.Contains(thing.Line)).Select(thing => thing.Line).Distinct().Order().ToList();
            Assert.That(Standing(staged), Is.EqualTo(Standing(direct[0])), "Not the same spawners are left.");

            // What was rolled is anchored where the same thing rolled in one call was. A spot nothing rolled on says nothing.
            var mapped = plan.Where(thing => !thing.Spawner).Select(thing => thing.Root).ToHashSet();
            var rolls = direct.SelectMany(sample => sample).Where(thing => thing.Line == thing.Root && !mapped.Contains(thing.Root)).ToList();
            foreach (var thing in staged.Where(thing => thing.Line == thing.Root && !thing.Anchored && !mapped.Contains(thing.Root)))
            {
                var peers = rolls.Where(peer => peer.Tile == thing.Tile && peer.Id == thing.Id).ToList();
                Assert.That(peers.Count > 0 && peers.All(peer => peer.Anchored), Is.False, $"{thing.Line} came loose.");
            }
        });
    }

    /// <summary>
    /// The things of a load that the map file put there, with what they hold. Never more of a line than the file has: a
    /// spawner may make the double of a mapped thing, on the same spot. Which of the two is which can't be told then, so
    /// what they hold is left out of every load.
    /// </summary>
    private static List<Thing> FromFile(List<Thing> plan, List<Thing> load, List<Thing>[] all)
    {
        // Not the spawners: one that goes once it has rolled can leave its own double, or nothing.
        var mapped = Roots(plan.Where(thing => !thing.Spawner).ToList());
        var doubled = all.SelectMany(things => Roots(things).Where(root => root.Value > mapped.GetValueOrDefault(root.Key)))
            .Select(root => root.Key)
            .ToHashSet();
        var kept = new List<Thing>();
        var seen = new Dictionary<string, int>();
        foreach (var thing in load)
        {
            // The air markers' notes hang on the grid and not on a thing.
            if (thing.Root.Length == 0)
            {
                kept.Add(thing);
                continue;
            }

            if (!mapped.TryGetValue(thing.Root, out var most))
                continue;

            if (thing.Line != thing.Root)
            {
                if (!doubled.Contains(thing.Root))
                    kept.Add(thing);
                continue;
            }

            var count = seen[thing.Line] = seen.GetValueOrDefault(thing.Line) + 1;
            if (count <= most)
                kept.Add(thing);
        }

        return kept;

        static Dictionary<string, int> Roots(List<Thing> things)
        {
            return things.Where(thing => thing.Root.Length > 0 && thing.Line == thing.Root)
                .GroupBy(thing => thing.Line)
                .ToDictionary(group => group.Key, group => group.Count());
        }
    }

    /// <summary>
    /// Something aboard a ship. <c>Root</c> is the line of what it stands in, or its own; <c>Filled</c> says it came out of
    /// a fill that rolls, <c>Spawner</c> that it is itself a spawner.
    /// </summary>
    private sealed record Thing(string Line, string Root, Vector2i Tile, string Id, bool Anchored, bool Filled, bool Spawner);

    /// <summary>What stands on a tile, for a message.</summary>
    private static string At(List<Thing> things, Vector2i tile)
    {
        var there = string.Join(", ", things.Where(thing => thing.Tile == tile && thing.Line == thing.Root).Select(thing => thing.Line));
        return there.Length > 0 ? there : "nothing";
    }

    /// <summary>The things of a list that another lacks, by their lines, counting repeats.</summary>
    private static List<Thing> Without(List<Thing> things, List<Thing> other)
    {
        var counts = other.GroupBy(thing => thing.Line).ToDictionary(group => group.Key, group => group.Count());
        var left = new List<Thing>();
        foreach (var thing in things)
        {
            if (counts.TryGetValue(thing.Line, out var count) && count > 0)
                counts[thing.Line] = count - 1;
            else
                left.Add(thing);
        }

        return left;
    }

    /// <summary>Whether something is a spawner, which rolls what it makes at map init.</summary>
    private static bool IsSpawner(IEntityManager entMan, EntityUid uid)
    {
        return entMan.HasComponent<RandomSpawnerComponent>(uid)
               || entMan.HasComponent<ConditionalSpawnerComponent>(uid)
               || entMan.HasComponent<EntityTableSpawnerComponent>(uid);
    }

    /// <summary>Whether what something is filled with at map init is left to chance.</summary>
    private static bool FillRolls(IEntityManager entMan, EntityUid uid)
    {
        if (entMan.HasComponent<EntityTableContainerFillComponent>(uid) || entMan.HasComponent<SurplusBundleComponent>(uid))
            return true;

        if (!entMan.TryGetComponent(uid, out StorageFillComponent? fill))
            return false;

        // Into a local first: the component lets other types read its list, not call into it.
        var contents = fill.Contents;
        return contents.Any(entry => entry.SpawnProbability < 1f || entry.GroupId != null || entry.MaxAmount > entry.Amount);
    }

    /// <summary>
    /// Each tile and each thing aboard: its prototype, what holds it, where it stands and whether it is anchored. Things
    /// already on their way out, such as atmos markers that have done their work, and sounds are left out.
    /// </summary>
    private static List<Thing> Describe(IEntityManager entMan, EntityUid grid)
    {
        var maps = entMan.System<SharedMapSystem>();
        var things = new List<Thing>();
        var tiles = maps.GetAllTiles(grid, entMan.GetComponent<MapGridComponent>(grid));
        while (tiles.MoveNext(out var floor))
        {
            var line = $"tile {floor.Value.GridIndices} {floor.Value.Tile.TypeId}";
            things.Add(new Thing(line, line, floor.Value.GridIndices, "tile", true, false, false));
        }

        // The markers are gone, so what they said about their tiles has to be there. An uninitialised ship has none yet.
        if (entMan.TryGetComponent(grid, out WGAtmosFixTilesComponent? marked))
        {
            foreach (var (tile, mode) in marked.Modes)
            {
                things.Add(new Thing($"air {tile} {mode}", string.Empty, tile, "air", true, false, false));
            }
        }

        var containers = entMan.System<SharedContainerSystem>();
        var pending = new Stack<(EntityUid Uid, Thing? Holder, bool Filled)>();
        pending.Push((grid, null, false));
        while (pending.TryPop(out var parent))
        {
            var children = entMan.GetComponent<TransformComponent>(parent.Uid).ChildEnumerator;
            while (children.MoveNext(out var uid))
            {
                if (entMan.IsQueuedForDeletion(uid) || entMan.HasComponent<AudioComponent>(uid))
                    continue;

                var xform = entMan.GetComponent<TransformComponent>(uid);
                var id = entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID ?? "?";
                var place = containers.TryGetContainingContainer((uid, xform, null), out var container)
                    ? $"in {container.ID}"
                    : $"at {xform.LocalPosition.X:0.00},{xform.LocalPosition.Y:0.00} turned {xform.LocalRotation.Degrees:0}";
                var line = $"{parent.Holder?.Line}/{id} {place}{(xform.Anchored ? " anchored" : string.Empty)}";
                var tile = parent.Holder?.Tile
                           ?? new Vector2i((int) MathF.Floor(xform.LocalPosition.X), (int) MathF.Floor(xform.LocalPosition.Y));
                var thing = new Thing(line, parent.Holder?.Root ?? line, tile, id, xform.Anchored, parent.Filled,
                    IsSpawner(entMan, uid));
                things.Add(thing);
                pending.Push((uid, thing, parent.Filled || FillRolls(entMan, uid)));
            }
        }

        return things;
    }

    /// <summary>A button finds the shutters on its channel though the hull is still paused, and working it moves them.</summary>
    [Test]
    public async Task AutoLinkedButtonWorksItsShutter()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var loads = server.System<WGGridLoadSystem>();
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var path = new ResPath("/wg_grid_load_autolink.yml");
        var map = await pair.CreateTestMap();

        // Saved before map init, as a mapper saves a hull, and with no links in the file.
        WGGridLoad load = default!;
        await server.WaitAssertion(() =>
        {
            var drawing = maps.CreateMap(out var drawingId, runMapInit: false);
            var hull = maps.CreateGridEntity(drawingId);
            for (var x = 0; x < 4; x++)
            {
                maps.SetTile(hull, new Vector2i(x, 0), new Tile(tiles["Plating"].TileId));
            }

            entMan.SpawnAttachedTo(Button, new EntityCoordinates(hull.Owner, new Vector2(0.5f, 0.5f)));
            entMan.SpawnAttachedTo(Shutter, new EntityCoordinates(hull.Owner, new Vector2(2.5f, 0.5f)));
            Assert.That(server.System<MapLoaderSystem>().TrySaveGrid(hull.Owner, path), Is.True);
            entMan.DeleteEntity(drawing);
            load = loads.Begin(path);
        });

        await Finish(pair, load);
        EntityUid button = default, shutter = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(loads.Place(load, new EntityCoordinates(map.MapUid, new Vector2(1000f, 0f))), Is.True);
            foreach (var uid in Aboard(entMan, load.Grid!.Value))
            {
                if (entMan.HasComponent<SignalSwitchComponent>(uid))
                    button = uid;
                else if (entMan.HasComponent<DoorComponent>(uid))
                    shutter = uid;
            }

            Assert.That(entMan.GetComponent<DeviceLinkSourceComponent>(button).LinkedPorts, Contains.Key(shutter));
            Assert.That(entMan.GetComponent<DoorComponent>(shutter).State, Is.EqualTo(DoorState.Open));
            entMan.EventBus.RaiseLocalEvent(button, new ActivateInWorldEvent(button, button, true));
        });

        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<DoorComponent>(shutter).State, Is.Not.EqualTo(DoorState.Open), "The button did nothing.");
            entMan.DeleteEntity(load.Grid!.Value);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Nothing is left of a load given up while its things are starting, and no system trips over the half of them. A
    /// whole station has most kinds of thing aboard. A round that restarts has it gone within the tick.
    /// </summary>
    [TestCase(PlainShip, 0.1f, false)]
    [TestCase(Station, 20f, false)]
    [TestCase(Station, 20f, true)]
    public async Task GivenUpLoadLeavesNothing(string file, float budget, bool restart)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var loads = server.System<WGGridLoadSystem>();

        var before = 0;
        WGGridLoad load = default!;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(PerformanceCVars.GridLoadBudgetMs, budget);
            before = entMan.EntityCount;
            load = loads.Begin(new ResPath(file), wholeMap: file == Station);
        });

        // The grid is the first to start, and lies on its map from then on.
        await load.Reading;
        for (var i = 0; i < 5000 && !Started(); i++)
        {
            await pair.RunTicksSync(1);
        }

        EntityUid holding = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(load.State, Is.EqualTo(WGGridLoadState.Building), "The load never got under way, or finished too soon to give up.");
            Assert.That(entMan.EntityCount, Is.GreaterThan(before + 100));
            holding = load.Map!.Value;
            server.CfgMan.SetCVar(PerformanceCVars.GridLoadBudgetMs, 500f);
            if (restart)
            {
                entMan.EventBus.RaiseEvent(EventSource.Local, new RoundRestartCleanupEvent());
                Assert.That(loads.Pending, Is.Zero, "The restart left some of it to do.");
            }
            else
            {
                loads.Abort(load);
            }

            Assert.That(load.State, Is.EqualTo(WGGridLoadState.Failed));
        });

        // Otherwise it is built to the end before it goes.
        for (var i = 0; i < 1000 && loads.Pending > 0; i++)
        {
            await pair.RunTicksSync(1);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(loads.Pending, Is.Zero, "It was never finished with.");
            Assert.That(entMan.Deleted(holding), Is.True, "Its map was left behind.");
            // A restart clears away more than the load.
            if (!restart)
                Assert.That(entMan.EntityCount, Is.EqualTo(before), "A load given up left entities behind.");
        });

        await pair.CleanReturnAsync();
        return;

        bool Started() => load.State == WGGridLoadState.Building && load.Map is { } map && entMan.GetComponent<TransformComponent>(map).ChildCount > 0;
    }

    // The file is parsed on the thread pool, in real time, so the ticks can't run ahead of it.
    private static async Task Finish(TestPair pair, WGGridLoad load)
    {
        for (var i = 0; i < 20000 && !load.Finished; i++)
        {
            if (load.State == WGGridLoadState.Reading)
                await Task.Delay(1);
            await pair.RunTicksSync(1);
        }
    }

    private static List<EntityUid> Aboard(IEntityManager entMan, EntityUid grid)
    {
        var found = new List<EntityUid>();
        var pending = new Stack<EntityUid>();
        pending.Push(grid);
        while (pending.TryPop(out var parent))
        {
            var children = entMan.GetComponent<TransformComponent>(parent).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                found.Add(child);
                pending.Push(child);
            }
        }

        return found;
    }
}
