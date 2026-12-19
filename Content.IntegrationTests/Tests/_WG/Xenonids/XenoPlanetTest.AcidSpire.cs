#nullable enable
using System.Numerics;
using Content.Server._WG.Xenonids.Construction.AcidSpire;
using Content.Server.Shuttles.Components;
using Content.Shared._CE.ZLevels.Core.Components;
using Content.Shared._WG.PlanetMap;
using Content.Shared._WG.Xenonids.Construction.Events;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Maps;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using static Content.IntegrationTests.Tests._WG.Caverns.CavernFixture;

namespace Content.IntegrationTests.Tests._WG.Xenonids;

public sealed partial class XenoPlanetTest
{
    private const string SpireId = "WGXenoAcidSpire";

    /// <summary>Test the landing ring boundary, actual secretion, spacing and the shared hive cap.</summary>
    [Test]
    public async Task AcidSpirePlacement()
    {
        await using var pair = await PoolManager.GetServerClient();
        var (planet, centre) = await Create(pair);
        var em = planet.Entities;
        var proto = pair.Server.ResolveDependency<IPrototypeManager>().Index<EntityPrototype>(SpireId);
        await pair.Server.WaitAssertion(() =>
        {
            var hive = SpawnHive(planet);
            var builder = em.SpawnAttachedTo("CMXenoHivelord", planet.At(centre));
            SetHive(planet, hive, builder);
            var at = planet.At(centre + new Vector2i(1, 0));
            SetHive(planet, hive, em.SpawnAttachedTo("XenoWeeds", at));
            var map = em.EnsureComponent<WGPlanetMapComponent>(planet.World.Layers[^1]);
            map.Centre = at.Position;
            map.LandingRadius = 96;

            string? Failure(EntityCoordinates position)
            {
                var ev = new WGXenoPlacementAttemptEvent(proto, position);
                em.EventBus.RaiseLocalEvent(builder, ref ev);
                return ev.Failure;
            }

            EntityCoordinates East(float distance) => new(planet.Ground, at.Position + new Vector2(distance, 0));
            Assert.That(Failure(at), Is.EqualTo("wg-xeno-spire-landing"));
            Assert.That(Failure(East(175)), Is.EqualTo("wg-xeno-spire-landing"));
            Assert.That(Failure(East(176)), Is.EqualTo("wg-xeno-spire-landing"));
            Assert.That(Failure(East(177)), Is.Null);
            map.Centre = at.Position - new Vector2(0, 177);
            Assert.That(Failure(new EntityCoordinates(planet.World.Cavern, at.Position)), Is.EqualTo("wg-xeno-spire-landing"));
            map.LandingRadius = 0;
            Assert.That(Failure(at), Is.EqualTo("wg-xeno-spire-landing"));
            map.LandingRadius = 96;

            var finish = new XenoSecreteStructureDoAfterEvent(em.GetNetCoordinates(at), SpireId);
            Finish(planet, finish, builder, null);
            em.EventBus.RaiseLocalEvent(builder, finish);
            Assert.That(finish.Handled, Is.True);
            Assert.That(Failure(East(29)), Is.EqualTo("wg-xeno-spire-spacing"));
            // All ten spires lie outside the protected area.
            foreach (var offset in new[] { 30, 60, 90, 120, 150, -30, -60, -90, -120 })
            {
                var site = East(offset);
                Assert.That(Failure(site), Is.Null);
                SetHive(planet, hive, em.SpawnAttachedTo(SpireId, site));
            }

            Assert.That(Failure(East(-150)), Is.EqualTo("wg-xeno-spire-limit"));
        });

        await Teardown(pair, planet.World);
        await pair.CleanReturnAsync();
    }

    /// <summary>A pre-existing spire loses its lock as soon as the engines enter the protected zone.</summary>
    [Test]
    public async Task AcidSpireEngines([Values] bool airborne)
    {
        await using var pair = await PoolManager.GetServerClient();
        var (planet, centre) = await Create(pair);
        var em = planet.Entities;
        var tiles = pair.Server.ResolveDependency<ITileDefinitionManager>();
        await pair.RunSeconds(2);
        EntityUid ship = default, landing = default, ordinary = default, gyro = default, spire = default;
        FixedPoint2 Damage(EntityUid uid) => em.GetComponent<DamageableComponent>(uid).TotalDamage;
        await pair.Server.WaitPost(() =>
        {
            var at = planet.At(centre);
            // A legacy spire can reach the ring. The western edge is 30.5 tiles east of the spire.
            var zone = em.GetComponent<WGPlanetMapComponent>(planet.World.Layers[^1]);
            zone.Centre = at.Position + new Vector2(60.5f, 0.5f);
            zone.LandingRadius = 30;
            spire = em.SpawnAttachedTo(SpireId, at);
            var maps = em.System<SharedMapSystem>();
            var transform = em.System<SharedTransformSystem>();
            var floor = new Tile(tiles["FloorSteel"].TileId);
            EntityUid Hull(EntityUid layer, float offset)
            {
                var grid = maps.CreateGridEntity(em.GetComponent<MapComponent>(layer).MapId);
                // Keep the unpowered test hulls at their assigned altitude throughout the firing cycle.
                em.EnsureComponent<CEZMappingAnchorGridComponent>(grid);
                transform.SetLocalPosition(grid.Owner, at.Position + new Vector2(offset, 0));
                for (var x = 0; x < 3; x++)
                    maps.SetTile(grid, new Vector2i(x, 0), floor);
                em.EnsureComponent<ShuttleComponent>(grid.Owner);
                return grid.Owner;
            }

            var orbit = Hull(planet.World.Layers[^1], 3);
            em.SpawnAttachedTo("Thruster", new EntityCoordinates(orbit, 0.5f, 0.5f));
            ship = Hull(airborne ? planet.World.Layers[1] : planet.Ground, 12);
            ordinary = em.SpawnAttachedTo("Thruster", new EntityCoordinates(ship, 0.5f, 0.5f));
            landing = em.SpawnAttachedTo("WGThrusterLanding", new EntityCoordinates(ship, 1.5f, 0.5f));
            gyro = em.SpawnAttachedTo("Gyroscope", new EntityCoordinates(ship, 2.5f, 0.5f));
        });

        await pair.RunSeconds(1);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<WGAcidSpireComponent>(spire).Target, Is.EqualTo(ship));
            Assert.That(Damage(landing), Is.EqualTo(FixedPoint2.Zero));
        });

        await pair.RunSeconds(3);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(Damage(landing), Is.EqualTo(FixedPoint2.New(50)));
            Assert.That(Damage(ordinary), Is.EqualTo(FixedPoint2.Zero));
            Assert.That(Damage(gyro), Is.EqualTo(FixedPoint2.Zero));
            em.System<SharedTransformSystem>().SetLocalPosition(ship, planet.At(centre).Position + new Vector2(30, 0));
        });
        await pair.RunSeconds(5);
        await pair.Server.WaitAssertion(() =>
        {
            var zone = em.GetComponent<WGPlanetMapComponent>(planet.World.Layers[^1]);
            var position = em.System<SharedTransformSystem>().GetWorldPosition(ordinary);
            Assert.That(em.GetComponent<TransformComponent>(ship).MapUid, Is.EqualTo(airborne ? planet.World.Layers[1] : planet.Ground));
            Assert.That(Vector2.Distance(position, zone.Centre), Is.EqualTo(zone.LandingRadius));
            Assert.That(em.GetComponent<WGAcidSpireComponent>(spire).Target, Is.Null);
            Assert.That(Damage(ordinary), Is.EqualTo(FixedPoint2.Zero), "The ring boundary is protected.");
            Assert.That(Damage(landing), Is.EqualTo(FixedPoint2.New(50)), "No further hits inside the ring.");
        });

        await Teardown(pair, planet.World);
        await pair.CleanReturnAsync();
    }
}
