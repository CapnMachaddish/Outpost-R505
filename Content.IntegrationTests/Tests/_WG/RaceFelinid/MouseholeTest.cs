#nullable enable
using System.Numerics;
using Content.Server._WG.RaceFelinid.Mousehole;
using Content.Server.Abilities.Felinid;
using Content.Server.Cargo.Systems;
using Content.Server.Ghost.Roles.Components;
using Content.Shared.Cargo.Prototypes;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Kitchen.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Whitelist;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.RaceFelinid;

/// <summary>Something stirs after a wait, has to be grabbed in time, sells for nothing and is nobody's role.</summary>
[TestFixture]
[TestOf(typeof(WGMouseholeSystem))]
public sealed class MouseholeTest
{
    [Test]
    public async Task WaitGrabAndGive()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        var mousing = entMan.System<WGMouseholeSystem>();
        var hands = entMan.System<SharedHandsSystem>();
        var transform = entMan.System<SharedTransformSystem>();

        EntityUid cat = default, human = default;
        Entity<WGMouserComponent> mouser = default;
        Entity<WGMouseholeComponent> bin = default, vent = default;
        await server.WaitAssertion(() =>
        {
            FelinidTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid);
            cat = FelinidTestKit.PlaceBody(entMan, grid, "MobFelinid", 1, 2);
            human = FelinidTestKit.PlaceBody(entMan, grid, "MobHuman", 1, 3);
            bin = Hole("DisposalUnit", 2, 2);
            vent = Hole("GasVentPump", 1, 1);
            mouser = (cat, entMan.GetComponent<WGMouserComponent>(cat));
            Assert.That(mouser.Comp!.MinWait, Is.EqualTo(TimeSpan.FromSeconds(20)));
            Assert.That(mouser.Comp!.MaxWait, Is.EqualTo(TimeSpan.FromSeconds(60)));
            mouser.Comp!.MinWait = mouser.Comp!.MaxWait = TimeSpan.FromSeconds(1);

            Assert.That(mousing.TryWait(mouser, bin), Is.True);
            Assert.That(mousing.TryGrab(mouser), Is.False, "grabbed before anything stirred");
            Assert.That(entMan.HasComponent<WGMousingComponent>(cat), Is.False, "an early grab costs nothing");
            Assert.That(mousing.TryWait(mouser, bin), Is.True);
        });
        await pair.RunSeconds(3.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGMousingComponent>(cat), Is.False, "it waited to be grabbed for longer than two seconds");
            Assert.That(mousing.TryWait(mouser, bin), Is.True, "a miss emptied the hole");
            transform.SetCoordinates(cat, new EntityCoordinates(grid, new Vector2(1.9f, 1.9f)));
        });
        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGMousingComponent>(cat), Is.False, "it went on waiting on the move");
            transform.SetCoordinates(cat, new EntityCoordinates(grid, new Vector2(1.5f, 2.5f)));
            Assert.That(mousing.TryWait(mouser, bin), Is.True);
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(mousing.TryGrab(mouser), Is.True);
            var prey = mouser.Comp!.Last!.Value.Prey;
            Assert.That(hands.IsHolding(cat, prey), Is.True);
            Assert.That(entMan.HasComponent<GhostRoleComponent>(prey), Is.False);
            Assert.That(entMan.HasComponent<GhostTakeoverAvailableComponent>(prey), Is.False);
            Assert.That(entMan.HasComponent<FelinidFoodComponent>(prey), Is.True, "it can't be eaten");
            Assert.That(entMan.HasComponent<ButcherableComponent>(prey), Is.False, "it can be cut up for meat");
            Assert.That(entMan.HasComponent<ExtractableComponent>(prey), Is.False, "it can be ground up");
            Assert.That(entMan.System<PricingSystem>().GetPrice(prey), Is.Zero);
            var anything = new CargoBountyItemEntry { Whitelist = new EntityWhitelist { Components = ["MobState"] } };
            Assert.That(entMan.System<CargoSystem>().IsValidBountyEntry(prey, anything), Is.False, "it counts for a bounty");
            Assert.That(entMan.System<CargoSystem>().IsValidBountyEntry(human, anything), Is.True);
            entMan.System<MobStateSystem>().ChangeMobState(prey, MobState.Critical);
            Assert.That(mousing.TryWait(mouser, vent), Is.False, "a second catch while the first lives");

            var caught = (prey, entMan.GetComponent<WGFelinidCatchComponent>(prey));
            Assert.That(mousing.TryGive(caught, human), Is.True);
            Assert.That(hands.IsHolding(cat, prey), Is.False);
            Assert.That(hands.TryPickupAnyHand(cat, prey), Is.True);
            Assert.That(mousing.TryGive(caught, human), Is.False, "the same mouse was a present twice");

            entMan.DeleteEntity(prey);
            Assert.That(mousing.TryWait(mouser, vent), Is.False, "a second catch within ten minutes");

            // Another Felinid finds the hole empty, but not the next one.
            var friend = FelinidTestKit.PlaceBody(entMan, grid, "MobFelinid", 1, 2);
            var other = (friend, entMan.GetComponent<WGMouserComponent>(friend));
            Assert.That(mousing.TryWait(other, bin), Is.False, "the hole filled up at once");
            Assert.That(mousing.TryWait(other, vent), Is.True);
        });

        await pair.CleanReturnAsync();

        Entity<WGMouseholeComponent> Hole(string prototype, int x, int y)
        {
            var uid = FelinidTestKit.Place(entMan, grid, prototype, x, y);
            return (uid, entMan.GetComponent<WGMouseholeComponent>(uid));
        }
    }
}
