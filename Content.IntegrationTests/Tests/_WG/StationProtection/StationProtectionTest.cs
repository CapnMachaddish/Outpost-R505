#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Drydock;
using Content.Server._WG.StationProtection;
using Content.Shared._Mono;
using Content.Shared._Mono.NoDeconstruct;
using Content.Shared._Mono.NoHack;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.StationProtection;

/// <summary>What a station protects is protected while it is on the station, and nothing but the station's own protection is taken away.</summary>
[TestFixture]
[TestOf(typeof(WGStationProtectionSystem))]
public sealed class StationProtectionTest
{
    private const string Machine = "Thruster";
    private const string Wall = "WallSolid";
    private const string Door = "Airlock";
    private const string Item = "Crowbar";

    private static readonly ProtoId<DamageTypePrototype> Structural = "Structural";

    /// <summary>A 9x9 station and a 5x5 ship apart from it, neither protected yet.</summary>
    private static async Task<(EntityUid Station, EntityUid Ship, EntityUid Map)> Build(TestPair pair)
    {
        var map = await pair.CreateTestMap();
        EntityUid station = default, ship = default;
        await pair.Server.WaitPost(() =>
        {
            station = DrydockTest.CreateShip(pair, map.MapId, new Vector2(300f, 300f));
            DrydockTest.SetFloor(pair, station, 9);
            ship = DrydockTest.CreateShip(pair, map.MapId, new Vector2(400f, 300f));
            DrydockTest.SetFloor(pair, ship, 5);
        });
        return (station, ship, map.MapUid);
    }

    private static void Protect(IEntityManager em, EntityUid station)
    {
        em.AddComponent<GridGodModeComponent>(station);
        em.AddComponent<GridRaiderComponent>(station);
        // The protection starts on map init, which a grid made in code doesn't get by itself.
        em.RunMapInit(station, em.GetComponent<MetaDataComponent>(station));
    }

    [Test]
    public async Task AMachineIsProtectedOnlyOnItsStation()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var xforms = server.System<SharedTransformSystem>();
        var (station, ship, _) = await Build(pair);
        EntityUid machine = default, door = default;

        await server.WaitPost(() =>
        {
            machine = DrydockTest.SpawnAnchored(pair, station, Machine, new Vector2i(1, 1));
            door = DrydockTest.SpawnAnchored(pair, station, Door, new Vector2i(5, 5));
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Protect(em, station);
            Assert.That(em.HasComponent<GodmodeComponent>(machine), "The station should protect its machine.");
            Assert.That(em.HasComponent<NoHackComponent>(door) && em.HasComponent<NoDeconstructComponent>(door), "The station should protect its door.");

            xforms.Unanchor(machine);
            Assert.That(em.HasComponent<GodmodeComponent>(machine), "Unbolting it shouldn't end that.");
            xforms.SetCoordinates(machine, new EntityCoordinates(station, new Vector2(3.5f, 3.5f)));
            xforms.AnchorEntity(machine);
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<TransformComponent>(machine).Anchored);
            Assert.That(em.HasComponent<GodmodeComponent>(machine), "A machine bolted down again on the station should still be protected.");

            foreach (var part in new[] { machine, door })
            {
                xforms.Unanchor(part);
                xforms.SetCoordinates(part, new EntityCoordinates(ship, new Vector2(2.5f, 2.5f)));
            }

            Assert.That(em.HasComponent<GodmodeComponent>(machine), Is.False, "Its protection shouldn't come along to a ship.");
            Assert.That(em.HasComponent<NoHackComponent>(door) || em.HasComponent<NoDeconstructComponent>(door), Is.False,
                "The door's protection shouldn't come along to a ship.");

            xforms.SetCoordinates(door, new EntityCoordinates(station, new Vector2(5.5f, 5.5f)));
            Assert.That(em.HasComponent<GodmodeComponent>(door), Is.False, "Bringing a part back shouldn't protect it again.");

            xforms.AnchorEntity(machine);
            server.System<DamageableSystem>().TryChangeDamage(machine,
                new DamageSpecifier(server.ProtoMan.Index(Structural), FixedPoint2.New(5000)), ignoreResistances: true);
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(machine), "The machine should be destroyed on the ship.");
            Assert.That(em.HasComponent<WGStationProtectedComponent>(door), Is.False, "The mark should go with the protection.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Protection also ends in space, in a crate that leaves, and on a piece cut from the station.</summary>
    [Test]
    public async Task ProtectionEndsWhereverAPartLeaves()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var xforms = server.System<SharedTransformSystem>();
        var maps = server.System<SharedMapSystem>();
        var (station, ship, map) = await Build(pair);
        EntityUid adrift = default, item = default, kept = default, cut = default;

        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(CVars.GridSplitting, true);
            adrift = DrydockTest.SpawnAnchored(pair, station, Machine, new Vector2i(1, 1));
            item = em.SpawnAttachedTo(Item, new EntityCoordinates(station, new Vector2(3.5f, 3.5f)));
            kept = DrydockTest.SpawnAnchored(pair, station, Wall, new Vector2i(1, 7));
            cut = DrydockTest.SpawnAnchored(pair, station, Wall, new Vector2i(8, 7));
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Protect(em, station);
            foreach (var part in new[] { adrift, item, kept, cut })
            {
                Assert.That(em.HasComponent<GodmodeComponent>(part), $"{em.ToPrettyString(part)} should start out protected.");
            }

            xforms.Unanchor(adrift);
            xforms.SetCoordinates(adrift, new EntityCoordinates(map, new Vector2(350f, 350f)));
            Assert.That(em.HasComponent<GodmodeComponent>(adrift), Is.False, "A machine in space shouldn't be protected.");

            var crate = em.SpawnAttachedTo("CrateGenericSteel", new EntityCoordinates(station, new Vector2(3.5f, 3.5f)));
            Assert.That(server.System<SharedEntityStorageSystem>().Insert(item, crate), "The crate should take the item.");
            Assert.That(em.HasComponent<GodmodeComponent>(item), "A crate on the station is still on the station.");
            xforms.SetCoordinates(crate, new EntityCoordinates(ship, new Vector2(2.5f, 2.5f)));
            Assert.That(em.HasComponent<GodmodeComponent>(item), Is.False, "An item in a crate that left shouldn't be protected.");

            var grid = em.GetComponent<MapGridComponent>(station);
            maps.SetTiles(station, grid, Enumerable.Range(0, 9).Select(y => (new Vector2i(6, y), Tile.Empty)).ToList());
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<TransformComponent>(kept).GridUid, Is.EqualTo(station));
            Assert.That(em.GetComponent<TransformComponent>(cut).GridUid, Is.Not.EqualTo(station), "The cut should split the station.");
            Assert.That(em.HasComponent<GodmodeComponent>(kept), "The station's own hull should stay protected.");
            Assert.That(em.HasComponent<GodmodeComponent>(cut), Is.False, "A wall on a piece cut from the station shouldn't be protected.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A station that loses its GridGodMode, as the Echo does when it decays, leaves nothing protected but what an admin protects.</summary>
    [Test]
    public async Task TakingTheStationsGodmodeFreesItsParts()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var godmode = server.System<SharedGodmodeSystem>();
        var (station, _, _) = await Build(pair);
        EntityUid wall = default, admins = default;

        await server.WaitPost(() =>
        {
            wall = DrydockTest.SpawnAnchored(pair, station, Wall, new Vector2i(1, 1));
            admins = DrydockTest.SpawnAnchored(pair, station, Wall, new Vector2i(5, 1));
            godmode.EnableGodmode(admins);
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Protect(em, station);
            Assert.That(em.HasComponent<GodmodeComponent>(wall), "The station should protect its wall.");

            em.RemoveComponent<GridGodModeComponent>(station);
            Assert.That(em.HasComponent<GodmodeComponent>(wall), Is.False, "The wall should lose the station's godmode.");
            Assert.That(em.HasComponent<GodmodeComponent>(admins), "The other wall should keep the godmode an admin gave it.");

            server.System<DamageableSystem>().TryChangeDamage(wall,
                new DamageSpecifier(server.ProtoMan.Index(Structural), FixedPoint2.New(20)), ignoreResistances: true);
            Assert.That(em.GetComponent<DamageableComponent>(wall).TotalDamage, Is.GreaterThan(FixedPoint2.Zero), "The wall should take damage.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Godmode from an admin stays, whether it was there before the station's or was put on in its place.</summary>
    [Test]
    public async Task GodmodeFromElsewhereStays()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var xforms = server.System<SharedTransformSystem>();
        var godmode = server.System<SharedGodmodeSystem>();
        var (station, ship, _) = await Build(pair);
        EntityUid before = default, since = default;

        await server.WaitPost(() =>
        {
            before = DrydockTest.SpawnAnchored(pair, station, Machine, new Vector2i(1, 1));
            since = DrydockTest.SpawnAnchored(pair, station, Machine, new Vector2i(5, 1));
            godmode.EnableGodmode(before);
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Protect(em, station);
            godmode.DisableGodmode(since);
            godmode.EnableGodmode(since);

            foreach (var part in new[] { before, since })
            {
                xforms.Unanchor(part);
                xforms.SetCoordinates(part, new EntityCoordinates(ship, new Vector2(2.5f, 2.5f)));
                Assert.That(em.HasComponent<GodmodeComponent>(part), $"{em.ToPrettyString(part)} should keep the godmode an admin gave it.");
            }
        });

        await pair.CleanReturnAsync();
    }
}
