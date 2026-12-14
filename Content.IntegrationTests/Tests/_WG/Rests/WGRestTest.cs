#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._Mono.Cleanup;
using Content.Server._WG.Lattice;
using Content.Server._WG.Planets;
using Content.Server._WG.Rests;
using Content.Server.Shuttles.Components;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.CodaSong;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.Planets;
using Content.Shared._WG.Rests;
using Content.Shared.Shuttles.Components;
using Content.Shared.Stacks;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Rests;

/// <summary>
/// Inside a Rest the field reads as anchored space and outside as the Coda, it sings as far as it holds, and a map's
/// Rests stand well apart.
/// </summary>
[TestFixture]
[TestOf(typeof(WGRestSystem))]
public sealed class WGRestTest
{
    [Test]
    public async Task ARestHoldsItsPatchOfTheCoda()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var centre = new Vector2(100000f, 0f);

        await server.WaitAssertion(() =>
        {
            var lattice = em.System<WGLatticeSystem>();
            var rests = em.System<WGRestSystem>();
            lattice.Setup(map.MapUid);
            var field = em.GetComponent<WGLatticeFieldComponent>(map.MapUid);
            var profile = server.ResolveDependency<IPrototypeManager>().Index(field.Profile);
            Assert.That(lattice.Locate(map.MapUid, centre).Band, Is.GreaterThanOrEqualTo(profile.HazardBand),
                "The test's point should be in the Coda before the Rest is there.");

            var rest = rests.PlaceAt(map.MapUid, centre);
            var radius = em.GetComponent<WGRestComponent>(rest).Radius;
            Assert.That(radius, Is.InRange(500f, 5000f), "A Rest should hold a patch a ship can sit in, not the whole band.");
            Assert.That(em.GetComponent<TransformComponent>(rest).ParentUid, Is.EqualTo(map.MapUid), "A Rest sits on the map itself.");

            Assert.Multiple(() =>
            {
                Assert.That(lattice.Locate(map.MapUid, centre).Band, Is.LessThan(profile.HazardBand), "Its middle is still the Coda.");
                Assert.That(lattice.Locate(map.MapUid, centre + new Vector2(radius * 0.9f, 0f)).Band, Is.LessThan(profile.HazardBand),
                    "Just inside its edge is still the Coda.");
                Assert.That(lattice.Locate(map.MapUid, centre + new Vector2(radius + 1500f, 0f)).Band,
                    Is.GreaterThanOrEqualTo(profile.HazardBand), "Well outside it should still be the Coda.");
                Assert.That(profile.Bands[lattice.Locate(map.MapUid, centre).Band].MaxDrift, Is.InRange(1f, 99f),
                    "Drift should stop climbing short of the worst inside.");
                Assert.That(lattice.FtlWorksAt(new MapCoordinates(centre, map.MapId)), Is.False,
                    "A Rest calms the Coda without mending drives: ships still fly in and out.");
                Assert.That(rests.RestAt(map.MapUid, centre + new Vector2(radius * 0.5f, 0f)), Is.EqualTo(rest));
                Assert.That(rests.RestAt(map.MapUid, centre + new Vector2(radius + 100f, 0f)), Is.Null);
                Assert.That(rests.Nearest(map.MapUid, Vector2.Zero)?.Uid, Is.EqualTo(rest));
            });

            var song = em.GetComponent<WGSongSourceComponent>(rest);
            Assert.That(song.Range, Is.EqualTo(radius), "It should sing as far as it holds.");
            var pieces = server.ResolveDependency<IPrototypeManager>().EnumeratePrototypes<WGCodaSongPrototype>();
            Assert.That(pieces.Any(p => p.Source == song.Source), Is.True, $"No piece is written for '{song.Source}'.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SpaceCleanupLeavesARestAndItsRift()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var centre = new Vector2(100000f, 0f);

        await server.WaitAssertion(() =>
        {
            var rests = em.System<WGRestSystem>();
            var cleanup = em.System<SpaceCleanupSystem>();
            em.System<WGLatticeSystem>().Setup(map.MapUid);

            var rest = rests.PlaceAt(map.MapUid, centre);
            var rift = rests.RiftOf(rest);
            Assert.That(rift, Is.Not.Null, "A Rest should have its rift.");

            var junk = em.SpawnEntity("Crowbar", new MapCoordinates(centre + new Vector2(200f, 0f), map.MapId));
            Assert.Multiple(() =>
            {
                Assert.That(cleanup.WGShouldEntityCleanup(junk, 1f), Is.True, "Lonely junk should go, or this test shows nothing.");
                Assert.That(cleanup.WGShouldEntityCleanup(rest, 1f), Is.False, "Space cleanup would delete a Rest nobody is at.");
                Assert.That(cleanup.WGShouldEntityCleanup(rift!.Value, 1f), Is.False, "Space cleanup would delete a rift nobody is at.");
            });

            var pocket = rests.EnsurePocket(rest);
            var ways = 0;
            var rifts = em.EntityQueryEnumerator<WGRiftComponent, TransformComponent>();
            while (rifts.MoveNext(out var way, out _, out var xform))
            {
                if (xform.MapUid != pocket.Owner)
                    continue;

                ways++;
                Assert.That(cleanup.WGShouldEntityCleanup(way, 1f), Is.False, "Space cleanup would delete a pocket's way back.");
            }

            Assert.That(ways, Is.GreaterThan(0), "A pocket should have its way back.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AMapIsGivenItsRestsInTheCoda()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var lattice = em.System<WGLatticeSystem>();
            var rests = em.System<WGRestSystem>();
            lattice.Setup(map.MapUid);
            var want = server.ResolveDependency<IConfigurationManager>().GetCVar(WGRestCVars.Count);
            Assert.That(want, Is.GreaterThan(1), "The test needs more than one Rest to check they keep apart.");
            // The system may already have given the map its Rests by itself.
            rests.PlaceMissing(map.MapUid);
            var placed = rests.RestsOn(map.MapUid);
            Assert.That(placed, Has.Count.EqualTo(want));
            Assert.That(rests.PlaceMissing(map.MapUid), Is.EqualTo(0), "A map with its Rests should be given no more.");
            foreach (var (_, position, radius) in placed)
            {
                Assert.That(position.Length(), Is.GreaterThan(66000f), "A Rest should lie out in the Coda.");
                Assert.That(radius, Is.GreaterThan(0f));
            }

            Assert.That((placed[0].Position - placed[1].Position).Length(), Is.GreaterThan(15000f), "Rests should lie well apart.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A rift turns away a ship with no exotic matter, takes one piece from one that has it and carries her to the
    /// pocket; the way back is free.
    /// </summary>
    [Test]
    public async Task ARiftCarriesAFedShipToItsPocketAndBack()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var rests = em.System<WGRestSystem>();
        var xforms = em.System<SharedTransformSystem>();
        var centre = new Vector2(100000f, 0f);
        EntityUid rest = default, ship = default, pocket = default;

        await server.WaitAssertion(() =>
        {
            em.System<WGLatticeSystem>().Setup(map.MapUid);
            rest = rests.PlaceAt(map.MapUid, centre);
            Assert.That(rests.RiftOf(rest), Is.Not.Null, "A Rest should have a rift.");
            var rift = rests.RiftOf(rest)!.Value;
            Assert.That((xforms.GetWorldPosition(rift) - centre).Length(), Is.LessThan(1f), "The rift stands at the Rest's middle.");
            Assert.That(em.GetComponent<WGRiftComponent>(rift).Toll, Is.Not.Null, "The way in should ask for something.");
            Assert.That(em.GetComponent<Content.Server._Mono.Radar.RadarBlipComponent>(rift).Config.Shape,
                Is.EqualTo(Content.Shared._Mono.Radar.RadarBlipShape.WGRift), "A rift should read as a rift on a scope.");
            // It holds a chord of its own, heard less far than the Rest's piece so it is the one heard beside it.
            var held = em.GetComponent<WGSongSourceComponent>(rift);
            var protos = server.ResolveDependency<IPrototypeManager>();
            Assert.That(protos.EnumeratePrototypes<WGCodaSongPrototype>().Any(s => s.Source == held.Source), Is.True,
                $"No piece is written for '{held.Source}'.");
            Assert.That(held.Range, Is.LessThan(em.GetComponent<WGSongSourceComponent>(rest).Range));
            Assert.That(em.GetComponent<WGRiftComponent>(rift).Carried is Robust.Shared.Audio.SoundPathSpecifier sound
                && server.ResolveDependency<Robust.Shared.ContentPack.IResourceManager>().ContentFileExists(sound.Path), Is.True,
                "The sound of being carried through is missing.");

            // A small plated hull that can jump, held in the rift.
            var maps = em.System<SharedMapSystem>();
            var grid = maps.CreateGridEntity(map.MapId);
            xforms.SetWorldPosition(grid, centre);
            var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            for (var x = -2; x <= 2; x++)
            {
                for (var y = -2; y <= 2; y++)
                {
                    maps.SetTile(grid, grid.Comp, new Vector2i(x, y), plating);
                }
            }

            em.EnsureComponent<ShuttleComponent>(grid);
            ship = grid;
        });
        await pair.RunSeconds(8f);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<TransformComponent>(ship).MapUid, Is.EqualTo(map.MapUid),
                "A ship with no exotic matter aboard should be turned away.");
            Assert.That(em.HasComponent<FTLComponent>(ship), Is.False);
            em.SpawnEntity("WGMaterialExoticMatter1", new EntityCoordinates(ship, new Vector2(0.5f, 0.5f)));
        });
        // The hold, the jump, and long enough after that a rift she came out beside would have taken her again.
        await pair.RunSeconds(65f);

        await server.WaitAssertion(() =>
        {
            var xform = em.GetComponent<TransformComponent>(ship);
            Assert.That(em.TryGetComponent<WGPocketComponent>(xform.MapUid, out var comp), Is.True,
                "A fed ship held in the rift should come out in the pocket and stay there.");
            Assert.That(comp!.Rest, Is.EqualTo(rest));
            pocket = xform.MapUid!.Value;
            Assert.That(em.EntityQuery<StackComponent, TransformComponent>()
                    .Any(e => e.Item2.GridUid == ship && e.Item1.StackTypeId == "WGExoticMatter" && e.Item1.Count > 0), Is.False,
                "The rift should have taken the piece of exotic matter.");

            var back = em.EntityQuery<WGRiftComponent, TransformComponent>().Where(e => e.Item2.MapUid == pocket).ToList();
            Assert.That(back, Has.Count.EqualTo(1), "A pocket has one way back.");
            Assert.That(back[0].Item1.Back && back[0].Item1.Toll == null, Is.True, "The way back should ask nothing.");
            Assert.That(em.EntityQuery<MapGridComponent, TransformComponent>().Count(e => e.Item2.MapUid == pocket && e.Item2.Owner != ship),
                Is.GreaterThan(0), "A pocket should hold wrecks.");
            Assert.That(rests.EnsurePocket(rest).Owner, Is.EqualTo(pocket), "A Rest has one pocket.");

            // It is a star system of one of the written kinds, and its way back stands off from the star.
            Assert.That(comp.Kind, Is.Not.Null, "A pocket should be one of the written kinds.");
            var kind = server.ResolveDependency<IPrototypeManager>().Index(comp.Kind!.Value);
            Assert.That(em.GetComponent<Content.Shared._FarHorizons.StarSystem.StarSystemMapComponent>(pocket).System,
                Is.EqualTo(kind.System));
            Assert.That(comp.Entry.Length(), Is.EqualTo(kind.RiftDistance).Within(1f));
            Assert.That((xforms.GetWorldPosition(back[0].Item2) - comp.Entry).Length(), Is.LessThan(1f));
            Assert.That((xforms.GetWorldPosition(ship) - comp.Entry).Length(), Is.LessThan(1000f),
                "She should have come out by the way back, not by the star.");
            var worlds = server.ResolveDependency<IPrototypeManager>().Index(kind.System).Planets.Count;
            Assert.That(em.EntityQuery<MetaDataComponent, TransformComponent>()
                    .Count(e => e.Item2.MapUid == pocket && e.Item1.EntityPrototype?.ID == "PlanetEntity"), Is.EqualTo(worlds),
                "Every world of the pocket's system should be there.");

            // No drive works in a pocket.
            var attempt = new Content.Server.Shuttles.Events.ConsoleFTLAttemptEvent(ship, false, string.Empty);
            em.EventBus.RaiseEvent(EventSource.Local, ref attempt);
            Assert.That(attempt.Cancelled, Is.True, "A ship in a pocket should not be able to jump out of it.");

            // Held in the way back.
            xforms.SetWorldPosition(ship, xforms.GetWorldPosition(back[0].Item2));
        });
        await pair.RunSeconds(20f);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<TransformComponent>(ship).MapUid, Is.EqualTo(map.MapUid), "The way back should carry her home.");
            Assert.That((xforms.GetWorldPosition(ship) - centre).Length(), Is.InRange(100f, 1000f),
                "She should come out near the Rest, and not inside its rift.");
            em.DeleteEntity(ship);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A survey logger left in a pocket records it and sells for it; a second logger finds the pocket already recorded.</summary>
    [Test]
    public async Task ASurveyLoggerRecordsAPocketOnce()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid pocket = default, first = default, second = default, home = default;

        await server.WaitAssertion(() =>
        {
            var rests = em.System<WGRestSystem>();
            em.System<WGLatticeSystem>().Setup(map.MapUid);
            pocket = rests.EnsurePocket(rests.PlaceAt(map.MapUid, new Vector2(100000f, 0f)));
            var inPocket = new MapCoordinates(new Vector2(200f, 0f), em.GetComponent<MapComponent>(pocket).MapId);
            first = em.SpawnEntity("WGSurveyLogger", inPocket);
            // One that never leaves the sector records nothing.
            home = em.SpawnEntity("WGSurveyLogger", new MapCoordinates(Vector2.Zero, map.MapId));
            foreach (var logger in new[] { first, home })
            {
                em.GetComponent<WGSurveyLoggerComponent>(logger).SurveySeconds = 4f;
            }
        });
        await pair.RunSeconds(8f);

        await server.WaitAssertion(() =>
        {
            var comp = em.GetComponent<WGSurveyLoggerComponent>(first);
            Assert.That(comp.Surveys, Is.EqualTo(1), "A logger kept in a pocket should record it.");
            Assert.That(em.GetComponent<WGSurveyLoggerComponent>(home).Surveys, Is.EqualTo(0));
            Assert.That(em.System<WGSurveyLoggerSystem>().Recorded(pocket), Is.True);
            var pricing = em.System<Content.Server.Cargo.Systems.PricingSystem>();
            Assert.That(pricing.GetPrice(first) - pricing.GetPrice(home), Is.EqualTo(comp.PricePerSurvey).Within(1.0),
                "A recorded pocket should be what the logger sells for.");

            second = em.SpawnEntity("WGSurveyLogger", em.GetComponent<TransformComponent>(first).Coordinates);
            em.GetComponent<WGSurveyLoggerComponent>(second).SurveySeconds = 4f;
        });
        await pair.RunSeconds(8f);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<WGSurveyLoggerComponent>(second).Surveys, Is.EqualTo(0), "A pocket is recorded once a round.");
            Assert.That(em.GetComponent<WGSurveyLoggerComponent>(first).Surveys, Is.EqualTo(1));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Every pocket kind opens with its worlds; a world with a surface can be landed on and is built only when a ship
    /// comes.
    /// </summary>
    [Test]
    public async Task PocketWorldsAreBuiltOnlyWhenWanted()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var protos = server.ResolveDependency<IPrototypeManager>();
        var networks = PlanetCVars.PlanetNetworks;
        var opened = new List<(WGPocketPrototype Kind, EntityUid Map)>();

        var before = false;
        await server.WaitAssertion(() =>
        {
            before = server.CfgMan.GetCVar(networks);
            server.CfgMan.SetCVar(networks, true);
            var rests = em.System<WGRestSystem>();
            em.System<WGLatticeSystem>().Setup(map.MapUid);
            var surfaces = protos.EnumeratePrototypes<WGPlanetSurfacePrototype>().ToDictionary(s => s.PlanetType.Id);
            var kinds = protos.EnumeratePrototypes<WGPocketPrototype>().ToList();
            Assert.That(kinds, Is.Not.Empty);
            var at = 0;
            foreach (var kind in kinds)
            {
                var rest = rests.PlaceAt(map.MapUid, new Vector2(90000f + 25000f * at++, 0f));
                // An admin's choice holds until someone has been through.
                Assert.That(rests.TrySetKind(rest, kind.ID), Is.True, $"{kind.ID}: an unopened Rest would not take a pocket.");
                var pocket = rests.EnsurePocket(rest);
                Assert.That(pocket.Comp.Kind?.Id, Is.EqualTo(kind.ID), "A Rest did not open on the pocket chosen for it.");
                Assert.That(rests.TrySetKind(rest, kind.ID), Is.False, "An opened Rest took a new pocket.");
                opened.Add((kind, pocket.Owner));
                Assert.That(em.EntityQuery<WGSongSourceComponent, TransformComponent>()
                        .Count(s => s.Item2.MapUid == pocket.Owner && s.Item1.Presence != null && s.Item1.Source == kind.Song),
                    Is.EqualTo(kind.Song == null ? 0 : 1), $"{kind.ID}: a pocket should be filled with its own piece.");
                var system = protos.Index(kind.System);
                var landable = system.Planets.Where(p => surfaces.ContainsKey(p.Planet.Id)).ToList();
                var bodies = em.EntityQuery<WGSectorPlanetComponent, TransformComponent>().Where(e => e.Item2.MapUid == pocket.Owner).ToList();
                Assert.That(bodies, Has.Count.EqualTo(landable.Count), $"{kind.ID}: every world with a surface should be registered.");
                foreach (var world in landable)
                {
                    Assert.That(surfaces[world.Planet.Id].BuildAtRoundStart, Is.False,
                        $"{surfaces[world.Planet.Id].ID} would be built before anyone had found its pocket.");
                    Assert.That(world.Distance, Is.GreaterThan(kind.RiftDistance + 2000f),
                        $"{kind.ID}: {world.Planet.Id} lies too near the way back.");
                }

                foreach (var (body, _) in bodies)
                {
                    Assert.That(body.Network, Is.Null, $"{kind.ID}: a world was built before any ship came for it.");
                }
            }

            // The tundra world builds for a ship that comes near it, and not for one far off.
            var hiems = em.EntityQuery<WGSectorPlanetComponent>().First(p => p.Surface == "WGSurfaceHiems");
            var xform = em.GetComponent<TransformComponent>(hiems.Owner);
            var where = em.System<SharedTransformSystem>().GetWorldPosition(xform);
            Assert.That(rests.TryBuildWorldNear(xform.MapUid!.Value, where + new Vector2(400000f, 0f)), Is.False, "A world was built for a ship far from it.");
            Assert.That(hiems.Network, Is.Null);
            Assert.That(rests.TryBuildWorldNear(xform.MapUid!.Value, where + new Vector2(3000f, 0f)), Is.True, "A world was not built for a ship that came near.");
            Assert.That(hiems.OrbitMap, Is.Not.Null, "A built world has no orbit to enter.");
            Assert.That(em.TryGetEntity(hiems.Network, out var network), Is.True);
            Assert.That(em.EntityExists(em.GetComponent<WGPlanetNetworkComponent>(network!.Value).GroundMap), Is.True);
            server.CfgMan.SetCVar(networks, before);
        });

        // Hulls load one a second. Then every pocket has an unowned derelict with crew aboard, and bringing one home
        // grants its title.
        for (var waited = 0; waited < 120 && !em.System<WGRestSystem>().Furnished; waited += 5)
            await pair.RunSeconds(5f);

        await server.WaitAssertion(() =>
        {
            var rests = em.System<WGRestSystem>();
            Assert.That(rests.Furnished, Is.True, "The pockets' hulls were never all loaded.");

            // A built world sings its pocket's piece on every layer.
            var built = em.EntityQuery<WGSectorPlanetComponent>().First(p => p.Surface == "WGSurfaceHiems");
            Assert.That(em.TryGetEntity(built.Network, out var world), Is.True);
            var layers = em.GetComponent<WGPlanetNetworkComponent>(world!.Value);
            foreach (var layer in layers.Layers.Append(layers.GroundMap).Append(layers.OrbitMap))
            {
                Assert.That(em.EntityQuery<WGSongSourceComponent, TransformComponent>().Any(s => s.Item2.MapUid == layer && s.Item1.Presence != null),
                    Is.True, "A layer of a pocket's world has none of the pocket's song.");
            }
            foreach (var (kind, pocket) in opened)
            {
                if (kind.Derelicts.Count == 0)
                    continue;

                Assert.That(em.EntityQuery<MetaDataComponent, TransformComponent>().Any(e => e.Item2.MapUid == pocket
                        && (e.Item1.EntityPrototype?.ID.StartsWith("WGWreckZombie") ?? false)), Is.True,
                    $"{kind.ID}: no derelict with what is left of its crew aboard.");
                Assert.That(em.EntityQuery<WGDerelictComponent, TransformComponent>().Any(e => e.Item2.MapUid == pocket), Is.True,
                    $"{kind.ID}: no hull marked as nobody's.");
            }

            var (hull, at) = em.EntityQuery<WGDerelictComponent, TransformComponent>().Select(e => (e.Item1.Owner, e.Item2)).First();
            var salvager = em.SpawnEntity("MobHuman", new EntityCoordinates(hull, Vector2.Zero));
            var title = rests.GrantSalvage(hull, salvager);
            Assert.That(title, Is.Not.Null, "A derelict brought home earned no title.");
            Assert.That(em.GetComponent<Content.Shared._NF.Shipyard.Components.ShuttleDeedComponent>(title!.Value).ShuttleUid, Is.EqualTo(hull));
            Assert.That(em.HasComponent<Content.Shared._NF.Shipyard.Components.ShuttleDeedComponent>(hull), Is.True, "The hull has no deed of its own.");
            Assert.That(em.HasComponent<WGDerelictComponent>(hull), Is.False, "A hull with a title is still marked as nobody's.");
            Assert.That(rests.GrantSalvage(hull, salvager), Is.Null, "A hull was given a second title.");
        });

        await pair.CleanReturnAsync();
    }
}
