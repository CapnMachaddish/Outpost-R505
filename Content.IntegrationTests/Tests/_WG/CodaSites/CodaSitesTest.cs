#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.CodaSites;
using Content.Server._WG.Performance;
using Content.Server.Power.Components;
using Content.Shared._WG.CCVar;
using Content.Shared.Buckle;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Mind;
using Content.Shared.Physics;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.CodaSites;

/// <summary>
/// The Coda's sites load, and their mechanics run: the keeper keeps the sheltered Lighthouse, the Last Anchor holds and
/// fails, a Hospice cot heals, the Orchard's vines creep, the Waiting Room calls a number,
/// the Graveyard's rocks are numbered and the Broadcast Tower's mast stands.
/// </summary>
[TestFixture]
[TestOf(typeof(WGCodaSiteSystem))]
public sealed class CodaSitesTest
{
    private static readonly string[] Sites =
        { "lighthouse", "last_anchor", "hospice", "orchard", "graveyard", "waiting_room", "broadcast_tower" };

    /// <summary>Sites place themselves one after another, never two on a tick.</summary>
    [Test]
    public async Task SitesPlaceThemselvesOneByOne()
    {
        const int enough = 3;
        // Dirty: the sites left unplaced would otherwise come in during the next test.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(Content.Shared._WG.CodaSites.WGCodaSiteCVars.AutoPlace, true);
            // A round loads them a little a tick; here each may take as much of a tick as it likes.
            server.CfgMan.SetCVar(PerformanceCVars.GridLoadBudgetMs, 500f);
            entMan.System<Content.Server._WG.Lattice.WGLatticeSystem>().Setup(map.MapUid);
        });

        // The first look comes within ten seconds.
        var before = 0;
        for (var tick = 0; tick < 3000 && before < enough; tick++)
        {
            await server.WaitRunTicks(1);
            await server.WaitAssertion(() =>
            {
                var placed = entMan.EntityQuery<WGCodaSiteGridComponent, TransformComponent>().Count(e => e.Item2.MapUid == map.MapUid);
                Assert.That(placed, Is.InRange(before, before + 1), "More than one site was placed on one tick.");
                before = placed;
            });
        }

        Assert.That(before, Is.EqualTo(enough), "The sites didn't follow one another.");
        await pair.CleanReturnAsync();
    }

    /// <summary>The Echo's file, a whole map's, loads over many ticks as the one grid on it, without an error.</summary>
    [Test]
    public async Task TheEchoLoadsOverTicks()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var loads = server.System<WGGridLoadSystem>();
        WGGridLoad load = default!;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(PerformanceCVars.GridLoadBudgetMs, 500f);
            var site = server.ProtoMan.Index<Content.Shared._WG.CodaSites.WGCodaSitePrototype>("WGCodaSiteEcho");
            load = loads.Begin(site.Map, wholeMap: site.WholeMap);
        });

        // The file is read on another thread, however long that takes; the building is a few hundred ticks at the most.
        await load.Reading;
        for (var tick = 0; tick < 1000 && !load.Finished; tick++)
        {
            await server.WaitRunTicks(1);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(load.State, Is.EqualTo(WGGridLoadState.Done));
            Assert.That(server.EntMan.GetComponent<TransformComponent>(load.Grid!.Value).ChildCount, Is.GreaterThan(5000));
            loads.Abort(load);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A placed site, a single grid or a whole map of them, is never taken by grid cleanup while nobody is near.</summary>
    [Test]
    public async Task PlacedSitesAreSpared()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            entMan.System<Content.Server._WG.Lattice.WGLatticeSystem>().Setup(map.MapUid);
            var sites = entMan.System<WGCodaSiteSystem>();
            var protos = server.ResolveDependency<IPrototypeManager>();
            foreach (var id in new[] { "WGCodaSiteLighthouse", "WGCodaSiteEcho" })
            {
                var before = Grids(entMan, map.MapUid);
                Assert.That(sites.TryPlace(map.MapUid, protos.Index<Content.Shared._WG.CodaSites.WGCodaSitePrototype>(id), out _), Is.True, $"{id} wasn't placed.");
                var added = Grids(entMan, map.MapUid).Except(before).ToList();
                Assert.That(added, Is.Not.Empty, $"{id} added no grid.");
                Assert.That(added.All(entMan.HasComponent<Content.Server._Mono.Cleanup.CleanupImmuneComponent>), Is.True,
                    $"a grid of {id} can be taken by grid cleanup.");
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The Echo's figures are of many trades, and every one is stood on clear floor aboard, never in a wall.</summary>
    [Test]
    public async Task EchoFiguresStandOnClearFloor()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var sites = entMan.System<WGCodaSiteSystem>();
        EntityUid echo = default;

        await server.WaitAssertion(() =>
        {
            entMan.System<Content.Server._WG.Lattice.WGLatticeSystem>().Setup(map.MapUid);
            var protos = server.ResolveDependency<IPrototypeManager>();
            Assert.That(sites.TryPlace(map.MapUid, protos.Index<Content.Shared._WG.CodaSites.WGCodaSitePrototype>("WGCodaSiteEcho"), out echo),
                Is.True, "The Echo wasn't placed.");
            Assert.That(entMan.System<Content.Server._WG.Remade.Corruption.WGCorruptionSystem>().IsMainStation(echo), Is.False,
                "The Echo still counts as Central.");
        });
        // It decays on the next site tick, and its figures settle on the one after.
        await pair.RunSeconds(4f);

        await server.WaitAssertion(() =>
        {
            var maps = entMan.System<SharedMapSystem>();
            var trades = new HashSet<string>();
            var figures = 0;
            var query = entMan.EntityQueryEnumerator<WGEchoFigureComponent, WGCodaRoutineComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out _, out var routine, out var xform))
            {
                if (xform.MapUid != map.MapUid)
                    continue;

                figures++;
                trades.Add(entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype!.ID);
                Assert.That(routine.Settled, Is.True, $"{entMan.ToPrettyString(uid)} never settled.");
                Assert.That(xform.GridUid, Is.Not.Null, $"{entMan.ToPrettyString(uid)} is in space.");
                var gridComp = entMan.GetComponent<Robust.Shared.Map.Components.MapGridComponent>(xform.GridUid!.Value);
                var tile = maps.TileIndicesFor(xform.GridUid.Value, gridComp, xform.Coordinates);
                Assert.That(maps.GetTileRef(xform.GridUid.Value, gridComp, tile).Tile.IsEmpty, Is.False,
                    $"{entMan.ToPrettyString(uid)} stands over space at {tile}.");
                // The placement rule (IsTileBlocked: over 0.02 of the tile covered), counting only what is anchored on
                // the tile itself: an idle turret next door spins its box into the tile's edge, a corner railing is fine.
                var size = gridComp.TileSize;
                var tileBox = Box2.UnitCentered.Scale(0.95f * size).Translated((tile + new Vector2(0.5f, 0.5f)) * size);
                var covered = 0f;
                var solid = new List<string>();
                foreach (var anchored in maps.GetAnchoredEntities(xform.GridUid.Value, gridComp, tile))
                {
                    if (!entMan.TryGetComponent<FixturesComponent>(anchored, out var fixtures))
                        continue;

                    var at = entMan.GetComponent<TransformComponent>(anchored);
                    var pose = new Robust.Shared.Physics.Transform(at.LocalPosition, (float) at.LocalRotation.Theta);
                    var area = 0f;
                    foreach (var fixture in fixtures.Fixtures.Values)
                    {
                        if (!fixture.Hard || (fixture.CollisionLayer & (int) CollisionGroup.MobMask) == 0)
                            continue;

                        for (var i = 0; i < fixture.Shape.ChildCount; i++)
                        {
                            var overlap = fixture.Shape.ComputeAABB(pose, i).Intersect(tileBox);
                            area += overlap.Width * overlap.Height;
                        }
                    }

                    if (area <= 0f)
                        continue;

                    covered += area;
                    solid.Add($"{entMan.ToPrettyString(anchored)} ({area:0.###})");
                }

                Assert.That(covered, Is.LessThanOrEqualTo(0.02f),
                    $"{entMan.ToPrettyString(uid)} stands inside {string.Join(", ", solid)} at {tile}.");
            }

            // Central can't be damaged; its Echo is cracked as it decays.
            Assert.That(entMan.HasComponent<Content.Shared._Mono.GridGodModeComponent>(echo), Is.False, "The Echo can't be damaged.");
            var cracked = entMan.EntityQuery<DamageableComponent, TransformComponent>()
                .Count(e => e.Item2.GridUid == echo && e.Item1.TotalDamage > 0);
            Assert.That(cracked, Is.GreaterThan(0), "None of the Echo's windows cracked.");

            Assert.That(figures, Is.GreaterThanOrEqualTo(8), "The Echo has too few figures.");
            Assert.That(trades, Has.Count.GreaterThanOrEqualTo(6), "The Echo's figures are all of a kind.");
        });

        await pair.CleanReturnAsync();
    }

    private static HashSet<EntityUid> Grids(IEntityManager entMan, EntityUid map)
    {
        var grids = new HashSet<EntityUid>();
        var query = entMan.EntityQueryEnumerator<Robust.Shared.Map.Components.MapGridComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid == map)
                grids.Add(uid);
        }

        return grids;
    }

    /// <summary>
    /// The sites' people are dressed, keep a round, are never left standing in a wall and are put back aboard if they
    /// end up in space.
    /// </summary>
    [Test]
    public async Task PeopleKeepTheirRoundsAndTheirGrids()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var sites = server.System<WGCodaSiteSystem>();
        var xforms = server.System<SharedTransformSystem>();
        var maps = server.System<SharedMapSystem>();
        var inventory = server.System<Content.Shared.Inventory.InventorySystem>();
        EntityUid lighthouse = default, hospice = default, keeper = default, walled = default;
        Vector2 started = default;

        await server.WaitPost(() =>
        {
            var loader = server.System<MapLoaderSystem>();
            Assert.That(loader.TryLoadGrid(map.MapId, new ResPath("/Maps/_WG/CodaSites/lighthouse.yml"), out var grid), Is.True);
            lighthouse = grid!.Value.Owner;
            Assert.That(loader.TryLoadGrid(map.MapId, new ResPath("/Maps/_WG/PlanetPois/planetary_hospital.yml"), out var second,
                offset: new Vector2(300f, 0f)), Is.True);
            hospice = second!.Value.Owner;
            sites.PrepareHospice(hospice);
            sites.PrepareLighthouse(lighthouse);

            keeper = Find<WGLighthouseKeeperComponent>(em, lighthouse);
            Assert.That(keeper, Is.Not.EqualTo(EntityUid.Invalid), "The Lighthouse was given no keeper.");
            started = em.GetComponent<TransformComponent>(keeper).LocalPosition;
            // Spawned inside one of the Lighthouse's walls: it has to be moved out.
            var wall = em.EntityQuery<TransformComponent, MetaDataComponent>()
                .First(e => e.Item1.ParentUid == lighthouse && e.Item2.EntityPrototype?.ID == "WGWallDurasteel").Item1;
            walled = em.SpawnAttachedTo("WGEchoFigureJanitor", wall.Coordinates);

            // A visitor beside the keeper, so he goes about his round.
            var player = em.SpawnAttachedTo("MobHuman", em.GetComponent<TransformComponent>(keeper).Coordinates);
            var minds = server.System<SharedMindSystem>();
            minds.TransferTo(minds.CreateMind(pair.Player!.UserId, "Test Visitor").Owner, player);
        });
        await pair.RunSeconds(3f);

        await server.WaitAssertion(() =>
        {
            var worn = new Dictionary<string, string>
            {
                ["jumpsuit"] = "WGMeridianClothingUnderRankCivilianChaplainDivineArcher",
                ["outerClothing"] = "WGMeridianClothingSuitHoodedChaplainHoodieDivineArcher",
                ["head"] = "WGMeridianClothingHeadHoodedChaplainHoodDivineArcher",
                ["gloves"] = "WGMeridianClothingGlovesDivineArcher",
                ["shoes"] = "WGMeridianClothingShoesDivineArcher",
                ["neck"] = "WGMeridianClothingNeckGreyscaled",
            };
            foreach (var (slot, proto) in worn)
            {
                Assert.That(inventory.TryGetSlotEntity(keeper, slot, out var item), Is.True, $"The keeper has nothing in {slot}.");
                Assert.That(em.GetComponent<MetaDataComponent>(item!.Value).EntityPrototype?.ID, Is.EqualTo(proto));
                Assert.That(em.HasComponent<Content.Shared.Interaction.Components.UnremoveableComponent>(item.Value), Is.True,
                    $"The keeper's {slot} can be taken off him.");
            }

            Assert.That(Stands(walled), Is.True, "A figure spawned in a wall was left there.");

            // The Lighthouse is what its old map made it, and every stop of the keeper's round can be walked to.
            Assert.That(em.HasComponent<WGLighthouseComponent>(lighthouse), Is.True);
            Assert.That(em.HasComponent<WGSelfPoweredGridComponent>(lighthouse), Is.True);
            Assert.That(em.HasComponent<WGFixedAtmosphereComponent>(lighthouse), Is.True);
            Assert.That(em.HasComponent<Content.Server._WG.Lattice.WGCodaHazardImmuneComponent>(lighthouse), Is.True);
            Assert.That(em.EntityQuery<TransformComponent, MetaDataComponent>()
                .Any(e => e.Item1.GridUid == lighthouse && e.Item2.EntityPrototype?.ID == "WGLatticeStationAnchor"), Is.True,
                "The Lighthouse should stand on a station's anchor.");
            var reach = sites.RoundReach(keeper);
            var stops = em.GetComponent<WGCodaRoutineComponent>(keeper).Stops;
            Assert.That(reach, Has.Count.EqualTo(stops.Count));
            var lost = Enumerable.Range(0, reach.Count).Where(i => !reach[i]).Select(i => string.Join("/", stops[i].At)).ToList();
            Assert.That(lost, Is.Empty, "The keeper can't get to: " + string.Join(", ", lost));

            var attendants = em.EntityQuery<WGHospiceAttendantComponent, TransformComponent>()
                .Where(a => a.Item2.GridUid == hospice).Select(a => a.Item2.Owner).ToList();
            Assert.That(attendants, Has.Count.EqualTo(2), "The Hospice needs its two attendants.");
            foreach (var attendant in attendants)
            {
                Assert.That(Stands(attendant), Is.True, "An attendant isn't on clear floor.");
                Assert.That(inventory.TryGetSlotEntity(attendant, "outerClothing", out _), Is.True, "An attendant should be dressed.");
            }

            // Every kind of Echo figure is dressed for its trade.
            var protos = server.ResolveDependency<IPrototypeManager>();
            var kinds = 0;
            foreach (var proto in protos.EnumeratePrototypes<EntityPrototype>())
            {
                if (proto.Abstract || !proto.TryComp<WGEchoFigureComponent>(out var figure, em.ComponentFactory) || !figure.Persona)
                    continue;

                kinds++;
                var spawned = em.SpawnAttachedTo(proto.ID, new EntityCoordinates(lighthouse, new Vector2(2.5f, 2.5f)));
                Assert.That(inventory.TryGetSlotEntity(spawned, "jumpsuit", out _), Is.True, $"{proto.ID} isn't dressed.");
                em.DeleteEntity(spawned);
            }

            Assert.That(kinds, Is.GreaterThanOrEqualTo(10), "The Echo needs its kinds of figure.");
        });

        // He leaves where he was mapped and stays aboard, on floor, all the while.
        var moved = 0f;
        for (var i = 0; i < 30; i++)
        {
            await pair.RunSeconds(2f);
            await server.WaitAssertion(() =>
            {
                var xform = em.GetComponent<TransformComponent>(keeper);
                Assert.That(xform.GridUid, Is.EqualTo(lighthouse), "The keeper left the Lighthouse.");
                var gridComp = em.GetComponent<Robust.Shared.Map.Components.MapGridComponent>(lighthouse);
                Assert.That(maps.GetTileRef(lighthouse, gridComp, maps.TileIndicesFor(lighthouse, gridComp, xform.Coordinates)).Tile.IsEmpty,
                    Is.False, "The keeper walked off the floor.");
                moved = Math.Max(moved, (xform.LocalPosition - started).Length());
            });
        }

        Assert.That(moved, Is.GreaterThan(2f), "The keeper never left his post.");

        // Thrown into space, he is back aboard at once.
        await server.WaitPost(() => xforms.SetCoordinates(keeper, new EntityCoordinates(map.MapUid, new Vector2(-200f, -200f))));
        await pair.RunSeconds(2.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<TransformComponent>(keeper).GridUid, Is.EqualTo(lighthouse), "The keeper was left in space.");

            // A door that can never open is a wall to him. Where a firelock shares a tile with an airlock, either one
            // welded shuts the way: with every firelock welded, part of his round is out of reach.
            var doors = server.System<Content.Shared.Doors.Systems.SharedDoorSystem>();
            var aboard = em.EntityQuery<Content.Shared.Doors.Components.DoorComponent, TransformComponent>()
                .Where(e => e.Item2.GridUid == lighthouse).ToList();
            foreach (var (door, xform) in aboard)
            {
                if (em.HasComponent<Content.Shared.Doors.Components.FirelockComponent>(xform.Owner))
                    doors.SetState(xform.Owner, Content.Shared.Doors.Components.DoorState.Welded, door);
            }

            Assert.That(sites.RoundReach(keeper), Does.Contain(false), "The keeper would walk through a welded firelock.");

            // And with every door welded.
            foreach (var (door, xform) in aboard)
                doors.SetState(xform.Owner, Content.Shared.Doors.Components.DoorState.Welded, door);

            Assert.That(sites.RoundReach(keeper), Does.Contain(false), "The keeper would walk through a welded door.");
        });

        await pair.CleanReturnAsync();

        bool Stands(EntityUid uid)
        {
            var xform = em.GetComponent<TransformComponent>(uid);
            if (xform.GridUid is not { } grid)
                return false;

            var gridComp = em.GetComponent<Robust.Shared.Map.Components.MapGridComponent>(grid);
            return sites.TryFindStand(grid, gridComp, maps.TileIndicesFor(grid, gridComp, xform.Coordinates), 0, out _);
        }
    }

    /// <summary>
    /// The keeper takes no notice of a ghost, greets the living, answers by the topic that fits best, goes further when
    /// asked why, and has no sleeper's mark over his head.
    /// </summary>
    [Test]
    public async Task KeeperTalksToTheLivingOnly()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var chat = server.System<Content.Server.Chat.Systems.ChatSystem>();
        var user = pair.Player!.UserId;
        EntityUid keeper = default, player = default;
        Vector2 started = default;

        await server.WaitPost(() =>
        {
            Assert.That(server.System<MapLoaderSystem>().TryLoadGrid(map.MapId, new ResPath("/Maps/_WG/CodaSites/lighthouse.yml"),
                out var grid), Is.True);
            server.System<WGCodaSiteSystem>().PrepareLighthouse(grid!.Value.Owner);
            keeper = Find<WGLighthouseKeeperComponent>(em, grid.Value.Owner);
            started = em.GetComponent<TransformComponent>(keeper).LocalPosition;
            // A ghost at his elbow.
            var ghost = em.SpawnAttachedTo("MobObserver", em.GetComponent<TransformComponent>(keeper).Coordinates);
            server.PlayerMan.SetAttachedEntity(pair.Player, ghost);
        });
        await pair.RunSeconds(25f);

        await server.WaitAssertion(() =>
        {
            var routine = em.GetComponent<WGCodaRoutineComponent>(keeper);
            Assert.That(routine.Met, Is.Empty, "The keeper greeted a ghost.");
            Assert.That((em.GetComponent<TransformComponent>(keeper).LocalPosition - started).Length(), Is.LessThan(0.1f),
                "The keeper went about his round for a ghost.");
            Assert.That(em.HasComponent<Content.Shared.SSDIndicator.SSDIndicatorComponent>(keeper), Is.False,
                "The keeper has a sleeper's mark over his head.");

            // The same player, alive and beside him.
            player = em.SpawnAttachedTo("MobHuman", em.GetComponent<TransformComponent>(keeper).Coordinates.Offset(new Vector2(1f, -1f)));
            var minds = server.System<SharedMindSystem>();
            minds.TransferTo(minds.CreateMind(user, "Test Visitor").Owner, player);
        });
        await pair.RunSeconds(2f);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<WGCodaRoutineComponent>(keeper).Met, Does.Contain(user), "The keeper didn't greet a visitor.");
            // Whispered, it isn't said to him.
            Beside();
            chat.TrySendInGameICMessage(player, "Who built the pillars?", Content.Shared.Chat.InGameICChatType.Whisper, false);
        });
        await pair.RunSeconds(4f);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<WGCodaRoutineComponent>(keeper).Thread.ContainsKey(user), Is.False, "The keeper answered a whisper.");
            // "who" alone would be his name; "who built" and "pillars" make it the builders.
            Beside();
            chat.TrySendInGameICMessage(player, "Who built the pillars?", Content.Shared.Chat.InGameICChatType.Speak, false);
        });
        await pair.RunSeconds(4f);

        await server.WaitAssertion(() =>
        {
            var routine = em.GetComponent<WGCodaRoutineComponent>(keeper);
            Assert.That(routine.Thread.TryGetValue(user, out var thread) ? thread.Topic : null, Is.EqualTo("builders"),
                "The keeper took the wrong topic.");
            Assert.That(routine.Told[(user, "builders")], Is.EqualTo(1));
            Beside();
            chat.TrySendInGameICMessage(player, "Why?", Content.Shared.Chat.InGameICChatType.Speak, false);
        });
        await pair.RunSeconds(4f);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<WGCodaRoutineComponent>(keeper).Told[(user, "builders")], Is.EqualTo(2),
                "Asked why, the keeper didn't go on with what he was saying.");
        });

        await pair.CleanReturnAsync();

        // He walks his round between lines; the visitor keeps within earshot.
        void Beside()
        {
            server.System<SharedTransformSystem>().SetCoordinates(player,
                em.GetComponent<TransformComponent>(keeper).Coordinates.Offset(new Vector2(1f, 0f)));
        }
    }

    /// <summary>
    /// The Last Anchor is powered from the moment it first holds, and its failing puts out the site's own lights without
    /// touching one a visitor set down.
    /// </summary>
    [Test]
    public async Task LastAnchorHoldsFromTheStartAndLeavesCarriedLights()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid core = default, lantern = default, lit = default, broken = default;
        var lights = server.System<SharedPointLightSystem>();

        await server.WaitPost(() =>
        {
            Assert.That(server.System<MapLoaderSystem>().TryLoadGrid(map.MapId, new ResPath("/Maps/_WG/CodaSites/last_anchor.yml"),
                out var grid), Is.True);
            core = Find<WGLastAnchorComponent>(em, grid!.Value.Owner);
            // A visitor's lantern, switched off, on the deck beside the core.
            lantern = em.SpawnAttachedTo("FlashlightLantern", em.GetComponent<TransformComponent>(core).Coordinates.Offset(new Vector2(1f, 0f)));
        });
        await pair.RunSeconds(2.5f);

        await server.WaitAssertion(() =>
        {
            var anchor = em.GetComponent<WGLastAnchorComponent>(core);
            Assert.That(anchor.Holding, Is.True);
            Assert.That(em.GetComponent<ApcPowerReceiverComponent>(core).NeedsPower, Is.False,
                "The anchor says it holds, but has no power to hold with.");
            Assert.That(em.GetComponent<Robust.Server.GameObjects.PointLightComponent>(lantern).Enabled, Is.False,
                "The test's lantern should start switched off.");
            // Two of the site's own fittings, one of them broken before the anchor lets go.
            var grid = em.GetComponent<TransformComponent>(core).GridUid;
            var fittings = em.EntityQuery<Robust.Server.GameObjects.PointLightComponent, TransformComponent>()
                .Where(e => e.Item2.ParentUid == grid && e.Item2.Anchored && e.Item1.Enabled && e.Item2.Owner != core)
                .Select(e => e.Item2.Owner).ToList();
            Assert.That(fittings, Has.Count.GreaterThanOrEqualTo(2), "The Last Anchor needs lit fittings of its own.");
            lit = fittings[0];
            broken = fittings[1];
            lights.SetEnabled(broken, false);
            // Fail now, and hold again a second later.
            anchor.FailTime = TimeSpan.FromSeconds(1);
            anchor.NextSwitch = server.ResolveDependency<IGameTiming>().CurTime;
        });
        await pair.RunSeconds(4f);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<WGLastAnchorComponent>(core).Holding, Is.True, "The anchor should hold again.");
            Assert.That(em.GetComponent<Robust.Server.GameObjects.PointLightComponent>(lantern).Enabled, Is.False,
                "The anchor switched on a lantern that isn't its own.");
            Assert.That(em.GetComponent<Robust.Server.GameObjects.PointLightComponent>(lit).Enabled, Is.True,
                "The site's lights didn't come back with the anchor.");
            Assert.That(em.GetComponent<Robust.Server.GameObjects.PointLightComponent>(broken).Enabled, Is.False,
                "The anchor lit a fitting that was dark before it failed.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A healing hull grows a wall back through the girder it broke down into and a cable laid across the gap.</summary>
    [Test]
    public async Task HullGrowsBackThroughItsOwnRemains()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        EntityUid wall = default;

        await server.WaitPost(() =>
        {
            wall = em.SpawnAttachedTo("WallReinforced", map.GridCoords);
            var hull = em.EnsureComponent<WGHullRegenComponent>(map.Grid.Owner);
            hull.RegrowDelay = TimeSpan.FromSeconds(1);
            hull.FleshTime = TimeSpan.FromSeconds(1);
        });
        await pair.RunSeconds(2.5f);

        await server.WaitPost(() =>
        {
            // Broken down to its girder, as a wall is by damage, with a cable run through the breach.
            em.DeleteEntity(wall);
            em.SpawnAttachedTo("Girder", map.GridCoords);
            em.SpawnAttachedTo("CableApcExtension", map.GridCoords);
        });
        await pair.RunSeconds(8f);

        await server.WaitAssertion(() =>
        {
            var tile = maps.TileIndicesFor(map.Grid.Owner, map.Grid.Comp, map.GridCoords);
            var standing = maps.GetAnchoredEntities(map.Grid.Owner, map.Grid.Comp, tile)
                .Select(e => em.GetComponent<MetaDataComponent>(e).EntityPrototype?.ID).ToList();
            Assert.That(standing, Does.Contain("WallReinforced"), "The wall never grew back: " + string.Join(", ", standing));
            Assert.That(standing, Does.Not.Contain("Girder"), "The wall grew back over its own girder.");
            Assert.That(standing, Does.Contain("CableApcExtension"), "The cable under the wall was taken with it.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Aboard the Echo, what turns up on the deck is Echo matter, but not a visitor's rounds; and part of a stack is
    /// what the whole was.
    /// </summary>
    [Test]
    public async Task EchoLeavesVisitorsThingsAlone()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var stacks = server.System<Content.Server.Stack.StackSystem>();
        var echo = map.Grid.Owner;
        EntityUid steel = default, round = default, glass = default;

        await server.WaitPost(() =>
        {
            // A bare deck that is already the Echo: there is nothing on it to decay.
            em.EnsureComponent<WGEchoStationComponent>(echo).Decayed = true;
            var player = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            var minds = server.System<SharedMindSystem>();
            minds.TransferTo(minds.CreateMind(pair.Player!.UserId, "Test Visitor").Owner, player);
            steel = em.SpawnAttachedTo("SheetSteel", map.GridCoords);
            Assert.That(server.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>().TryPickupAnyHand(player, steel), Is.True);
        });
        await pair.RunSeconds(2.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<WGEchoForeignComponent>(steel), Is.True, "What a visitor carried aboard wasn't marked as theirs.");
            var half = stacks.Split(steel, 5, map.GridCoords);
            Assert.That(half, Is.Not.Null);
            Assert.That(em.HasComponent<WGEchoForeignComponent>(half!.Value), Is.True, "Part of a visitor's stack wasn't theirs.");

            // A round unloaded onto the deck, and something that simply turns up there.
            round = em.SpawnAttachedTo("CartridgeCap", map.GridCoords);
            Assert.That(em.HasComponent<Content.Shared.Weapons.Ranged.Components.CartridgeAmmoComponent>(round), Is.True);
            glass = em.SpawnAttachedTo("SheetGlass", map.GridCoords);
        });
        await pair.RunSeconds(7.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<WGEchoItemComponent>(round), Is.False, "A visitor's round became Echo matter.");
            Assert.That(em.HasComponent<WGEchoItemComponent>(glass), Is.True, "Something made aboard the Echo wasn't Echo matter.");
            var half = stacks.Split(glass, 5, map.GridCoords);
            Assert.That(half, Is.Not.Null);
            Assert.That(em.TryGetComponent<WGEchoItemComponent>(half!.Value, out var item) ? item.Home : EntityUid.Invalid,
                Is.EqualTo(echo), "Part of an Echo stack wasn't Echo matter.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Each generated site has its resident, who can walk to every stop of their round on its map; the Waiting Room's
    /// clerk sees whoever has been called and strikes them off; and the Tower's switch quiets its mast.
    /// </summary>
    [Test]
    public async Task ResidentsKeepTheirSites()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var sites = server.System<WGCodaSiteSystem>();
        var interaction = server.System<Content.Shared.Interaction.SharedInteractionSystem>();
        var user = pair.Player!.UserId;
        var names = new[] { "last_anchor", "waiting_room", "broadcast_tower", "graveyard", "orchard" };
        var grids = new Dictionary<string, EntityUid>();
        EntityUid player = default;

        await server.WaitPost(() =>
        {
            var loader = server.System<MapLoaderSystem>();
            for (var i = 0; i < names.Length; i++)
            {
                Assert.That(loader.TryLoadGrid(map.MapId, new ResPath($"/Maps/_WG/CodaSites/{names[i]}.yml"), out var grid,
                    offset: new Vector2(i * 300f, 0f)), Is.True, $"{names[i]} should load.");
                grids[names[i]] = grid!.Value.Owner;
            }

            // A visitor at the clerk's desk.
            var clerk = Find<WGWaitingClerkComponent>(em, grids["waiting_room"]);
            Assert.That(clerk, Is.Not.EqualTo(EntityUid.Invalid), "The Waiting Room has no clerk.");
            player = em.SpawnAttachedTo("MobHuman", em.GetComponent<TransformComponent>(clerk).Coordinates);
            var minds = server.System<SharedMindSystem>();
            minds.TransferTo(minds.CreateMind(user, "Test Visitor").Owner, player);
        });
        await pair.RunSeconds(3f);

        await server.WaitAssertion(() =>
        {
            var residents = new Dictionary<string, EntityUid>
            {
                ["last_anchor"] = Find<WGLastAnchorTenderComponent>(em, grids["last_anchor"]),
                ["waiting_room"] = Find<WGWaitingClerkComponent>(em, grids["waiting_room"]),
                ["broadcast_tower"] = Find<WGTowerOperatorComponent>(em, grids["broadcast_tower"]),
            };
            foreach (var site in new[] { "graveyard", "orchard" })
            {
                residents[site] = em.EntityQuery<WGCodaRoutineComponent, TransformComponent>()
                    .Where(e => e.Item2.GridUid == grids[site]).Select(e => e.Item2.Owner).FirstOrDefault();
            }

            foreach (var (site, resident) in residents)
            {
                Assert.That(em.EntityExists(resident), Is.True, $"{site} has nobody living in it.");
                var routine = em.GetComponent<WGCodaRoutineComponent>(resident);
                Assert.That(routine.Settled, Is.True, $"{site}'s resident never settled.");
                var reach = sites.RoundReach(resident);
                var lost = Enumerable.Range(0, reach.Count).Where(i => !reach[i])
                    .Select(i => routine.Stops[i].At.Count > 0 ? string.Join("/", routine.Stops[i].At) : "their post").ToList();
                Assert.That(lost, Is.Empty, $"{site}'s resident can't get to: " + string.Join(", ", lost));
            }

            // Not called yet: the clerk sends them to sit. Called: they are seen, and hold no ticket after.
            var board = em.GetComponent<WGWaitingBoardComponent>(Find<WGWaitingBoardComponent>(em, grids["waiting_room"]));
            Assert.That(board.Ticketed, Does.Contain(user), "Coming aboard should have given a ticket.");
            interaction.InteractHand(player, residents["waiting_room"]);
            Assert.That(board.Ticketed, Does.Contain(user), "The clerk saw someone who hadn't been called.");
            board.Called.Add(user);
            interaction.InteractHand(player, residents["waiting_room"]);
            Assert.That(board.Ticketed, Does.Not.Contain(user), "Being seen should take the ticket away.");
            Assert.That(board.Seen, Does.Contain(user));

            // The Tower's switch buys quiet, once.
            var tower = em.GetComponent<WGBroadcastTowerComponent>(Find<WGBroadcastTowerComponent>(em, grids["broadcast_tower"]));
            var lever = Find<WGBroadcastSwitchComponent>(em, grids["broadcast_tower"]);
            Assert.That(lever, Is.Not.EqualTo(EntityUid.Invalid), "The Tower has no switch.");
            server.System<SharedTransformSystem>().SetCoordinates(player, em.GetComponent<TransformComponent>(lever).Coordinates);
            interaction.InteractHand(player, lever);
            var now = server.ResolveDependency<IGameTiming>().CurTime;
            Assert.That(tower.MutedUntil, Is.GreaterThan(now), "The switch didn't quiet the mast.");
            var until = tower.MutedUntil;
            interaction.InteractHand(player, lever);
            Assert.That(tower.MutedUntil, Is.EqualTo(until), "The switch moved again before it was ready.");
        });

        await pair.RunSeconds(2f);
        await server.WaitAssertion(() =>
        {
            // Seen once, never ticketed again, though still aboard another of its grids' sites or back on it.
            server.System<SharedTransformSystem>().SetCoordinates(player,
                em.GetComponent<TransformComponent>(Find<WGWaitingClerkComponent>(em, grids["waiting_room"])).Coordinates);
        });
        await pair.RunSeconds(2f);
        await server.WaitAssertion(() =>
        {
            var board = em.GetComponent<WGWaitingBoardComponent>(Find<WGWaitingBoardComponent>(em, grids["waiting_room"]));
            Assert.That(board.Ticketed, Does.Not.Contain(user), "Someone already seen was given another ticket.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A ghost is nobody to the sites: the Orchard's vines don't creep for one and the Waiting Room gives it no ticket.</summary>
    [Test]
    public async Task SitesTakeNoNoticeOfGhosts()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var xforms = server.System<SharedTransformSystem>();
        EntityUid orchard = default, waiting = default, ghost = default;
        var vinesBefore = 0;

        await server.WaitPost(() =>
        {
            var loader = server.System<MapLoaderSystem>();
            Assert.That(loader.TryLoadGrid(map.MapId, new ResPath("/Maps/_WG/CodaSites/orchard.yml"), out var first), Is.True);
            orchard = first!.Value.Owner;
            Assert.That(loader.TryLoadGrid(map.MapId, new ResPath("/Maps/_WG/CodaSites/waiting_room.yml"), out var second,
                offset: new Vector2(300f, 0f)), Is.True);
            waiting = second!.Value.Owner;

            var root = Find<WGOrchardRootComponent>(em, orchard);
            em.GetComponent<WGOrchardRootComponent>(root).GrowEvery = TimeSpan.FromSeconds(1);
            vinesBefore = em.EntityQuery<WGOrchardVineComponent, TransformComponent>().Count(e => e.Item2.GridUid == orchard);
            // Where a living player draws the vines in SitesLoadAndRun.
            ghost = em.SpawnAttachedTo("MobObserver", em.GetComponent<TransformComponent>(root).Coordinates.Offset(new Vector2(6f, 0f)));
            server.PlayerMan.SetAttachedEntity(pair.Player, ghost);
        });
        await pair.RunSeconds(5f);

        await server.WaitAssertion(() =>
        {
            var vines = em.EntityQuery<WGOrchardVineComponent, TransformComponent>().Count(e => e.Item2.GridUid == orchard);
            Assert.That(vines, Is.EqualTo(vinesBefore), "The vines crept towards a ghost.");
            var board = Find<WGWaitingBoardComponent>(em, waiting);
            xforms.SetCoordinates(ghost, em.GetComponent<TransformComponent>(board).Coordinates);
        });
        await pair.RunSeconds(3f);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<TransformComponent>(ghost).GridUid, Is.EqualTo(waiting), "The ghost isn't aboard the Waiting Room.");
            Assert.That(em.GetComponent<WGWaitingBoardComponent>(Find<WGWaitingBoardComponent>(em, waiting)).Ticketed, Is.Empty,
                "The Waiting Room gave a ghost a ticket.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SitesLoadAndRun()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var ticks = (int) server.ResolveDependency<IGameTiming>().TickRate;
        var map = await pair.CreateTestMap();
        var grids = new Dictionary<string, EntityUid>();
        EntityUid player = default;

        await server.WaitPost(() =>
        {
            var loader = server.System<MapLoaderSystem>();
            for (var i = 0; i < Sites.Length; i++)
            {
                var path = Sites[i] == "hospice" ? "/Maps/_WG/PlanetPois/planetary_hospital.yml" : $"/Maps/_WG/CodaSites/{Sites[i]}.yml";
                Assert.That(loader.TryLoadGrid(map.MapId, new ResPath(path), out var grid,
                    offset: new Vector2(i * 300f, 0f)), Is.True, $"{Sites[i]} should load.");
                grids[Sites[i]] = grid!.Value.Owner;
                if (Sites[i] == "hospice")
                    server.System<WGCodaSiteSystem>().PrepareHospice(grid.Value.Owner);
                else if (Sites[i] == "lighthouse")
                    server.System<WGCodaSiteSystem>().PrepareLighthouse(grid.Value.Owner);
            }

            em.GetComponent<WGLastAnchorComponent>(Find<WGLastAnchorComponent>(em, grids["last_anchor"])).HoldTime = TimeSpan.FromSeconds(1);
            em.GetComponent<WGLastAnchorComponent>(Find<WGLastAnchorComponent>(em, grids["last_anchor"])).FailTime = TimeSpan.FromSeconds(1);
            foreach (var cot in em.EntityQuery<WGHospiceCotComponent>())
                cot.HealTime = TimeSpan.FromSeconds(1);
            em.GetComponent<WGOrchardRootComponent>(Find<WGOrchardRootComponent>(em, grids["orchard"])).GrowEvery = TimeSpan.FromSeconds(1);
            var board = em.GetComponent<WGWaitingBoardComponent>(Find<WGWaitingBoardComponent>(em, grids["waiting_room"]));
            board.CallEvery = TimeSpan.FromSeconds(1);
            // Only those who have been aboard are called; the test's player has a ticket.
            board.Ticketed.Add(pair.Player!.UserId);

            // A player, later moved to the Orchard's clearing.
            player = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(grids["hospice"], new Vector2(10.5f, 5.5f)));
            var minds = server.System<SharedMindSystem>();
            var mind = minds.CreateMind(pair.Player!.UserId, "Test Visitor");
            minds.TransferTo(mind.Owner, player);
        });
        await pair.RunTicksSync(ticks * 6);

        await server.WaitAssertion(() =>
        {
            var keeper = Find<WGLighthouseKeeperComponent>(em, grids["lighthouse"]);
            Assert.That(keeper, Is.Not.EqualTo(EntityUid.Invalid), "The keeper is missing.");
            var inventory = server.System<Content.Shared.Inventory.InventorySystem>();
            Assert.That(inventory.TryGetSlotEntity(keeper, "jumpsuit", out _), Is.True, "The keeper should be dressed.");
            var figure = em.SpawnAttachedTo("WGEchoFigure", new EntityCoordinates(grids["hospice"], new Vector2(4.5f, 4.5f)));
            Assert.That(inventory.TryGetSlotEntity(figure, "jumpsuit", out _), Is.True, "An Echo figure should be dressed.");
            Assert.That(em.HasComponent<Content.Shared._WG.Lattice.WGLatticeShelterComponent>(grids["lighthouse"]), Is.True,
                "The Lighthouse should shelter.");
            var docks = em.EntityQuery<Content.Server.Shuttles.Components.DockingComponent, TransformComponent>()
                .Count(d => d.Item2.GridUid == grids["hospice"]);
            Assert.That(docks, Is.GreaterThanOrEqualTo(2), "The Hospice's seal needs docking airlocks to get in by.");
            Assert.That(Find<WGBroadcastTowerComponent>(em, grids["broadcast_tower"]), Is.Not.EqualTo(EntityUid.Invalid));
            var rocks = em.EntityQuery<WGGraveRockComponent, TransformComponent>().Where(e => e.Item2.GridUid == grids["graveyard"]).ToList();
            Assert.That(rocks, Has.Count.GreaterThan(20), "The Graveyard needs its rocks.");
            Assert.That(rocks.Select(r => r.Item1.Index).Distinct().Count(), Is.EqualTo(rocks.Count), "Grave rocks need their own numbers.");

            Assert.That(em.GetComponent<WGWaitingBoardComponent>(Find<WGWaitingBoardComponent>(em, grids["waiting_room"])).Number,
                Is.GreaterThan(0), "The board never called a number.");
        });

        // The Last Anchor switches between holding and failing, its power going with it, and comes back to holding.
        EntityUid core = default;
        await server.WaitPost(() =>
        {
            core = Find<WGLastAnchorComponent>(em, grids["last_anchor"]);
            var anchor = em.GetComponent<WGLastAnchorComponent>(core);
            // It has already cycled above on a one-second hold; start it from holding, due to fail now.
            anchor.Holding = true;
            anchor.FailTime = TimeSpan.FromSeconds(3);
            anchor.HoldTime = TimeSpan.FromSeconds(30);
            anchor.NextSwitch = server.ResolveDependency<IGameTiming>().CurTime;
        });
        await pair.RunSeconds(1.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<WGLastAnchorComponent>(core).Holding, Is.False, "The anchor should have failed.");
            Assert.That(em.GetComponent<ApcPowerReceiverComponent>(core).NeedsPower, Is.True, "A failing anchor loses its power.");
        });
        await pair.RunSeconds(4f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<WGLastAnchorComponent>(core).Holding, Is.True, "The anchor should hold again.");
            Assert.That(em.GetComponent<ApcPowerReceiverComponent>(core).NeedsPower, Is.False, "Holding again, it needs no power.");
        });

        // A hurt visitor laid on a Hospice cot is healed; the player at the Orchard draws its vines.
        EntityUid patient = default;
        int vinesBefore = 0;
        await server.WaitPost(() =>
        {
            var cot = Find<WGHospiceCotComponent>(em, grids["hospice"]);
            patient = em.SpawnAttachedTo("MobHuman", em.GetComponent<TransformComponent>(cot).Coordinates);
            var brute = server.ResolveDependency<IPrototypeManager>().Index<DamageTypePrototype>("Blunt");
            server.System<DamageableSystem>().TryChangeDamage(patient, new DamageSpecifier(brute, 30), true);
            Assert.That(server.System<SharedBuckleSystem>().TryBuckle(patient, null, cot), Is.True, "The patient couldn't lie down.");

            var root = Find<WGOrchardRootComponent>(em, grids["orchard"]);
            vinesBefore = em.EntityQuery<WGOrchardVineComponent, TransformComponent>().Count(e => e.Item2.GridUid == grids["orchard"]);
            server.System<SharedTransformSystem>().SetCoordinates(player,
                em.GetComponent<TransformComponent>(root).Coordinates.Offset(new Vector2(6f, 0f)));
        });
        await pair.RunTicksSync(ticks * 4);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<DamageableComponent>(patient).TotalDamage.Float(), Is.Zero, "The cot didn't heal.");
            var vines = em.EntityQuery<WGOrchardVineComponent, TransformComponent>().Count(e => e.Item2.GridUid == grids["orchard"]);
            Assert.That(vines, Is.GreaterThan(vinesBefore), "The vines didn't creep towards the player.");
        });

        await pair.CleanReturnAsync();
    }

    private static EntityUid Find<T>(IEntityManager em, EntityUid grid) where T : IComponent
    {
        var query = em.EntityQueryEnumerator<T, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid == grid)
                return uid;
        }

        return EntityUid.Invalid;
    }
}
