#nullable enable
using Content.IntegrationTests.Tests.Movement;
using Content.Shared.Slippery;
using Content.Shared.StepTrigger.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.LiveFixes;

/// <summary>Ending a contact during deletion must not knock down a terminating mob.</summary>
[TestOf(typeof(SlipperySystem))]
public sealed class WGSlipCleanupTest : MovementTest
{
    /// <summary>A real step-off contact ends as the mob is deleted.</summary>
    [Test]
    public async Task DeletingAMobOnASlipperyDiskDoesNotTriggerASlip()
    {
        EntityUid disk = default, mob = default;
        await Server.WaitPost(() =>
        {
            var at = SEntMan.GetCoordinates(TargetCoords);
            disk = SEntMan.SpawnAttachedTo("VinylDiskBanana", at);
            mob = SEntMan.SpawnAttachedTo("MobHuman", at);
        });
        await RunTicks(3);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<StepTriggerActiveComponent>(disk), Is.True, "The mob must be touching the disk.");
            SEntMan.DeleteEntity(mob);
            Assert.That(Server.System<SlippingTest.SlipTestSystem>().Slipped, Does.Not.Contain(mob));
        });
    }
}
