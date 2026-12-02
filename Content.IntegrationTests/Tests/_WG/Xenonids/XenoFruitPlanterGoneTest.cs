#nullable enable
using Content.Shared._WG.Xenonids.Fruit;
using Content.Shared._WG.Xenonids.Fruit.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Xenonids;

/// <summary>A planter deleted before its fruit leaves them pointing at nothing, not at a dead entity.</summary>
[TestFixture]
[TestOf(typeof(SharedXenoFruitSystem))]
public sealed class XenoFruitPlanterGoneTest
{
    [Test]
    public async Task FruitForgetsADeletedPlanter()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var coords = new MapCoordinates(0, 0, map.MapId);
            var planter = entMan.SpawnEntity(null, coords);
            var planted = entMan.AddComponent<XenoFruitPlanterComponent>(planter);
            var uid = entMan.SpawnEntity("XenoFruitLesser", coords);
            var fruit = entMan.GetComponent<XenoFruitComponent>(uid);

            // Linked both ways, as planting does.
#pragma warning disable RA0002
            fruit.Planter = planter;
            planted.PlantedFruit.Add(uid);
#pragma warning restore RA0002

            entMan.DeleteEntity(planter);
            Assert.Multiple(() =>
            {
                Assert.That(entMan.EntityExists(uid), "The fruit went with its planter.");
                Assert.That(fruit.Planter, Is.Null, "The fruit still points at its deleted planter.");
            });
            entMan.DeleteEntity(uid);
        });

        await pair.CleanReturnAsync();
    }
}
