#nullable enable
using Content.IntegrationTests.Tests._WG.RaceOni;
using Content.Server.Carrying;
using Content.Server.Kitchen.EntitySystems;
using Content.Shared.Carrying;
using Content.Shared.Hands.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.CharacterSize;

/// <summary>A carrier whose patient is deleted has free hands and can carry someone else (reports 2800 and 2788).</summary>
[TestFixture]
[TestOf(typeof(CarryingSystem))]
public sealed class CarriedDeletedTest
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task CarrierIsFreed(bool spike)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var carrying = server.System<CarryingSystem>();
        var map = await OniTestFloor.Lay(pair);

        EntityUid carrier = default, first = default, second = default, hook = default;
        await server.WaitPost(() =>
        {
            carrier = OniTestFloor.Body(entities, "MobHuman", OniTestFloor.At(map, 0));
            first = OniTestFloor.Body(entities, "MobMonkey", OniTestFloor.At(map, 0));
            second = OniTestFloor.Body(entities, "MobMonkey", OniTestFloor.At(map, -1));
            hook = entities.SpawnAttachedTo("KitchenSpike", OniTestFloor.At(map, 1));
            server.System<MobStateSystem>().ChangeMobState(first, MobState.Dead);
            server.System<MobStateSystem>().ChangeMobState(second, MobState.Dead);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(carrying.TryCarry(carrier, first), "The first carry did not start.");
            Assert.That(entities.GetComponent<HandsComponent>(carrier).CountFreeHands(), Is.LessThan(2));

            if (spike)
                Assert.That(server.System<KitchenSpikeSystem>().TrySpike(hook, carrier, first), "The spike refused the monkey.");
            else
                entities.DeleteEntity(first);
        });
        await pair.RunSeconds(spike ? 15 : 1);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.EntityExists(first), Is.False, "The carried monkey still exists.");
            Assert.That(entities.HasComponent<CarryingComponent>(carrier), Is.False, "The carrier still counts as carrying.");
            Assert.That(entities.HasComponent<CarryingSlowdownComponent>(carrier), Is.False, "The carrier is still slowed.");
            Assert.That(entities.GetComponent<HandsComponent>(carrier).CountFreeHands(), Is.EqualTo(2));
            Assert.That(carrying.TryCarry(carrier, second), "The carrier can't carry anyone else.");
            carrying.DropCarried(carrier, second);
        });
        await pair.CleanReturnAsync();
    }
}
