#nullable enable
using Content.Server._WG.Perch;
using Content.Server._WG.RaceFelinid.Perch;
using Content.Shared._WG.Perch;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.RaceFelinid;

/// <summary>A Felinid climbs up in two seconds, with both hands empty, and only onto what stands on the floor.</summary>
[TestFixture]
[TestOf(typeof(WGPerchClimberSystem))]
public sealed class PerchClimbTest
{
    [Test]
    public async Task ClimbsWithEmptyHands()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        var climbing = entMan.System<WGPerchClimberSystem>();
        var hands = entMan.System<SharedHandsSystem>();

        EntityUid cat = default, machine = default;
        await server.WaitAssertion(() =>
        {
            FelinidTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid);
            machine = FelinidTestKit.Place(entMan, grid, "VendingMachineCola", 2, 2);
            var far = FelinidTestKit.Place(entMan, grid, "LockerSteel", 4, 4);
            var wall = FelinidTestKit.Place(entMan, grid, "VendingMachineWallMedical", 1, 3);
            cat = FelinidTestKit.PlaceBody(entMan, grid, "MobFelinid", 1, 2);
            var climber = Climber();

            Assert.That(entMan.System<WGPerchSystem>().IsFurniture(wall), Is.False);
            Assert.That(climbing.TryClimb(climber, wall), Is.False, "climbed something that hangs on a wall");
            Assert.That(climbing.TryClimb(climber, far), Is.False, "climbed something out of reach");

            var mug = FelinidTestKit.Place(entMan, grid, "DrinkMug", 1, 2);
            Assert.That(hands.TryPickupAnyHand(cat, mug), Is.True);
            Assert.That(climbing.TryClimb(climber, machine), Is.False, "climbed with a mug in hand");
            Assert.That(hands.TryDrop(cat, mug), Is.True);
            Assert.That(climbing.TryClimb(climber, machine), Is.True);
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() => Assert.That(entMan.HasComponent<WGPerchedComponent>(cat), Is.False, "up there at once"));
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGPerchedComponent>(cat).Spot, Is.EqualTo(machine));
            Assert.That(climbing.TryClimb(Climber(), machine), Is.False, "climbed from a perch");
        });

        await pair.CleanReturnAsync();

        Entity<WGPerchClimberComponent> Climber() => (cat, entMan.GetComponent<WGPerchClimberComponent>(cat));
    }
}
