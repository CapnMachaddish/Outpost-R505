#nullable enable
using System.Numerics;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.Numob;
using Content.Server.NPC.HTN;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.NpcCrew;

public sealed partial class WGCrewTest
{
    /// <summary>
    /// A crewman whose posted ship is deleted looks for pressure gear where it stands, starts its search cooldown and
    /// goes on planning without an error.
    /// </summary>
    [Test]
    public async Task CrewPlansOnceItsShipIsDeleted()
    {
        var deck = await CreateDeck(new Vector2(6, 0), 7, gravity: true);
        var home = await CreateDeck(new Vector2(20, 0), 5, gravity: true);
        EntityUid crew = default;
        await Server.WaitPost(() =>
        {
            crew = Server.System<WGCrewSystem>().SpawnCrewman(WGCrewRoles.Deckhand,
                new EntityCoordinates(home, new Vector2(2.5f)), "lost")!.Value;
            // In vacuum without its kit, so it has every reason to look for gear.
            SEntMan.RemoveComponent<WGCrewVoidKitComponent>(crew);
            SEntMan.EnsureComponent<MobEvaGearComponent>(crew);
            Server.System<SharedTransformSystem>().SetCoordinates(crew, new EntityCoordinates(deck, new Vector2(3.5f)));
            SEntMan.DeleteEntity(home);
        });

        await Server.WaitAssertion(() =>
        {
            var post = SEntMan.GetComponent<WGCrewComponent>(crew).Post;
            Assert.That(post?.EntityId, Is.EqualTo(home), "Precondition: the post outlives the ship.");

            var gear = SEntMan.GetComponent<MobEvaGearComponent>(crew);
            var system = Server.System<MobEvaGearSystem>();
            gear.NextSearch = TimeSpan.Zero;
            var found = false;
            Assert.DoesNotThrow(() => system.ShouldDress((crew, gear)));
            Assert.DoesNotThrow(() => found = system.TryFind((crew, gear), out _));
            Assert.That(found || gear.NextSearch > Server.Timing.CurTime, Is.True,
                "A search that finds nothing must start its cooldown, or the crewman searches again on every plan.");
            gear.NextSearch = TimeSpan.Zero;
        });

        await RunTicks(90);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.HasComponent<HTNPlanFailedComponent>(crew), Is.False, "The crewman's planner threw."));
    }

    /// <summary>A crewman with a drink in each hand puts one away and draws its gun, rather than swing the can.</summary>
    [Test]
    public async Task CrewDrawsWithADrinkInEachHand()
    {
        var deck = await CreateDeck(new Vector2(6, 0), 5, gravity: true);
        await Server.WaitAssertion(() =>
        {
            var hands = Server.System<SharedHandsSystem>();
            var inventory = Server.System<MobInventorySystem>();
            var at = new EntityCoordinates(deck, new Vector2(2.5f));
            var crew = Server.System<WGCrewSystem>().SpawnCrewman(WGCrewRoles.Deckhand, at, "thirsty")!.Value;
            SEntMan.GetComponent<HTNComponent>(crew).Enabled = false;
            for (var i = 0; i < 2; i++)
            {
                var can = SEntMan.SpawnAtPosition("DrinkColaCan", at);
                Assert.That(hands.TryPickupAnyHand(crew, can, checkActionBlocker: false), Is.True);
            }

            Assert.That(hands.TryGetEmptyHand(crew, out _), Is.False, "Precondition: both hands are full.");
            Assert.That(inventory.CanDraw(crew), Is.True, "Two drinks must not hide the holstered gun.");
            Assert.That(inventory.TryDraw(crew), Is.True);
            Assert.That(hands.TryGetActiveItem(crew, out var held), Is.True);
            Assert.That(SEntMan.HasComponent<GunComponent>(held!.Value), Is.True, "It drew a can, not its gun.");
        });
    }
}
