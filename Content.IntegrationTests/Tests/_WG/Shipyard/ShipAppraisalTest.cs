#nullable enable
using System.Numerics;
using Content.Server.Cargo.Components;
using Content.Server.Cargo.Systems;
using Content.Server.Materials.Components;
using Content.Shared.Cargo.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Shipyard;

/// <summary>Report 3070: one thing aboard whose price wasn't a number made the whole ship worth nothing.</summary>
[TestFixture]
public sealed class ShipAppraisalTest
{
    private const string Priced = "WGAppraisalTestPriced";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  id: {Priced}
  components:
  - type: StaticPrice
    price: 100
";

    [Test]
    public async Task ABodylessMobAndABadPriceLeaveTheRestOfTheShip()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var maps = entMan.System<SharedMapSystem>();
        var pricing = entMan.System<PricingSystem>();

        await server.WaitAssertion(() =>
        {
            var grid = maps.CreateGridEntity(map.MapId);
            maps.SetTile(grid.Owner, grid.Comp, Vector2i.Zero, map.Tile.Tile);
            var coords = new EntityCoordinates(grid.Owner, new Vector2(0.5f, 0.5f));
            entMan.SpawnAttachedTo(Priced, coords);

            // A Remade has a Body with no parts.
            var remade = entMan.SpawnAttachedTo("WGRemadeSlasher", coords);
            var mobPrice = entMan.GetComponent<MobPriceComponent>(remade);
            Assert.That(entMan.System<MobStateSystem>().IsAlive(remade), Is.True, "Precondition: the Remade is alive.");
            Assert.That(entMan.HasComponent<LabGrownComponent>(remade), Is.False, "Precondition: it wasn't lab grown.");

            // A mob that wasn't lab grown fetches only LabGrownPenalty of its listed price, alive or dead.
            var withRemade = pricing.AppraiseGrid(grid.Owner);
            Assert.That(withRemade, Is.EqualTo(100 + mobPrice.Price * mobPrice.LabGrownPenalty).Within(0.01),
                "The Remade and the item should both count.");

            var bad = entMan.SpawnAttachedTo(Priced, coords);
            entMan.GetComponent<StaticPriceComponent>(bad).Price = double.NaN;

            // The bad price is logged as an error, which is right live but fails a test.
            var failureLevel = pair.ServerLogHandler.FailureLevel;
            pair.ServerLogHandler.FailureLevel = null;
            var withBadPrice = pricing.AppraiseGrid(grid.Owner);
            pair.ServerLogHandler.FailureLevel = failureLevel;

            Assert.That(withBadPrice, Is.EqualTo(withRemade), "A price that isn't a number should count as nothing.");

            entMan.System<MobStateSystem>().ChangeMobState(remade, MobState.Dead);
            Assert.That(pricing.GetPrice(remade, false),
                Is.EqualTo(mobPrice.Price * mobPrice.DeathPenalty * mobPrice.LabGrownPenalty).Within(0.01),
                "A dead Remade takes both penalties.");
            entMan.DeleteEntity(grid.Owner);
        });

        await pair.CleanReturnAsync();
    }
}
