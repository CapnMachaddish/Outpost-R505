#nullable enable
using System.Collections.Generic;
using System.Threading.Tasks;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Liquids;
using Content.Shared._WG.Liquids;
using Content.Shared.Atmos;
using Content.Shared.Buckle;
using Content.Shared.Chemistry.Components;
using Content.Shared.Gravity;
using Content.Shared.Inventory;
using Content.Shared.Maps;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Moyo;

/// <summary>
/// A Moyo swims fastest in near-freezing water, like anyone else around 22 to 26 C and slower in warm water, from the
/// water it is actually in. A sealed suit keeps it at 1, and a human in the same water is untouched.
/// </summary>
[TestFixture]
[TestOf(typeof(WGSwimThermalSystem))]
public sealed class MoyoSwimTest
{
    [Test]
    public void CurveJoinsPointsAndHoldsFlatPastTheEnds()
    {
        var curve = new Dictionary<float, float> { [22f] = 1f, [4f] = 1.3f, [12f] = 1.2f };
        Assert.Multiple(() =>
        {
            Assert.That(WGSwimThermal.Evaluate(curve, -10f), Is.EqualTo(1.3f).Within(0.0001f));
            Assert.That(WGSwimThermal.Evaluate(curve, 4f), Is.EqualTo(1.3f).Within(0.0001f));
            Assert.That(WGSwimThermal.Evaluate(curve, 8f), Is.EqualTo(1.25f).Within(0.0001f));
            Assert.That(WGSwimThermal.Evaluate(curve, 17f), Is.EqualTo(1.1f).Within(0.0001f));
            Assert.That(WGSwimThermal.Evaluate(curve, 40f), Is.EqualTo(1f).Within(0.0001f));
            Assert.That(WGSwimThermal.Evaluate(new Dictionary<float, float>(), 10f), Is.EqualTo(1f));
        });
    }

    [TestCase(4f, 1.3f, 0.5f)]
    [TestCase(12f, 1.2f, 0.65f)]
    [TestCase(24f, 1f, 1f)]
    [TestCase(35f, 0.775f, 1.375f)]
    public async Task PoolTemperatureSetsMoyoSwimming(float celsius, float speed, float effort)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var water = server.System<WGLiquidSystem>();
        var (moyo, _) = await Swimmers(pair, celsius);

        await server.WaitAssertion(() =>
        {
            Assert.That(water.Swimming(moyo), "The Moyo should be swimming in a full one-metre pool.");
            var thermal = em.GetComponent<WGSwimThermalComponent>(moyo);
            var mods = water.SwimmingModifiers(moyo);
            Assert.Multiple(() =>
            {
                Assert.That(thermal.CurrentSpeed, Is.EqualTo(speed).Within(0.01f));
                Assert.That(thermal.CurrentEffort, Is.EqualTo(effort).Within(0.01f));
                Assert.That(mods.Speed, Is.EqualTo(speed).Within(0.01f));
                Assert.That(mods.Effort, Is.EqualTo(effort).Within(0.01f));
            });
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HumansAreUntouchedAndASealedSuitKeepsTheWaterOff()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var water = server.System<WGLiquidSystem>();
        var thermal = server.System<WGSwimThermalSystem>();
        var inventory = server.System<InventorySystem>();
        var (moyo, human) = await Swimmers(pair, 4f);

        await server.WaitAssertion(() =>
        {
            Assert.That(water.Swimming(human), "The human should be swimming in a full one-metre pool.");
            Assert.That(em.HasComponent<WGSwimThermalComponent>(human), Is.False);
            Assert.That(water.SwimmingModifiers(human).Speed, Is.EqualTo(1f));
            Assert.That(water.SwimmingModifiers(moyo).Speed, Is.EqualTo(1.3f).Within(0.01f));

            Seal(em, inventory, moyo);
            thermal.Sample((moyo, em.GetComponent<WGSwimThermalComponent>(moyo)));
            Assert.That(water.SwimmingModifiers(moyo).Speed, Is.EqualTo(1f).Within(0.001f),
                "A sealed suit keeps the cold water off the body.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SealingASuitWhileStrappedInAChairDropsTheBonus()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var water = server.System<WGLiquidSystem>();
        var (moyo, _) = await Swimmers(pair, 4f);

        await server.WaitAssertion(() =>
        {
            var chair = em.SpawnAtPosition("Chair", em.GetComponent<TransformComponent>(moyo).Coordinates);
            Assert.That(server.System<SharedBuckleSystem>().TryBuckle(moyo, moyo, chair), "Could not buckle the Moyo.");
        });
        await server.WaitRunTicks(pair.SecondsToTicks(1.2f));
        await server.WaitAssertion(() =>
        {
            Assert.That(water.Swimming(moyo), "A chair on the pool floor leaves the Moyo in the water.");
            Assert.That(water.SwimmingModifiers(moyo).Speed, Is.EqualTo(1.3f).Within(0.01f));
            Seal(em, server.System<InventorySystem>(), moyo);
        });
        await server.WaitRunTicks(pair.SecondsToTicks(1.2f));
        await server.WaitAssertion(() => Assert.That(water.SwimmingModifiers(moyo).Speed, Is.EqualTo(1f).Within(0.001f)));
        await pair.CleanReturnAsync();
    }

    private static void Seal(IEntityManager em, InventorySystem inventory, EntityUid moyo)
    {
        var at = em.GetComponent<TransformComponent>(moyo).Coordinates;
        Assert.That(inventory.TryEquip(moyo, em.SpawnAtPosition("ClothingOuterHardsuitBasic", at), "outerClothing", force: true),
            "Could not put the suit on.");
        Assert.That(inventory.TryEquip(moyo, em.SpawnAtPosition("ClothingHeadHelmetHardsuitBasic", at), "head", force: true),
            "Could not put the helmet on.");
    }

    /// <summary>A full one-metre pool at the given temperature with a Moyo and a human in it, a few ticks after.</summary>
    private static async Task<(EntityUid Moyo, EntityUid Human)> Swimmers(TestPair pair, float celsius)
    {
        var server = pair.Server;
        var em = server.EntMan;
        var scene = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var pools = server.System<WGBasinSystem>();
        var grid = scene.Grid;
        EntityUid moyo = default, human = default;
        await server.WaitAssertion(() =>
        {
            maps.SetTile(grid, Vector2i.Zero, new Tile(tiles["WGBasin"].TileId));
            maps.SetTile(grid, Vector2i.Right, new Tile(tiles["WGBasin"].TileId));
            var gravity = em.EnsureComponent<GravityComponent>(grid);
            gravity.Enabled = gravity.Inherent = true;
            em.Dirty(grid, gravity);
            pools.TryPour(maps.GetTileRef(grid, grid.Comp, Vector2i.Zero),
                new Solution("Water", 2000) { Temperature = Atmospherics.T0C + celsius });
            moyo = em.SpawnAttachedTo("WGMobMoyo", maps.GridTileToLocal(grid, grid.Comp, Vector2i.Zero));
            human = em.SpawnAttachedTo("MobHuman", maps.GridTileToLocal(grid, grid.Comp, Vector2i.Right));
        });
        await server.WaitRunTicks(pair.SecondsToTicks(0.3f));
        return (moyo, human);
    }
}
