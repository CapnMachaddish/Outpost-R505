#nullable enable
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Numob;
using Content.Shared._WG.Vehicles.Hardpoint;
using Content.Shared._WG.Xenonids.Acid;
using Content.Shared.Containers.ItemSlots;
using Content.Server._WG.Xenonids.Hive;
using Content.Server._WG.Xenonids.Spoils;
using Content.Server._WG.Xenonids.Wild;
using Content.Server._WG.Vehicles.Npc;
using Content.Shared._WG.Xenonids;
using Content.Shared._WG.Xenonids.Evolution;
using Content.Shared._WG.Xenonids.Hive;
using Content.Shared._WG.Xenonids.Plasma;
using Content.Shared.Stunnable;
using Content.Shared._WG.Xenonids.Weeds;
using Robust.Shared.Maths;
using Robust.Shared.Map.Components;
using Robust.Shared.Map;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Xenonids;

[TestFixture]
public sealed class XenoAerumnaEncounterTest
{
    /// <summary>Deleting an entire map must not search its spatial index for replacement weed nodes.</summary>
    [Test]
    public async Task DeleteMapWithHiveWeeds()
    {
        await using var pair = await PoolManager.GetServerClient();
        var ent = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        var tiles = pair.Server.ResolveDependency<ITileDefinitionManager>();
        await pair.Server.WaitAssertion(() =>
        {
            var maps = ent.System<SharedMapSystem>();
            var floor = new Tile(tiles["FloorSteel"].TileId);
            maps.SetTile(map.Grid, map.Grid.Comp, Vector2i.Zero, floor);
            maps.SetTile(map.Grid, map.Grid.Comp, new Vector2i(1, 0), floor);
            var hive = ent.Spawn("CMXenoHive", MapCoordinates.Nullspace);
            var source = ent.SpawnAttachedTo("XenoWeedsSource", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            var patch = ent.SpawnAttachedTo("XenoWeeds", new EntityCoordinates(map.Grid, 1.5f, 0.5f));
            var hives = ent.System<SharedXenoHiveSystem>();
            hives.SetHive(source, hive);
            hives.SetHive(patch, hive);
            ent.System<SharedXenoWeedsSystem>().AssignSource(patch, source);
            Assert.That(ent.GetComponent<XenoWeedsComponent>(source).Spread, Does.Contain(patch));

            ent.DeleteEntity(map.MapUid);
            Assert.That(ent.Deleted(source), Is.True);
            Assert.That(ent.Deleted(patch), Is.True);
            ent.DeleteEntity(hive);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A replacement body stays outside the default hive until its Queen readmits it.</summary>
    [Test]
    public async Task BanishmentSurvivesDevolution()
    {
        await using var pair = await PoolManager.GetServerClient();
        var ent = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        await pair.Server.WaitAssertion(() =>
        {
            var queen = ent.SpawnAtPosition("CMXenoQueen", map.GridCoords);
            var warrior = ent.SpawnAtPosition("CMXenoWarrior", map.GridCoords);
            var authority = ent.System<WGHiveAuthoritySystem>();
            Assert.That(authority.SetBanished(queen, warrior, true));

            var old = ent.GetComponent<XenoDevolveComponent>(warrior);
            var replacement = ent.System<XenoEvolutionSystem>().Devolve((warrior, old), "CMXenoDefender");
            Assert.That(replacement, Is.Not.Null);
            var defender = replacement!.Value;
            var hive = ent.System<SharedXenoHiveSystem>();
            Assert.That(hive.HasHive(defender), Is.False);
            Assert.That(authority.SetBanished(queen, defender, false));
            Assert.That(hive.FromSameHive(queen, defender));
            Assert.That(ent.HasComponent<WGBanishedXenoComponent>(defender), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Wild Boilers spray close tanks and bombard distant ones using the regular caste actions.</summary>
    [TestCase(3, "ActionXenoSprayAcidBoiler")]
    [TestCase(8, "ActionXenoBombard")]
    public async Task WildBoilerTargetsArmour(int distance, string action)
    {
        await using var pair = await PoolManager.GetServerClient();
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid tank = default;
        await pair.Server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 20, 20, gravity: true);
            tank = em.SpawnAttachedTo("VehicleTank", NumobTestKit.Tile(map, 14, 8));
            em.EnsureComponent<WGOccupiedVehicleComponent>(tank);
            var guard = em.SpawnAttachedTo("WGXenoBoilerWild", NumobTestKit.Tile(map, 14 - distance, 8));
            var xeno = em.GetComponent<XenoComponent>(guard);
            Assert.That(WGXenoTacticsSystem.ChooseAbility(xeno.Role.Id, distance), Is.EqualTo(action));
            Assert.That(em.System<WGXenoTacticsSystem>().TryUseTactic((guard, xeno), tank));
        });
        await pair.RunSeconds(distance == 3 ? 2 : 7);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<WGMachineAcidComponent>(tank));
            if (distance == 3)
            {
                var wheel = em.System<ItemSlotsSystem>().GetItemOrNull(tank, "wheel-1")!.Value;
                var tread = em.GetComponent<HardpointIntegrityComponent>(wheel);
                Assert.That(tread.MaxIntegrity - tread.Integrity, Is.GreaterThanOrEqualTo(60));
            }
            else
                Assert.That(em.HasComponent<WGBombardExposureComponent>(tank));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A disabled guard cannot strike and a rejected spit can be retried after refilling plasma.</summary>
    [Test]
    public async Task WildTacticsRequireAnAcceptedAction()
    {
        await using var pair = await PoolManager.GetServerClient();
        var ent = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        await pair.Server.WaitAssertion(() =>
        {
            var tactics = ent.System<WGXenoTacticsSystem>();
            var victim = ent.SpawnAtPosition("MobHuman", map.GridCoords);
            var warrior = ent.SpawnAtPosition("WGXenoWarriorWild", map.GridCoords.Offset(System.Numerics.Vector2.UnitX));
            Assert.That(ent.System<SharedStunSystem>().TryStun(warrior, TimeSpan.FromSeconds(2), refresh: true));
            Assert.That(tactics.TryUseTactic((warrior, ent.GetComponent<XenoComponent>(warrior)), victim), Is.False);

            var spitter = ent.SpawnAtPosition("WGXenoSpitterWild", map.GridCoords.Offset(System.Numerics.Vector2.UnitX * 4));
            var xeno = ent.GetComponent<XenoComponent>(spitter);
            var plasma = ent.GetComponent<XenoPlasmaComponent>(spitter);
            var system = ent.System<XenoPlasmaSystem>();
            system.SetPlasma((spitter, plasma), 0);
            Assert.That(tactics.TryUseTactic((spitter, xeno), victim), Is.False);
            system.SetPlasma((spitter, plasma), plasma.MaxPlasma);
            Assert.That(tactics.TryUseTactic((spitter, xeno), victim), Is.True);

            var ready = ent.SpawnAtPosition("WGXenoWarriorWild", map.GridCoords.Offset(System.Numerics.Vector2.UnitY));
            Assert.That(tactics.TryUseTactic((ready, ent.GetComponent<XenoComponent>(ready)), victim), Is.True);

            var tank = ent.SpawnAtPosition("VehicleTank", map.GridCoords.Offset(System.Numerics.Vector2.UnitY * 6));
            var guard = ent.SpawnAtPosition("WGXenoSpitterWild", map.GridCoords.Offset(new System.Numerics.Vector2(4, 6)));
            var caster = ent.GetComponent<XenoComponent>(guard);
            Assert.That(tactics.TryUseTactic((guard, caster), tank), Is.False);
            ent.EnsureComponent<WGOccupiedVehicleComponent>(tank);
            Assert.That(tactics.TryUseTactic((guard, caster), tank), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Replacement weed nodes can reach diagonal patches and overlap from beyond two cluster ranges.</summary>
    [TestCase("HiveClusterXeno", 0, 8, 4, 4, true)]
    [TestCase("HiveCoreXeno", 9, 8, 4, 4, true)]
    [TestCase("HiveClusterXeno", 9, 8, 4, 4, false)]
    public async Task WeedAdoptionUsesGridTiles(string replacement, int x, int y, int px, int py, bool adopted)
    {
        await using var pair = await PoolManager.GetServerClient();
        var ent = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        await pair.Server.WaitAssertion(() =>
        {
            var maps = ent.System<SharedMapSystem>();
            for (var i = 0; i <= 9; i++)
            for (var j = 0; j <= 8; j++)
                maps.SetTile(map.Grid, map.Grid.Comp, new Vector2i(i, j), map.Tile.Tile);

            var queen = ent.SpawnAtPosition("CMXenoQueen", map.GridCoords);
            var hive = ent.System<SharedXenoHiveSystem>();
            var first = ent.SpawnAtPosition("HiveClusterXeno", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            var second = ent.SpawnAtPosition(replacement, new EntityCoordinates(map.Grid, x + 0.5f, y + 0.5f));
            var patch = ent.SpawnAtPosition("XenoHiveWeedsCluster", new EntityCoordinates(map.Grid, px + 0.5f, py + 0.5f));
            hive.SetSameHive(queen, first);
            hive.SetSameHive(queen, second);
            hive.SetSameHive(queen, patch);
            ent.System<SharedXenoWeedsSystem>().AssignSource(patch, first);
            ent.DeleteEntity(first);
            Assert.That(ent.GetComponent<XenoWeedsComponent>(patch).Source, Is.EqualTo(adopted ? second : (EntityUid?) null));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AuthorityWeedsAndSamples()
    {
        await using var pair = await PoolManager.GetServerClient();
        var ent = pair.Server.ResolveDependency<IEntityManager>();
        var map = await pair.CreateTestMap();
        var tiles = pair.Server.ResolveDependency<ITileDefinitionManager>();
        await pair.Server.WaitAssertion(() =>
        {
            var queen = ent.SpawnAttachedTo("CMXenoQueen", map.GridCoords);
            var boss = ent.SpawnAttachedTo("RMCXenoQueenBlood", map.GridCoords);
            var member = ent.SpawnAttachedTo("CMXenoRunner", map.GridCoords);
            var hive = ent.System<SharedXenoHiveSystem>();
            var authority = ent.System<WGHiveAuthoritySystem>();
            Assert.That(authority.SetBanished(boss, member, true), Is.False);
            Assert.That(authority.SetBanished(queen, member, true), Is.True);
            Assert.That(hive.HasHive(member), Is.False);
            Assert.That(authority.SetBanished(queen, member, false), Is.True);
            Assert.That(hive.FromSameHive(queen, member), Is.True);

            var floor = new Tile(tiles["FloorSteel"].TileId);
            var maps = ent.System<SharedMapSystem>();
            for (var x = 0; x < 3; x++)
            {
                for (var y = 0; y < 2; y++)
                    maps.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), floor);
            }

            var first = ent.SpawnAttachedTo("XenoWeedsSource", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            var second = ent.SpawnAttachedTo("XenoWeedsSource", new EntityCoordinates(map.Grid, 1.5f, 0.5f));
            var patch = ent.SpawnAttachedTo("XenoWeeds", new EntityCoordinates(map.Grid, 0.5f, 1.5f));
            hive.SetSameHive(queen, first);
            hive.SetSameHive(queen, second);
            hive.SetSameHive(queen, patch);
            ent.System<SharedXenoWeedsSystem>().AssignSource(patch, first);
            Assert.That(hive.FromSameHive(first, second), Is.True);
            Assert.That(ent.GetComponent<TransformComponent>(second).Anchored, Is.True);
            Assert.That(ent.GetComponent<XenoWeedsComponent>(second).IsSource, Is.True);
            ent.DeleteEntity(first);
            Assert.That(ent.GetComponent<XenoWeedsComponent>(patch).Source, Is.EqualTo(second));

            var foreign = ent.SpawnAttachedTo("XenoWeedsSource", new EntityCoordinates(map.Grid, 2.5f, 0.5f));
            var otherHive = ent.Spawn("CMXenoHive", MapCoordinates.Nullspace);
            hive.SetHive(foreign, otherHive);
            ent.DeleteEntity(second);
            Assert.That(ent.GetComponent<XenoWeedsComponent>(patch).Source, Is.Null);

            var blood = ent.SpawnAttachedTo("WGXenoBloodSample", map.GridCoords);
            var plasma = ent.SpawnAttachedTo("WGXenoPlasmaSample", map.GridCoords);
            Assert.That(ent.GetComponent<WGXenoHeartComponent>(blood).Points, Is.EqualTo(7500));
            Assert.That(ent.GetComponent<WGXenoHeartComponent>(plasma).Points, Is.EqualTo(15000));
            Assert.That(WGXenoTacticsSystem.ChooseAbility("CMXenoRunner", 4), Is.EqualTo("ActionXenoLeap"));
            Assert.That(WGXenoTacticsSystem.ChooseAbility("CMXenoSpitter", 1), Is.Null);
        });

        await pair.CleanReturnAsync();
    }
}
