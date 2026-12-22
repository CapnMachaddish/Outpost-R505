#nullable enable
using System.Numerics;
using Content.Server._WG.Bonfires;
using Content.Server._WG.Farming;
using Content.Shared._WG.Farming;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Bonfires;

/// <summary>Raw meat held over a lit fire comes back cooked, and a fire that is out cooks nothing.</summary>
[TestFixture]
[TestOf(typeof(WGCampfireCookingSystem))]
public sealed class CampfireCookingTest
{
    [Test]
    public async Task ALitFireCooksRawMeat()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid fire = default;
        EntityUid user = default;
        EntityUid raw = default;

        void HoldOver()
        {
            server.System<SharedInteractionSystem>().InteractUsing(user, raw, fire, new EntityCoordinates(map.Grid, new Vector2(0.5f, 0.5f)),
                checkCanInteract: false, checkCanUse: false);
        }

        await server.WaitAssertion(() =>
        {
            fire = entMan.SpawnAttachedTo("Bonfire", new EntityCoordinates(map.Grid, new Vector2(0.5f, 0.5f)));
            user = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid, new Vector2(0.5f, 0.5f)));
            raw = entMan.SpawnAttachedTo("FoodMeat", new EntityCoordinates(map.Grid, new Vector2(0.5f, 0.5f)));
            entMan.AddComponent<WGProduceQualityComponent>(raw).Quality = WGCropQuality.Gold;
            var cooking = server.System<WGCampfireCookingSystem>();
            Assert.That(cooking.CookedForm(raw)?.Id, Is.EqualTo("FoodMeatCooked"));
            Assert.That(cooking.CookedForm(entMan.SpawnAttachedTo("FoodMeatCooked", new EntityCoordinates(map.Grid, new Vector2(0.5f, 0.5f)))),
                Is.Null, "Cooked meat cooked again.");
            Assert.That(cooking.CookedForm(entMan.SpawnAttachedTo("WGMeatSaiga", new EntityCoordinates(map.Grid, new Vector2(0.5f, 0.5f))))?.Id,
                Is.EqualTo("WGFoodGameSteak"));

            // The test map has no air, and being hurt stops the cooking.
            server.System<SharedGodmodeSystem>().EnableGodmode(user);
            entMan.GetComponent<WGCampfireCookingComponent>(fire).CookTime = TimeSpan.FromSeconds(1);
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(user, raw, checkActionBlocker: false), Is.True);
            server.System<WGBonfireFuelSystem>().SetLit((fire, entMan.GetComponent<WGBonfireFuelComponent>(fire)), false);
            HoldOver();
        });

        await server.WaitRunTicks(pair.SecondsToTicks(2));
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(raw), Is.False, "A fire that is out cooked the meat.");
            server.System<WGBonfireFuelSystem>().SetLit((fire, entMan.GetComponent<WGBonfireFuelComponent>(fire)), true);
            HoldOver();
        });

        await server.WaitRunTicks(pair.SecondsToTicks(2));
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(raw), Is.True, "The raw meat is still there.");
            var held = server.System<SharedHandsSystem>().GetActiveItem(user);
            Assert.That(held, Is.Not.Null, "The cooked meat isn't in the cook's hand.");
            Assert.That(entMan.GetComponent<MetaDataComponent>(held!.Value).EntityPrototype?.ID, Is.EqualTo("FoodMeatCooked"));
            Assert.That(entMan.GetComponentOrNull<WGProduceQualityComponent>(held.Value)?.Quality, Is.EqualTo(WGCropQuality.Gold),
                "Gold meat cooked into a plain steak.");
        });

        await pair.CleanReturnAsync();
    }
}
