#nullable enable
using System.Linq;
using Content.Server._WG.RaceRodentia.Cheeks;
using Content.Server.Nutrition.EntitySystems;
using Content.Server.Speech.Components;
using Content.Shared._WG.RaceRodentia.Cheeks;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.CombatMode;
using Content.Shared.FixedPoint;
using Content.Shared.Standing;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RaceRodentia;

/// <summary>Cheeks hold small harmless things, everyone can tell and find out, and nothing in them is lost with the body.</summary>
[TestFixture]
[TestOf(typeof(WGCheeksSystem))]
public sealed class CheeksTest
{
    [Test]
    public async Task HoldSmallHarmlessThings()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await RodentiaTestKit.Deck(pair);

        await server.WaitAssertion(() =>
        {
            var rat = Rat(entMan, map);
            var pouch = PouchOf(entMan, rat);
            Assert.Multiple(() =>
            {
                foreach (var refused in new[]
                         {
                             "CombatKnife", "GrenadeFlashBang", "PassengerIDCard", "PassengerPDA", "SpaceCash", "MobMouse", "Screwdriver", "Lighter",
                             "ClothingHeadsetGrey", "Syringe", "OrganHumanHeart", "ClothingBackpack",
                         })
                {
                    Assert.That(Stuff(entMan, pouch, RodentiaTestKit.Place(entMan, map, refused, 1, 1)), Is.False, $"cheeks take {refused}");
                }
            });

            // What is inside a thing counts too.
            var wrapped = RodentiaTestKit.Place(entMan, map, "Paper", 1, 1);
            var containers = entMan.System<SharedContainerSystem>();
            var knife = RodentiaTestKit.Place(entMan, map, "CombatKnife", 1, 1);
            Assert.That(containers.Insert(knife, containers.EnsureContainer<Container>(wrapped, "rodentia-test")), Is.True);
            Assert.That(Stuff(entMan, pouch, wrapped), Is.False, "cheeks take a hidden knife");

            Assert.That(Count(entMan, rat), Is.Zero);
            Assert.That(entMan.HasComponent<MumbleAccentComponent>(rat.Owner), Is.False);
            Assert.That(entMan.System<FoodSystem>().IsMouthBlocked(rat), Is.False);
            Fill(entMan, map, rat);
            Assert.That(entMan.HasComponent<MumbleAccentComponent>(rat.Owner), Is.True, "speaks clearly with full cheeks");
            Assert.That(entMan.System<FoodSystem>().IsMouthBlocked(rat), Is.True, "eats with full cheeks");

            Assert.That(entMan.System<WGCheeksSystem>().Spill(rat), Is.True);
            Assert.That(entMan.HasComponent<MumbleAccentComponent>(rat.Owner), Is.False);
            Assert.That(entMan.System<FoodSystem>().IsMouthBlocked(rat), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ComesOutWhenItShould()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await RodentiaTestKit.Deck(pair);

        await server.WaitAssertion(() =>
        {
            var containers = entMan.System<SharedContainerSystem>();
            var rat = Rat(entMan, map);

            Fill(entMan, map, rat);
            var light = new WolfmedBodyHitEvent(FixedPoint2.New(4));
            entMan.EventBus.RaiseLocalEvent(rat, ref light);
            Assert.That(Count(entMan, rat), Is.EqualTo(1), "a light hit was enough");
            var hard = new WolfmedBodyHitEvent(FixedPoint2.New(12));
            entMan.EventBus.RaiseLocalEvent(rat, ref hard);
            Assert.That(Count(entMan, rat), Is.Zero, "a hard hit was not enough");

            Fill(entMan, map, rat);
            var shove = new DisarmedEvent(rat, rat, 0f);
            entMan.EventBus.RaiseLocalEvent(rat, ref shove);
            Assert.That(Count(entMan, rat), Is.Zero, "a shove was not enough");

            Fill(entMan, map, rat);
            var standing = entMan.System<StandingStateSystem>();
            standing.Down(rat);
            Assert.That(Count(entMan, rat), Is.Zero, "kept it lying down");
            Assert.That(Stuff(entMan, PouchOf(entMan, rat), RodentiaTestKit.Place(entMan, map, "Paper", 1, 1)), Is.False, "stuffed its cheeks lying down");
            standing.Stand(rat, force: true);

            var kept = Fill(entMan, map, rat);
            var box = RodentiaTestKit.Place(entMan, map, "Table", 2, 2);
            var inside = containers.EnsureContainer<Container>(box, "rodentia-test");
            Assert.That(containers.Insert(rat.Owner, inside), Is.True);
            Assert.That(Count(entMan, rat), Is.Zero, "took it along into a container");
            Assert.That(containers.IsEntityInContainer(kept), Is.False);
            Assert.That(containers.Remove(rat.Owner, inside), Is.True);

            var left = Fill(entMan, map, rat);
            entMan.DeleteEntity(rat);
            Assert.That(entMan.EntityExists(left), Is.True, "it was deleted with the body");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ASearchFindsIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await RodentiaTestKit.Deck(pair);

        Entity<WGCheeksComponent> rat = default;
        EntityUid human = default;
        await server.WaitAssertion(() =>
        {
            rat = Rat(entMan, map);
            human = RodentiaTestKit.PlaceBody(entMan, map, "MobHuman", 2, 1);
            Fill(entMan, map, rat);
            var system = entMan.System<WGCheeksSystem>();
            Assert.That(system.StartSearch(rat, rat), Is.False, "searched itself");
            Assert.That(system.StartSearch(rat, human), Is.True);
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() => Assert.That(Count(entMan, rat), Is.EqualTo(1), "found at once"));
        await pair.RunSeconds(3);

        await server.WaitAssertion(() => Assert.That(Count(entMan, rat), Is.Zero, "a search missed it"));
        await pair.CleanReturnAsync();
    }

    private static Entity<WGCheeksComponent> Rat(IEntityManager entMan, TestMapData map)
    {
        var rat = RodentiaTestKit.PlaceBody(entMan, map, RodentiaTestKit.Rodentia, 1, 1);
        return (rat, entMan.GetComponent<WGCheeksComponent>(rat));
    }

    private static EntityUid PouchOf(IEntityManager entMan, Entity<WGCheeksComponent> rat)
    {
        return entMan.System<SharedContainerSystem>().GetContainer(rat, WGCheeksComponent.ContainerId).ContainedEntities.Single();
    }

    private static bool Stuff(IEntityManager entMan, EntityUid pouch, EntityUid item)
    {
        return entMan.System<SharedStorageSystem>().Insert(pouch, item, out _, playSound: false);
    }

    private static EntityUid Fill(IEntityManager entMan, TestMapData map, Entity<WGCheeksComponent> rat)
    {
        var paper = RodentiaTestKit.Place(entMan, map, "Paper", 1, 1);
        Assert.That(Stuff(entMan, PouchOf(entMan, rat), paper), Is.True, "Precondition: no paper in the cheeks.");
        return paper;
    }

    private static int Count(IEntityManager entMan, Entity<WGCheeksComponent> rat)
    {
        return entMan.System<WGCheeksSystem>().Contents(rat)?.ContainedEntities.Count ?? 0;
    }
}
