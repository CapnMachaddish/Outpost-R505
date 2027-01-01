#nullable enable
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.RaceProtogen.Ramstick;
using Content.Server.Cargo.Systems;
using Content.Server.Nutrition.EntitySystems;
using Content.Shared._Goobstation.EatToGrow;
using Content.Shared._WG.RaceProtogen.Visor;
using Content.Shared.Damage;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Materials;
using Content.Shared.Research.Prototypes;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceProtogen;

/// <summary>A ramstick is for Protogens, does something harmless, and isn't worth printing for money.</summary>
[TestFixture]
[TestOf(typeof(WGRamstickSystem))]
public sealed class RamstickTest : WolfmedGameTest
{
    private static readonly string[] Sticks = { "WGRamstickShimmer", "WGRamstickHum", "WGRamstickSparks" };

    public override PoolSettings PoolSettings => PsDisconnected;

    [Test]
    public async Task OnlyAProtogenGetsItDown()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var protogen = SEntMan.SpawnAttachedTo("MobProtogen", map.GridCoords);
            var human = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var stick = SEntMan.SpawnAttachedTo("WGRamstickShimmer", map.GridCoords);
            var bread = SEntMan.SpawnAttachedTo("FoodBreadPlain", map.GridCoords);
            var food = SEntMan.System<FoodSystem>();
            Assert.That(food.IsDigestibleBy(protogen, stick), Is.True);
            Assert.That(food.IsDigestibleBy(protogen, bread), Is.True, "a Protogen lives on ramsticks alone.");
            Assert.That(food.IsDigestibleBy(human, stick), Is.False);

            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(human, stick), Is.True);
            SEntMan.System<SharedInteractionSystem>().UseInHandInteraction(human, stick);
            Assert.That(SEntMan.GetComponent<DamageableComponent>(human).TotalDamage.Float(), Is.EqualTo(2f).Within(0.5f), "no sore teeth.");
            Assert.That(SEntMan.EntityExists(stick), Is.True);
        });
    }

    [Test]
    public async Task ShowsATrickAndGivesHiccups()
    {
        var map = await CreateTestMap();
        Entity<WGRamstickEaterComponent> eater = default;

        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.SpawnAttachedTo("MobProtogen", map.GridCoords);
            eater = (uid, SEntMan.GetComponent<WGRamstickEaterComponent>(uid));
            Eat(map, eater);
            Eat(map, eater);
            Assert.That(eater.Comp!.HiccupsUntil, Is.EqualTo(TimeSpan.Zero), "hiccups after two.");
            Eat(map, eater);
            Assert.That(eater.Comp!.HiccupsUntil, Is.GreaterThan(TimeSpan.Zero), "no hiccups after three.");
        });

        await RunSeconds(1.5f);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<WGProtogenVisorComponent>(eater).Effect, Is.EqualTo(WGVisorEffect.Shimmer)));
    }

    [Test]
    public async Task IsNoWayToMakeMoney()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            foreach (var id in Sticks)
            {
                var recipe = SProtoMan.Index<LatheRecipePrototype>(id);
                Assert.That(recipe.MaterialDiscountScale, Is.Zero, "an upgraded lathe prints it cheaper.");
                var cost = 0.0;
                foreach (var (material, amount) in recipe.Materials)
                {
                    cost += SProtoMan.Index(material).Price * amount;
                }

                var stick = SEntMan.SpawnAttachedTo(id, map.GridCoords);
                Assert.That(SEntMan.System<PricingSystem>().GetPrice(stick), Is.LessThan(cost), id);
            }
        });
    }

    private void Eat(TestMapData map, EntityUid eater)
    {
        var bite = new AfterEatingEvent(SEntMan.SpawnAttachedTo("WGRamstickShimmer", map.GridCoords));
        SEntMan.EventBus.RaiseLocalEvent(eater, ref bite);
    }
}
