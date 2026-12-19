#nullable enable
using Content.IntegrationTests.Tests._WG.Drydock;
using Content.Server.StationEvents.Components;
using Content.Shared._WG.Drydock;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Content.Server._NF.StationEvents.Components;
using Content.Server._WG.Drydock;
using Content.Server._WG.ShipShields;
using System.Collections.Generic;
using Content.Shared._Crescent.Hardpoints;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared.Maps;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Feedback;

/// <summary>Ship reports from the 2026-12-09 feedback export.</summary>
[TestFixture]
public sealed class WGFeedbackBatch1209ShipsTest
{
    /// <summary>#1999: a gun that can't be wrenched is scrapped by a hull break, not packed into a flatpack nobody can move.</summary>
    [Test]
    public async Task UnanchorableGunsAreNotSalvagedWholeTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var drydock = server.System<WGDrydockSystem>();
            var adsOnly = server.EntMan.SpawnAttachedTo("WeaponTurretHarbringer", map.GridCoords);
            var wrenchable = server.EntMan.SpawnAttachedTo("WeaponTurretSunder", map.GridCoords);

            Assert.Multiple(() =>
            {
                Assert.That(drydock.IsSalvagedWhole(adsOnly), Is.False, "An unanchorable gun was packed whole.");
                Assert.That(drydock.IsSalvagedWhole(wrenchable), Is.True, "A wrenchable gun was not packed whole.");
                var scrap = WGDrydockSystem.ScrappedGunMaterials(
                    server.EntMan.GetComponent<HardpointAnchorableOnlyComponent>(adsOnly).CompatibleSizes);
                Assert.That(scrap.GetValueOrDefault("Steel") > 0 && scrap.GetValueOrDefault("Plasteel") > 0, Is.True,
                    "A scrapped gun with no construction yields no metal.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>#1999: what a hull break credits for an unbuildable gun is its scrap metal at the console's share.</summary>
    [Test]
    public async Task ScrappedGunPaysOutTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var drydock = server.System<WGDrydockSystem>();
            var maps = server.System<SharedMapSystem>();
            var console = em.Spawn("WGComputerMobileDrydock", new MapCoordinates(-50, -50, map.MapId));
            var pay = em.GetComponent<WGDrydockMaterialPaymentComponent>(console);

            var ship = maps.CreateGridEntity(map.MapId).Owner;
            DrydockTest.SetFloor(pair, ship, 3);
            var gun = DrydockTest.SpawnAnchored(pair, ship, "WeaponTurretHarbringer", new Vector2i(1, 1));
            var size = em.GetComponent<HardpointAnchorableOnlyComponent>(gun).CompatibleSizes;

            var with = drydock.BreakPreview(ship, pay);
            em.DeleteEntity(gun);
            var without = drydock.BreakPreview(ship, pay);

            var scrap = WGDrydockSystem.ScrappedGunMaterials(size);
            Assert.Multiple(() =>
            {
                foreach (var material in new[] { "Steel", "Plasteel" })
                {
                    var share = pay.BreakYield.TryGetValue(material, out var own) ? own : pay.BreakDefaultYield;
                    var credited = with.GetValueOrDefault(material) - without.GetValueOrDefault(material);
                    Assert.That(credited, Is.EqualTo((int) (scrap[material] * share)), $"The scrapped gun credited the wrong {material}.");
                    Assert.That(credited, Is.GreaterThan(0), $"The scrapped gun credited no {material}.");
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>#1858: a piece split off a broken hull earlier, cargo and all, outlives the hull's deletion.</summary>
    [Test]
    public async Task SplitPiecesSurviveTheBreakTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        EntityUid released = default, releasedCargo = default, linked = default;

        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var drydock = server.System<WGDrydockSystem>();
            var maps = server.System<SharedMapSystem>();

            (EntityUid Hull, EntityUid Piece, EntityUid Cargo) Build(float x)
            {
                var hull = maps.CreateGridEntity(map.MapId).Owner;
                var piece = maps.CreateGridEntity(map.MapId).Owner;
                server.System<SharedTransformSystem>().SetLocalPosition(hull, new System.Numerics.Vector2(x, 0));
                server.System<SharedTransformSystem>().SetLocalPosition(piece, new System.Numerics.Vector2(x, 10));
                DrydockTest.SetFloor(pair, hull, 2);
                DrydockTest.SetFloor(pair, piece, 2);
                em.AddComponent<LinkedLifecycleGridParentComponent>(hull).LinkedEntities.Add(piece);
                em.AddComponent<LinkedLifecycleGridChildComponent>(piece).LinkedUid = hull;
                var cargo = em.SpawnAttachedTo("CrateGenericSteel", new EntityCoordinates(piece, 0.5f, 0.5f));
                return (hull, piece, cargo);
            }

            var broken = Build(0);
            var control = Build(100);
            released = broken.Piece;
            releasedCargo = broken.Cargo;
            linked = control.Piece;

            drydock.ReleaseLinkedPieces(broken.Hull);
            em.DeleteEntity(broken.Hull);
            em.DeleteEntity(control.Hull);
        });

        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            Assert.Multiple(() =>
            {
                Assert.That(em.Deleted(linked), Is.True, "Precondition: a linked piece wasn't deleted with its hull.");
                Assert.That(em.Deleted(released), Is.False, "A piece split off the broken hull was deleted with it.");
                Assert.That(em.Deleted(releasedCargo), Is.False, "The cargo on that piece was deleted with the hull.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>#1898: the Leviathan's guns heat it at 15% of their damage, and no other hull's fire heat changes.</summary>
    [Test]
    public async Task LeviathanFireHeatTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var factory = server.EntMan.ComponentFactory;
            var name = factory.GetComponentName<WGShipFireHeatComponent>();
            // On the vessel, so a purchase, an encounter and an admin or arena spawn all carry it.
            var leviathan = server.ProtoMan.Index<VesselPrototype>("Leviathan").AddComponents;
            Assert.That(leviathan.TryGetValue(name, out var entry), Is.True, "The Leviathan has no fire heat of its own.");
            Assert.That(((WGShipFireHeatComponent) entry!.Component).DamageShare, Is.EqualTo(0.15f).Within(0.001f));

            foreach (var vessel in server.ProtoMan.EnumeratePrototypes<VesselPrototype>())
            {
                if (vessel.ID != "Leviathan")
                    Assert.That(vessel.AddComponents.ContainsKey(name), Is.False, $"{vessel.ID} has the Leviathan's fire heat.");
            }

            foreach (var gameMap in server.ProtoMan.EnumeratePrototypes<GameMapPrototype>())
            {
                foreach (var station in gameMap.Stations.Values)
                {
                    Assert.That(station.gridComponents.ContainsKey(name), Is.False, $"{gameMap.ID} has the Leviathan's fire heat.");
                }
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>#1858: scrap derelicts are breakable; the bluespace loot events still mark their grids.</summary>
    [Test]
    public async Task ScrapDerelictsStayBreakableTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var factory = server.EntMan.ComponentFactory;
            var breakable = factory.GetComponentName<WGBreakableEventGridsComponent>();
            Assert.Multiple(() =>
            {
                Assert.That(server.ProtoMan.Index<EntityPrototype>("BluespaceSalvage").Components.ContainsKey(breakable), Is.True,
                    "Scrap derelicts are marked as event grids.");
                foreach (var id in new[] { "BluespaceCacheError", "BluespaceVaultError", "BluespaceSyndicateFTLInterception" })
                {
                    var proto = server.ProtoMan.Index<EntityPrototype>(id);
                    Assert.That(proto.Components.ContainsKey(factory.GetComponentName<BluespaceErrorRuleComponent>()), Is.True, id);
                    Assert.That(proto.Components.ContainsKey(breakable), Is.False, $"{id} grids became breakable.");
                }
            });
        });

        await pair.CleanReturnAsync();
    }
}
