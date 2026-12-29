#nullable enable
using System.Linq;
using Content.Server.Power.Components;
using Content.Shared.Power.Generator;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Shipyard;

/// <summary>The Hornet's own generators carry its thrusters and idle shield, so its batteries don't run down.</summary>
[TestFixture]
public sealed class HornetPowerTest
{
    private static readonly ResPath Hornet = new("/SharedMaps/_Mono/Shuttles/CSec/hornet.yml");

    [Test]
    public async Task GeneratorsCarryTheShipAtRest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid ship = default;

        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<MapLoaderSystem>().TryLoadGrid(map.MapId, Hornet, out var grid), "The Hornet did not load.");
            ship = grid!.Value.Owner;
        });
        await pair.RunTicksSync(pair.SecondsToTicks(5f));

        await server.WaitAssertion(() =>
        {
            var supply = 0f;
            var generators = 0;
            var suppliers = entMan.EntityQueryEnumerator<FuelGeneratorComponent, PowerSupplierComponent, TransformComponent>();
            while (suppliers.MoveNext(out _, out var generator, out var supplier, out var xform))
            {
                if (xform.GridUid != ship)
                    continue;

                generators++;
                Assert.That(generator.On, "A generator is off.");
                Assert.That(generator.TargetPower, Is.LessThanOrEqualTo(generator.MaxTargetPower), "A generator is set past its limit.");
                supply += supplier.MaxSupply;
            }

            // Hardpoints name a load but have no cable receiver, so they never draw it.
            var receivers = entMan.EntityQuery<ApcPowerReceiverComponent, TransformComponent>()
                .Where(ent => ent.Item2.GridUid == ship && ent.Item1.Provider != null && ent.Item1.NeedsPower
                    && !ent.Item1.PowerDisabled)
                .Sum(ent => ent.Item1.Load);
            var consumers = entMan.EntityQuery<PowerConsumerComponent, TransformComponent>()
                .Where(ent => ent.Item2.GridUid == ship)
                .Sum(ent => ent.Item1.DrawRate);

            TestContext.Out.WriteLine($"{generators} generators, {supply} W; machines {receivers} W, consumers {consumers} W");
            Assert.That(generators, Is.EqualTo(2));
            Assert.That(supply, Is.GreaterThan(receivers + consumers), "The Hornet draws more at rest than its generators make.");
        });

        await pair.CleanReturnAsync();
    }
}
