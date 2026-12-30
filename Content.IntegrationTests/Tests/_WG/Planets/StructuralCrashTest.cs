using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._CE.ZLevels.Core;
using Content.Server._WG.EngineCompat;
using Content.Server._WG.Planets.Flight;
using Content.Shared.Buckle;
using Content.Shared.Damage;
using Content.Shared.Explosion.Components;
using Content.Shared.Maps;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Robust.Shared.Containers;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Audio.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;
using Robust.Shared.Utility;
using static Content.IntegrationTests.Tests._WG.Planets.PlanetFixture;

namespace Content.IntegrationTests.Tests._WG.Planets;

[TestFixture]
public sealed class StructuralCrashTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGSeamPodTest
  components:
  - type: Transform
    anchored: true
  - type: ContainerContainer
    containers:
      pod: !type:Container
- type: entity
  id: WGSeamBagTest
  components:
  - type: ContainerContainer
    containers:
      bag: !type:ContainerSlot
";

    [Test]
    public void FracturesVaryTheirPositionAndCanShearSmallDiagonalSections()
    {
        var hull = new HashSet<Vector2i>();
        for (var x = 0; x < 40; x++)
        for (var y = 0; y < 30; y++) hull.Add(new Vector2i(x, y));
        var layouts = new HashSet<string>();
        var small = false;
        var jagged = false;
        for (var seed = 0; seed < 16; seed++)
        {
            var cut = WGCrashFractures.Plan(hull, 2, seed);
            Assert.That(cut.Select(t => t.X).Distinct().Count(), Is.GreaterThan(1));
            Assert.That(cut.Select(t => t.Y).Distinct().Count(), Is.GreaterThan(1));
            jagged |= cut.Select(t => t.X + t.Y).Distinct().Count() > 1 && cut.Select(t => t.X - t.Y).Distinct().Count() > 1;
            layouts.Add(string.Join(";", cut.OrderBy(t => t.X).ThenBy(t => t.Y)));
            var remaining = new HashSet<Vector2i>(hull);
            remaining.ExceptWith(cut);
            var pieces = WGCrashFractures.Sections(remaining);
            Assert.That(pieces.Count, Is.EqualTo(2));
            small |= pieces.Min(s => s.Count) < hull.Count / 4;
        }
        Assert.That(layouts.Count, Is.GreaterThan(2));
        Assert.That(jagged, Is.True, "Cuts must wander rather than remaining perfect diagonal lines.");
        Assert.That(small, Is.True, "Fractures must allow smaller end/side sections, not always halves.");
    }

    [TestCase(2)]
    [TestCase(4)]
    public void FracturesPreserveSubstantialSections(int parts)
    {
        foreach (var shape in new[] { 0, 1, 2 })
        {
            var tiles = new HashSet<Vector2i>();
            for (var x = 0; x < 30; x++)
            for (var y = 0; y < 20; y++)
            {
                // Rectangle, H hull, and U hull: cuts must honour gaps and narrow connections.
                if (shape == 1 && x > 7 && x < 22 && (y < 7 || y > 12)) continue;
                if (shape == 2 && x > 7 && x < 22 && y > 6) continue;
                tiles.Add(new Vector2i(x, y));
            }
            var cut = WGCrashFractures.Plan(tiles, parts);
            Assert.That(cut.Count, Is.InRange(1, tiles.Count / 8));
            tiles.ExceptWith(cut);
            var sections = WGCrashFractures.Sections(tiles);
            Assert.That(sections.Count, Is.InRange(2, parts));
            Assert.That(sections.Min(s => s.Count), Is.GreaterThanOrEqualTo(6));
        }
    }

    // Three sizes of shipyard hull.
    [TestCase("/SharedMaps/_Mono/Shuttles/Civilian/autumn.yml")]
    [TestCase("/SharedMaps/_Mono/Shuttles/CivilianExp/pelican.yml")]
    [TestCase("/SharedMaps/_Mono/Shuttles/Underground/mudskipper.yml")]
    public async Task RealHullLayoutsHaveBoundedFractures(string path)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<MapLoaderSystem>().TryLoadGrid(map.MapId, new ResPath(path), out var hull), Is.True);
            var tiles = new HashSet<Vector2i>();
            var all = server.System<SharedMapSystem>().GetAllTiles(hull!.Value.Owner, hull.Value.Comp);
            while (all.MoveNext(out var tile)) tiles.Add(tile.Value.GridIndices);
            var cut = WGCrashFractures.Plan(tiles, 4);
            Assert.That(cut.Count, Is.InRange(1, tiles.Count / 8));
            tiles.ExceptWith(cut);
            Assert.That(WGCrashFractures.Sections(tiles).Count, Is.InRange(2, 4));
        });
        await pair.CleanReturnAsync();
    }

    [TestCase(0)]
    [TestCase(35)]
    public async Task BreakupCreatesMovingSectionsAndHurtsCrewOnceWithSeatProtection(int rotation)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        await EnableFeature(pair);
        var layers = await BuildStandalone(pair);
        var ground = layers[0];
        await LayTiles(pair, ground, new Vector2i(-32, -32), new Vector2i(64, 64));
        var hull = await BuildHull(pair, em.GetComponent<MapComponent>(ground).MapId);
        await MapInitHull(pair, hull);
        var originalTiles = 0;
        await server.WaitAssertion(() =>
        {
            server.System<SharedTransformSystem>().SetWorldRotation(hull, Angle.FromDegrees(rotation));
            var grid = em.GetComponent<MapGridComponent>(hull);
            var maps = server.System<SharedMapSystem>();
            var tiles = maps.GetAllTiles(hull, grid);
            while (tiles.MoveNext(out _)) originalTiles++;
            var standing = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(hull, new Vector2(2.5f, 2.5f)));
            var seated = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(hull, new Vector2(3.5f, 2.5f)));
            var chair = em.SpawnAttachedTo("Chair", new EntityCoordinates(hull, new Vector2(3.5f, 2.5f)));
            Assert.That(server.System<SharedBuckleSystem>().TryBuckle(seated, seated, chair), Is.True);
            server.System<SharedPhysicsSystem>().SetLinearVelocity(hull, new Vector2(3f, 0));
            var flight = server.System<WGFlightSystem>();
            flight.StructuralCrash((hull, grid), 1f);
            var effects = em.EntityQueryEnumerator<MetaDataComponent>();
            var bursts = 0;
            while (effects.MoveNext(out var effect, out var meta))
                if (meta.EntityPrototype?.ID == "WGCrashBurst") bursts++;
            Assert.That(bursts, Is.InRange(3, 8), "Visible bursts must cover fractures and interiors without an effect flood.");
            var standingDamage = em.GetComponent<DamageableComponent>(standing).TotalDamage;
            var seatedDamage = em.GetComponent<DamageableComponent>(seated).TotalDamage;
            Assert.That(standingDamage.Float(), Is.GreaterThan(0f));
            Assert.That(seatedDamage.Float(), Is.InRange(1f, standingDamage.Float() - 1f));
            Assert.That(em.HasComponent<KnockedDownComponent>(standing), Is.True);
            flight.StructuralCrash((hull, grid), 1f);
            Assert.That(em.GetComponent<DamageableComponent>(standing).TotalDamage, Is.EqualTo(standingDamage));
        });
        await server.WaitRunTicks(12);
        await server.WaitAssertion(() =>
        {
            var sections = 0;
            var velocities = new List<Vector2>();
            var spins = new List<float>();
            var remaining = 0;
            var latticeTiles = 0;
            var ownedTiles = new HashSet<Vector2i>();
            var latticeType = server.ResolveDependency<ITileDefinitionManager>()["Lattice"].TileId;
            var query = em.EntityQueryEnumerator<MapGridComponent, WGSkidComponent, PhysicsComponent>();
            while (query.MoveNext(out var uid, out var grid, out var skid, out var body))
            {
                if (em.GetComponent<TransformComponent>(uid).MapUid != ground) continue;
                sections++;
                velocities.Add(body.LinearVelocity);
                spins.Add(body.AngularVelocity);
                Assert.That(body.FixedRotation, Is.False);
                Assert.That(float.IsFinite(body.AngularVelocity), Is.True);
                Assert.That(MathF.Abs(body.AngularVelocity), Is.LessThanOrEqualTo(0.65f));
                Assert.That(skid.ScarredTiles.Count, Is.GreaterThan(0), "Every section must leave a terrain trail.");
                Assert.That(float.IsFinite(body.LinearVelocity.LengthSquared()), Is.True);
                Assert.That(skid.Loop, Is.Not.Null, "Every moving section needs its own grind loop.");
                var grind = em.GetComponent<AudioComponent>(skid.Loop!.Value);
                Assert.That(grind.FileName, Is.EqualTo("/Audio/_WG/Planets/Flight/ground_grind_loop.ogg"));
                Assert.That(grind.Params.MaxDistance, Is.GreaterThanOrEqualTo(80f));
                // Each section has its own tile frame; this maps it back onto the hull's.
                Assert.That(server.System<WGGridSplitOriginSystem>().TryGetOffset(uid, hull, out var offset), Is.True);
                var tiles = server.System<SharedMapSystem>().GetAllTiles(uid, grid);
                while (tiles.MoveNext(out var tile))
                {
                    remaining++;
                    Assert.That(ownedTiles.Add(tile.Value.GridIndices + offset), Is.True, "Each original seam cell must belong to exactly one section.");
                    if (tile.Value.Tile.TypeId == latticeType) latticeTiles++;
                }
            }
            Assert.That(sections, Is.InRange(2, 4));
            // Spins start with opposite signs, but touching sections can trade spin while they skid.
            Assert.That(spins.Max() - spins.Min(), Is.GreaterThan(0.05f),
                "Detached sections should retain different spins after ground friction.");
            Assert.That(velocities.Any(v => Vector2.Distance(v, velocities[0]) > 0.1f), Is.True, "Sections need different velocities to separate.");
            Assert.That(latticeTiles, Is.GreaterThan(0), "The tear must retain exposed lattice on a detached section.");
            Assert.That(remaining, Is.EqualTo(originalTiles), "Seam tiles should remain as lattice, not vanish between sections.");
        });
        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Crash sections still moving well after the crash are wedged against each other (a live crash's pieces logged
    /// about a thousand impacts in 30 s); they are settled as static wreckage, and the main hull keeps sliding.
    /// </summary>
    [Test]
    public async Task WedgedDebrisSettlesAsStaticWreckage()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        await EnableFeature(pair);
        var layers = await BuildStandalone(pair);
        var ground = layers[0];
        await LayTiles(pair, ground, new Vector2i(-32, -32), new Vector2i(64, 64));
        var hull = await BuildHull(pair, em.GetComponent<MapComponent>(ground).MapId);
        await MapInitHull(pair, hull);
        var debris = new List<EntityUid>();
        await server.WaitAssertion(() =>
        {
            server.System<SharedPhysicsSystem>().SetLinearVelocity(hull, new Vector2(3f, 0));
            server.System<WGFlightSystem>().StructuralCrash((hull, em.GetComponent<MapGridComponent>(hull)), 1f);
        });
        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            // The main hull is aged and moving too, so only its not being debris keeps it sliding.
            em.EnsureComponent<WGSkidComponent>(hull);
            var query = em.EntityQueryEnumerator<WGSkidComponent>();
            while (query.MoveNext(out var uid, out var skid))
            {
                if (!skid.Debris && uid != hull || em.GetComponent<TransformComponent>(uid).MapUid != ground)
                    continue;
                if (skid.Debris)
                    debris.Add(uid);
                // As if they had jostled this long without stopping.
                skid.Started = server.ResolveDependency<IGameTiming>().CurTime - WGFlightSystem.DebrisSettleTime - System.TimeSpan.FromSeconds(1);
                server.System<SharedPhysicsSystem>().SetLinearVelocity(uid, new Vector2(2f, 0));
            }

            Assert.That(debris, Is.Not.Empty, "The breakup should leave debris sections.");
        });
        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            foreach (var uid in debris)
            {
                if (em.Deleted(uid))
                    continue;
                Assert.That(em.HasComponent<WGSkidComponent>(uid), Is.False, "A wedged section kept skidding.");
                var body = em.GetComponent<PhysicsComponent>(uid);
                Assert.That(body.BodyType, Is.EqualTo(BodyType.Static), "A wedged section should settle as static wreckage.");
                Assert.That(body.LinearVelocity, Is.EqualTo(Vector2.Zero));
            }

            Assert.That(em.GetComponent<PhysicsComponent>(hull).BodyType, Is.Not.EqualTo(BodyType.Static),
                "The main hull isn't debris and stays dynamic.");
            Assert.That(em.GetComponent<PhysicsComponent>(hull).LinearVelocity, Is.Not.EqualTo(Vector2.Zero),
                "The main hull isn't debris and keeps sliding.");
        });
        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }

    /// <summary>A broken hull keeps the one repair snapshot; every other section links back to it for the SRD.</summary>
    [Test]
    public async Task BreakupKeepsOneRepairSnapshot()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        await EnableFeature(pair);
        var layers = await BuildStandalone(pair);
        var ground = layers[0];
        await LayTiles(pair, ground, new Vector2i(-32, -32), new Vector2i(64, 64));
        var hull = await BuildHull(pair, em.GetComponent<MapComponent>(ground).MapId);
        await MapInitHull(pair, hull);
        var chunks = 0;
        var palette = 0;
        await server.WaitAssertion(() =>
        {
            server.System<Content.Server._Mono.ShipRepair.ShipRepairSystem>().GenerateRepairData(hull);
            var data = em.GetComponent<Content.Shared._Mono.ShipRepair.Components.ShipRepairDataComponent>(hull);
            chunks = data.Chunks.Count;
            palette = data.EntityPalette.Count;
            Assert.That(chunks, Is.GreaterThan(0));
            var grid = em.GetComponent<MapGridComponent>(hull);
            server.System<SharedPhysicsSystem>().SetLinearVelocity(hull, new Vector2(3f, 0));
            server.System<WGFlightSystem>().StructuralCrash((hull, grid), 1f);
        });
        await server.WaitRunTicks(12);
        await server.WaitAssertion(() =>
        {
            var sections = 0;
            var query = em.EntityQueryEnumerator<MapGridComponent, WGSkidComponent>();
            while (query.MoveNext(out var uid, out _, out _))
            {
                if (em.GetComponent<TransformComponent>(uid).MapUid != ground || uid == hull) continue;
                sections++;
                Assert.That(em.HasComponent<Content.Shared._Mono.ShipRepair.Components.ShipRepairDataComponent>(uid), Is.False,
                    $"Section {uid} carries its own repair snapshot.");
                Assert.That(em.TryGetComponent<Content.Shared._WG.ShipRepair.WGHullSectionComponent>(uid, out var link), Is.True,
                    $"Section {uid} is not linked to its hull.");
                Assert.That(link!.Hull, Is.EqualTo(hull));
            }
            Assert.That(sections, Is.InRange(1, 3));
            var data = em.GetComponent<Content.Shared._Mono.ShipRepair.Components.ShipRepairDataComponent>(hull);
            Assert.That(data.Chunks.Count, Is.EqualTo(chunks));
            Assert.That(data.EntityPalette.Count, Is.EqualTo(palette));
        });
        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Someone inside machinery the seam takes is put clear of it, not deleted with it, even from a bag inside it, as a
    /// body in a morgue is.
    /// </summary>
    [Test]
    public async Task SeamMachineryGivesUpItsOccupants()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        await EnableFeature(pair);
        var layers = await BuildStandalone(pair);
        var ground = layers[0];
        await LayTiles(pair, ground, new Vector2i(-32, -32), new Vector2i(64, 64));
        var hull = await BuildHull(pair, em.GetComponent<MapComponent>(ground).MapId);
        await MapInitHull(pair, hull);

        var pods = new List<(EntityUid Pod, EntityUid Sleeper, EntityUid Bagged)>();
        await server.WaitAssertion(() =>
        {
            var containers = server.System<SharedContainerSystem>();

            // Stair steps along both diagonals. The planner likes diagonal seams, and one can run beside a single
            // diagonal without touching it, but none gets across the hull without crossing one of the two.
            var spots = new HashSet<Vector2i>();
            for (var y = 0; y < 15; y++)
            for (var x = y; x <= Math.Min(y + 1, 14); x++)
            {
                spots.Add(new Vector2i(x, y));
                spots.Add(new Vector2i(14 - x, y));
            }

            foreach (var spot in spots)
            {
                var at = new EntityCoordinates(hull, spot.X + 0.5f, spot.Y + 0.5f);
                var pod = em.SpawnAttachedTo("WGSeamPodTest", at);
                Assert.That(em.GetComponent<TransformComponent>(pod).Anchored, Is.True, "Precondition: a pod is not anchored.");
                var inPod = containers.GetContainer(pod, "pod");
                var sleeper = em.SpawnAttachedTo("MobHuman", at);
                Assert.That(containers.Insert(sleeper, inPod), Is.True);
                var bag = em.SpawnAttachedTo("WGSeamBagTest", at);
                var bagged = em.SpawnAttachedTo("MobHuman", at);
                Assert.That(containers.Insert(bagged, containers.GetContainer(bag, "bag")), Is.True);
                Assert.That(containers.Insert(bag, inPod), Is.True);

                // Dead but upright, as a cryo pod keeps its patient.
                server.System<MobStateSystem>().ChangeMobState(bagged, MobState.Dead);
                server.System<StandingStateSystem>().Stand(bagged, force: true);
                Assert.That(server.System<StandingStateSystem>().IsDown(bagged), Is.False, "Precondition: the body is upright.");
                pods.Add((pod, sleeper, bagged));
            }

            server.System<SharedPhysicsSystem>().SetLinearVelocity(hull, new Vector2(3f, 0));
            server.System<WGFlightSystem>().StructuralCrash((hull, em.GetComponent<MapGridComponent>(hull)), 1f);
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            var containers = server.System<SharedContainerSystem>();
            var maps = server.System<SharedMapSystem>();
            var lattice = server.ResolveDependency<ITileDefinitionManager>()["Lattice"].TileId;
            var taken = pods.Where(entry => !em.EntityExists(entry.Pod)).ToList();
            Assert.That(taken, Is.Not.Empty, "Precondition: the seam took no pod.");

            using (Assert.EnterMultipleScope())
            {
                foreach (var (_, sleeper, bagged) in taken)
                {
                    foreach (var person in new[] { sleeper, bagged })
                    {
                        Assert.That(em.EntityExists(person), Is.True, "Someone was deleted with their pod.");
                        if (em.EntityExists(person))
                            Assert.That(containers.IsEntityInContainer(person), Is.False, "Someone is still shut in something.");
                    }

                    if (em.EntityExists(bagged))
                        Assert.That(server.System<StandingStateSystem>().IsDown(bagged), Is.True, "A body was left standing on the deck.");
                }

                // A pod the seam ran under goes, occupied or not: what is left stands on deck, not on the seam's lattice.
                foreach (var (pod, _, _) in pods.Where(entry => em.EntityExists(entry.Pod)))
                {
                    var xform = em.GetComponent<TransformComponent>(pod);
                    Assert.That(xform.GridUid, Is.Not.Null, "A pod was left off every deck.");
                    if (xform.GridUid is not { } deck)
                        continue;

                    var tile = maps.GetTileRef(deck, em.GetComponent<MapGridComponent>(deck), xform.Coordinates).Tile;
                    Assert.That(tile.IsEmpty || tile.TypeId == lattice, Is.False, "A machine on the seam was not removed.");
                }
            }
        });
        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }

    /// <summary>Crash bursts never set off a hazard aboard; a gyroscope's shrapnel would chain through the wreck.</summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task BreakupBurstsSpareHazards(bool packed)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        await EnableFeature(pair);
        var layers = await BuildStandalone(pair);
        var ground = layers[0];
        await LayTiles(pair, ground, new Vector2i(-32, -32), new Vector2i(64, 64));
        var hull = await BuildHull(pair, em.GetComponent<MapComponent>(ground).MapId);
        await MapInitHull(pair, hull);

        var gyroscopes = new List<EntityUid>();
        var gyroscopeIsHazard = true;
        await server.WaitPost(() =>
        {
            var flight = server.System<WGFlightSystem>();
            var fitted = new List<EntityUid>();
            var query = em.EntityQueryEnumerator<TransformComponent>();
            while (query.MoveNext(out var uid, out var xform))
            {
                if (xform.GridUid == hull && flight.IsCrashHazard(uid))
                    fitted.Add(uid);
            }
            fitted.ForEach(uid => em.DeleteEntity(uid));

            if (!packed)
                return;
            // A gyroscope on every tile puts one under each burst.
            for (var x = 0; x < 15; x++)
            for (var y = 0; y < 15; y++)
                gyroscopes.Add(em.SpawnAttachedTo("Gyroscope", new EntityCoordinates(hull, x + 0.5f, y + 0.5f)));
            gyroscopeIsHazard = flight.IsCrashHazard(gyroscopes[0]);
        });
        await server.WaitRunTicks(1);
        Assert.That(gyroscopeIsHazard, "A gyroscope no longer counts as a crash hazard.");

        var earlierVisuals = new HashSet<EntityUid>();
        var seam = new HashSet<EntityUid>();
        var bursts = 0;
        await server.WaitPost(() =>
        {
            var visuals = em.EntityQueryEnumerator<ExplosionVisualsComponent>();
            while (visuals.MoveNext(out var uid, out _))
                earlierVisuals.Add(uid);
            server.System<SharedPhysicsSystem>().SetLinearVelocity(hull, new Vector2(3f, 0));
            server.System<WGFlightSystem>().StructuralCrash((hull, em.GetComponent<MapGridComponent>(hull)), 1f);
            // The seam takes its machinery with it.
            seam.UnionWith(gyroscopes.Where(uid => em.IsQueuedForDeletion(uid) || em.Deleted(uid)));
            var effects = em.EntityQueryEnumerator<MetaDataComponent>();
            while (effects.MoveNext(out _, out var meta))
            {
                if (meta.EntityPrototype?.ID == "WGCrashBurst")
                    bursts++;
            }
        });

        await server.WaitRunTicks(10);
        var explosions = 0;
        await server.WaitPost(() =>
        {
            var visuals = em.EntityQueryEnumerator<ExplosionVisualsComponent>();
            while (visuals.MoveNext(out var uid, out _))
            {
                if (!earlierVisuals.Contains(uid))
                    explosions++;
            }
        });

        await server.WaitRunTicks(pair.SecondsToTicks(3f));
        var setOff = 0;
        await server.WaitPost(() => setOff = gyroscopes.Count(uid => !seam.Contains(uid) && !em.EntityExists(uid)));

        TestContext.Out.WriteLine($"packed {packed}: {bursts} bursts, {explosions} explosions, {seam.Count} gyroscopes in the seam, {setOff} set off");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(bursts, Is.InRange(3, 8), "Every burst must still show, exploding or not.");
            if (packed)
            {
                Assert.That(explosions, Is.Zero, "A burst exploded beside a gyroscope.");
                Assert.That(setOff, Is.Zero, "A crash burst set off a gyroscope.");
            }
            else
            {
                Assert.That(explosions, Is.GreaterThan(0), "With no hazard aboard, the bursts must still explode.");
            }
        }

        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }
}
