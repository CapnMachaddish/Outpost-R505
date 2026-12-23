#nullable enable
using System.Numerics;
using Content.Server._WG.RaceCanine.GoodCatch;
using Content.Server.Nutrition.EntitySystems;
using Content.Server.Speech.Components;
using Content.Shared.CombatMode;
using Content.Shared.Damage.Systems;
using Content.Shared.Inventory;
using Content.Shared.Standing;
using Content.Shared.Throwing;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.RaceCanine;

/// <summary>A Canine catches what is thrown at it only with the key pressed in time, and never a weapon or medicine.</summary>
[TestFixture]
[TestOf(typeof(WGGoodCatchSystem))]
public sealed class GoodCatchTest
{
    [TestCase("Paper", true, true)]
    [TestCase("Paper", false, false)]
    [TestCase("KitchenKnife", true, false)]
    public async Task CatchesInTime(string thing, bool press, bool caught)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await FarHowlTest.Airy(pair);
        var system = server.System<WGGoodCatchSystem>();

        EntityUid dog = default, thrower = default, item = default;
        await server.WaitPost(() =>
        {
            dog = entMan.Spawn("WGMobCanine", new MapCoordinates(new Vector2(20f, 20f), map.MapId));
            thrower = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(16.5f, 20f), map.MapId));
            item = entMan.Spawn(thing, new MapCoordinates(new Vector2(17f, 20f), map.MapId));
            server.System<SharedGodmodeSystem>().EnableGodmode(dog);
            server.System<SharedGodmodeSystem>().EnableGodmode(thrower);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            if (press)
                Assert.That(system.TrySnap((dog, entMan.GetComponent<WGGoodCatchComponent>(dog))), Is.True);

            server.System<ThrowingSystem>().TryThrow(item, new Vector2(3f, 0f), 10f, thrower);
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            var mouth = (dog, entMan.GetComponent<WGGoodCatchComponent>(dog));
            Assert.That(system.Held(mouth), Is.EqualTo(caught ? item : (EntityUid?) null));
            Assert.That(entMan.HasComponent<MumbleAccentComponent>(dog), Is.EqualTo(caught));
            if (!caught)
                return;

            Assert.That(entMan.HasComponent<ThrownItemComponent>(item), Is.False, "it still flies in the mouth");
            Assert.That(server.System<FoodSystem>().IsMouthBlocked(dog), Is.True);

            server.System<SharedTransformSystem>().SetCoordinates(dog, entMan.GetComponent<TransformComponent>(thrower).Coordinates);
            Assert.That(entMan.HasComponent<WGFetchComponent>(item), Is.True);
            Assert.That(system.TryDrop(mouth), Is.True);
            Assert.That(entMan.HasComponent<WGFetchComponent>(item), Is.False, "the thrower was not told it came back");
            Assert.That(entMan.HasComponent<MumbleAccentComponent>(dog), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HoldsSmallHarmlessThings()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var system = server.System<WGGoodCatchSystem>();

        await server.WaitAssertion(() =>
        {
            var dog = entMan.SpawnAttachedTo("WGMobCanine", map.GridCoords);
            var mouth = (dog, entMan.GetComponent<WGGoodCatchComponent>(dog));
            EntityUid Spawn(string id) => entMan.SpawnAttachedTo(id, map.GridCoords);

            Assert.Multiple(() =>
            {
                foreach (var refused in new[] { "GrenadeFlashBang", "Ointment", "Syringe", "CombatKnife", "MobMouse", "ClothingBackpack", "SpaceCash", "PassengerIDCard",
                             "PassengerPDA", "OrganHumanHeart" })
                {
                    Assert.That(system.CanHold(mouth, Spawn(refused)), Is.False, $"a mouth takes {refused}");
                }
            });

            // What is inside a thing counts too.
            var wrapped = Spawn("Paper");
            var containers = server.System<SharedContainerSystem>();
            Assert.That(system.CanHold(mouth, wrapped), Is.True);
            Assert.That(containers.Insert(Spawn("CombatKnife"), containers.EnsureContainer<Container>(wrapped, "canine-test")), Is.True);
            Assert.That(system.CanHold(mouth, wrapped), Is.False, "a mouth takes a hidden knife");

            var paper = Spawn("Paper");
            Assert.That(system.TryPickUp(mouth, paper), Is.True);
            Assert.That(system.TryPickUp(mouth, Spawn("Paper")), Is.False, "carried two things");
            server.System<StandingStateSystem>().Down(dog);
            Assert.That(system.Held(mouth), Is.Null, "kept hold of it lying down");
            server.System<StandingStateSystem>().Stand(dog, force: true);

            // The tennis ball is worn, so it can be seen and chewed.
            var ball = Spawn("WGTennisBall");
            Assert.That(system.TryPickUp(mouth, ball), Is.True);
            Assert.That(server.System<InventorySystem>().TryGetSlotEntity(dog, "mask", out var worn) && worn == ball, Is.True);
            Assert.That(system.TryDrop(mouth), Is.True);
            Assert.That(system.Held(mouth), Is.Null);

            // Put into anything, the Canine leaves it outside.
            Assert.That(system.TryPickUp(mouth, paper), Is.True);
            var crate = Spawn("MobHuman");
            var inside = containers.EnsureContainer<Container>(crate, "canine-test");
            Assert.That(containers.Insert(dog, inside), Is.True);
            Assert.That(system.Held(mouth), Is.Null, "took it along into a container");
            Assert.That(containers.IsEntityInContainer(paper), Is.False);
            Assert.That(containers.Remove(dog, inside), Is.True);

            Assert.That(system.TryPickUp(mouth, paper), Is.True);
            var shove = new DisarmedEvent(dog, crate, 0f);
            entMan.EventBus.RaiseLocalEvent(dog, ref shove);
            Assert.That(system.Held(mouth), Is.Null, "a shove did not get it out");
        });

        await pair.CleanReturnAsync();
    }
}
