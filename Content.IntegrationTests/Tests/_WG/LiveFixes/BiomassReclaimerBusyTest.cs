#nullable enable
using System.Linq;
using Content.IntegrationTests.Tests._WG.Numob;
using Content.Server.Medical.BiomassReclaimer;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Physics.Components;

namespace Content.IntegrationTests.Tests._WG.LiveFixes;

/// <summary>Two players feed one biomass reclaimer, and their do-afters end in the same tick.</summary>
[TestFixture]
[TestOf(typeof(BiomassReclaimerSystem))]
public sealed class BiomassReclaimerBusyTest
{
    private const string Crop = "FoodCarrot";

    [Test]
    public async Task SecondInsertionIsRefused()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid machine = default;
        var users = new EntityUid[2];
        var crops = new EntityUid[2];

        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 5, 3, gravity: true);
            machine = entMan.SpawnAttachedTo("BiomassReclaimer", NumobTestKit.Tile(map, 2, 1));
            entMan.System<SharedPowerReceiverSystem>().SetNeedsPower(machine, false);
            for (var i = 0; i < 2; i++)
            {
                var at = NumobTestKit.Tile(map, 1 + i * 2, 1);
                users[i] = entMan.SpawnAttachedTo("MobHuman", at);
                crops[i] = entMan.SpawnAttachedTo(Crop, at);
                Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(users[i], crops[i], checkActionBlocker: false), Is.True);
            }
        });
        await pair.RunTicksSync(15);

        var expected = 0f;
        await server.WaitAssertion(() =>
        {
            var reclaimer = entMan.GetComponent<BiomassReclaimerComponent>(machine);
            var mass = entMan.GetComponent<PhysicsComponent>(crops[0]).FixturesMass;
            Assert.That(mass, Is.GreaterThan(0f));
            reclaimer.BaseInsertionDelay = 0.3f / mass;
            // Long enough that it still runs when the checks below look at it.
            reclaimer.ProcessingTimePerUnitMass = 1f / mass;
            expected = mass * reclaimer.YieldPerUnitMass * reclaimer.ProduceYieldMultiplier;

            for (var i = 0; i < 2; i++)
            {
                var ev = new AfterInteractUsingEvent(users[i], crops[i], machine, entMan.GetComponent<TransformComponent>(machine).Coordinates, true);
                entMan.EventBus.RaiseLocalEvent(machine, ev);
                Assert.That(ev.Handled, Is.True, "Precondition: both players start putting something in.");
            }
        });

        // The second start used to throw out of this tick's update.
        for (var i = 0; i < 60 && crops.All(crop => entMan.EntityExists(crop)); i++)
        {
            await pair.RunTicksSync(1);
        }

        await server.WaitAssertion(() =>
        {
            foreach (var user in users)
            {
                Assert.That(entMan.GetComponent<DoAfterComponent>(user).DoAfters.Values.Single().Completed, Is.True,
                    "Precondition: both do-afters end in the same tick.");
            }

            Assert.That(entMan.HasComponent<ActiveBiomassReclaimerComponent>(machine), Is.True);
            Assert.That(crops.Count(crop => entMan.EntityExists(crop)), Is.EqualTo(1), "One goes in and the other one is kept.");
            var kept = entMan.EntityExists(crops[0]) ? 0 : 1;
            Assert.That(entMan.System<SharedHandsSystem>().IsHolding(users[kept], crops[kept]), Is.True, "The refused one left the player's hand.");
            Assert.That(entMan.GetComponent<BiomassReclaimerComponent>(machine).CurrentExpectedYield, Is.EqualTo(expected).Within(0.01f),
                "The machine counts more than the one it took.");
        });

        await pair.RunSeconds(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<ActiveBiomassReclaimerComponent>(machine), Is.False, "The machine never finished.");
            Assert.That(crops.Count(crop => entMan.EntityExists(crop)), Is.EqualTo(1));
        });

        await pair.CleanReturnAsync();
    }
}
