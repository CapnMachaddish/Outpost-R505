#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Moyo;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Power.EntitySystems;
using Content.Server.PowerCell;
using Content.Server.Temperature.Components;
using Content.Server.Temperature.Systems;
using Content.Shared._WG.EnergyShield;
using Content.Shared._WG.Gags;
using Content.Shared._WG.Moyo;
using Content.Shared.Atmos;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.VendingMachines;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Moyo;

/// <summary>
/// The Moyo's heat gear. In 50 C air (the Hot exped tier) a Moyo in the cold suit on a water vapour tank, under a
/// hardsuit or not, or inside a running cooling field, stays under the Hot alert for three minutes, half of them at a
/// run, where a Moyo in a jumpsuit overheats; 200 C air (Burning) overwhelms both. Only one suit's feed runs on a body.
/// The field won't form inside a sealed suit or beside an energy shield, runs on its cell and lights in its colour.
/// </summary>
[TestFixture]
[TestOf(typeof(WGMoyoCoolingFieldSystem))]
public sealed class MoyoHeatGearTest : WolfmedGameTest
{
    private const string ColdSuit = "WGClothingUniformMoyoColdSuit";
    private const string Field = "WGClothingNeckMoyoCoolingField";
    private const string AbyssSuit = "WGClothingOuterHardsuitAbyss";
    private const string WaterTank = "WaterVaporTankFilled";

    /// <summary>The Hot and Burning exped tiers (Procedural/salvage_mods.yml).</summary>
    private const float Hot = 323.15f;
    private const float Burning = 473.15f;

    private static readonly ProtoId<VendingMachineInventoryPrototype> ClothesMate = "ClothesMateInventory";

    public enum Kit
    {
        Jumpsuit,
        ColdSuit,
        ColdSuitUnderHardsuit,
        Field,
    }

    [TestCase(Kit.ColdSuit)]
    [TestCase(Kit.ColdSuitUnderHardsuit)]
    [TestCase(Kit.Field)]
    public async Task GearHoldsTheHotTierTest(Kit kit)
    {
        var (moyo, field) = await Dress(kit, Hot);
        var hottest = await Endure(moyo, 180, runFrom: 90);

        await Server.WaitAssertion(() =>
        {
            var alert = HotAlertLine(moyo);
            Assert.Multiple(() =>
            {
                Assert.That(hottest, Is.LessThan(alert), $"{kit}: the Moyo reached {hottest} K in 50 C air; the Hot alert shows at {alert} K.");
                Assert.That(Core(moyo), Is.LessThan(alert), $"{kit}: the Moyo's core reached {Core(moyo)} K.");
                Assert.That(Damage(moyo, "Heat"), Is.EqualTo(FixedPoint2.Zero), $"{kit}: the heat burned the Moyo.");
                if (field != null)
                    Assert.That(Server.System<ItemToggleSystem>().IsActivated(field.Value), "The field went out.");
            });
        });
    }

    /// <summary>The gap the gear closes: a Moyo in a jumpsuit passes its heat damage line in the same air.</summary>
    [Test]
    public async Task HotTierOverheatsAMoyoWithoutGearTest()
    {
        var (moyo, _) = await Dress(Kit.Jumpsuit, Hot);
        var hottest = await Endure(moyo, 90, runFrom: 90);
        await Server.WaitAssertion(() =>
        {
            var line = SEntMan.GetComponent<TemperatureComponent>(moyo).HeatDamageThreshold;
            Assert.That(hottest, Is.GreaterThan(line), $"A Moyo in a jumpsuit stayed at {hottest} K in 50 C air.");
        });
    }

    [TestCase(Kit.ColdSuit)]
    [TestCase(Kit.Field)]
    public async Task BurningAirOverwhelmsTheGearTest(Kit kit)
    {
        var (moyo, _) = await Dress(kit, Burning);
        var hottest = await Endure(moyo, 60, runFrom: 60);
        await Server.WaitAssertion(() =>
        {
            var line = SEntMan.GetComponent<TemperatureComponent>(moyo).HeatDamageThreshold;
            Assert.That(hottest, Is.GreaterThan(line), $"{kit} kept a Moyo at {hottest} K in 200 C air.");
        });
    }

    /// <summary>
    /// A cold suit under the abyssal hardsuit: the hardsuit's feed runs and the cold suit's stands down, so the tank
    /// waters the Moyo once; with the hardsuit off the cold suit takes over.
    /// </summary>
    [Test]
    public async Task OneFeedRunsOnABodyTest()
    {
        var (moyo, _) = await Dress(Kit.ColdSuit, null);
        var feeds = Server.System<WGMoyoWaterFeedSystem>();
        var inventory = Server.System<InventorySystem>();
        EntityUid hardsuit = default, coldSuit = default;
        await Server.WaitAssertion(() =>
        {
            hardsuit = SEntMan.SpawnAttachedTo(AbyssSuit, SEntMan.GetComponent<TransformComponent>(moyo).Coordinates);
            Assert.That(inventory.TryEquip(moyo, hardsuit, "outerClothing", force: true), "Could not put the hardsuit on.");
            Assert.That(inventory.TryGetSlotEntity(moyo, "jumpsuit", out var worn));
            coldSuit = worn!.Value;
        });

        var thirst = 0f;
        await Pair.RunSeconds(3);
        await Server.WaitPost(() =>
        {
            var comp = SEntMan.GetComponent<ThirstComponent>(moyo);
            Server.System<ThirstSystem>().SetThirst(moyo, comp, comp.ThirstThresholds[ThirstThreshold.Thirsty]);
            thirst = comp.CurrentThirst;
        });
        await Pair.RunSeconds(10);
        await Server.WaitAssertion(() =>
        {
            var gained = SEntMan.GetComponent<ThirstComponent>(moyo).CurrentThirst - thirst;
            Assert.Multiple(() =>
            {
                Assert.That(feeds.GetFeed(moyo)?.Owner, Is.EqualTo(hardsuit), "The cold suit's feed runs over the hardsuit's.");
                Assert.That(SEntMan.GetComponent<WGMoyoWaterFeedComponent>(hardsuit).Flowing, Is.True, "The hardsuit's water isn't flowing.");
                Assert.That(SEntMan.GetComponent<WGMoyoWaterFeedComponent>(coldSuit).Flowing, Is.False, "Both suits draw on the tank.");
                Assert.That(gained, Is.InRange(14f, 23f), $"Ten seconds gave {gained} thirst; one feed gives up to 2 a second.");
            });

            Assert.That(inventory.TryUnequip(moyo, "outerClothing", force: true), "Could not take the hardsuit off.");
        });

        await Pair.RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(feeds.GetFeed(moyo)?.Owner, Is.EqualTo(coldSuit), "The cold suit didn't take over.");
            Assert.That(SEntMan.GetComponent<WGMoyoWaterFeedComponent>(coldSuit).Flowing, Is.True, "The cold suit's water isn't flowing.");
        });
    }

    /// <summary>A flowing cold suit stops taking heat into its water the moment a hardsuit's feed goes on over it.</summary>
    [Test]
    public async Task OutrankedFeedTakesNoHeatTest()
    {
        var (moyo, _) = await Dress(Kit.ColdSuit, null);
        await Pair.RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            var inventory = Server.System<InventorySystem>();
            Assert.That(inventory.TryGetSlotEntity(moyo, "jumpsuit", out var worn));
            var feed = SEntMan.GetComponent<WGMoyoWaterFeedComponent>(worn!.Value);
            Assert.That(feed.Flowing && feed.Budget > 0f, "The cold suit's water isn't flowing.");

            var hardsuit = SEntMan.SpawnAttachedTo(AbyssSuit, SEntMan.GetComponent<TransformComponent>(moyo).Coordinates);
            Assert.That(inventory.TryEquip(moyo, hardsuit, "outerClothing", force: true), "Could not put the hardsuit on.");
            var budget = feed.Budget;
            Server.System<TemperatureSystem>().ChangeHeat(moyo, 500f);
            Assert.That(feed.Budget, Is.EqualTo(budget), "The cold suit took heat into its water under the hardsuit.");
        });
    }

    /// <summary>On a body without the Moyo's membrane the cold suit is only clothing.</summary>
    [Test]
    public async Task ColdSuitIsOnlyClothingOnAHumanTest()
    {
        var (human, _) = await Dress(Kit.ColdSuit, Hot, "MobHuman");
        await Pair.RunSeconds(3);
        await Server.WaitAssertion(() =>
            Assert.That(Server.System<WGMoyoWaterFeedSystem>().IsCooled(human), Is.False, "The cold suit cools a human."));
    }

    /// <summary>The field won't form inside a suit that holds pressure, and one running goes out when a hardsuit goes on.</summary>
    [Test]
    public async Task FieldRefusesASealedSuitTest()
    {
        var (moyo, field) = await Dress(Kit.Field, null);
        var inventory = Server.System<InventorySystem>();
        var toggle = Server.System<ItemToggleSystem>();
        await Server.WaitAssertion(() =>
        {
            var hardsuit = SEntMan.SpawnAttachedTo("ClothingOuterHardsuitBasic", SEntMan.GetComponent<TransformComponent>(moyo).Coordinates);
            Assert.That(inventory.TryEquip(moyo, hardsuit, "outerClothing", force: true), "Could not put the hardsuit on.");
        });

        await Pair.RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(toggle.IsActivated(field!.Value), Is.False, "The field runs inside a hardsuit.");
                Assert.That(SEntMan.HasComponent<WGMoyoCoolingFieldWearerComponent>(moyo), Is.False, "The Moyo is still in the field.");
                Assert.That(toggle.TryActivate(field.Value, moyo, predicted: false), Is.False, "The field formed inside a hardsuit.");
            });

            Assert.That(inventory.TryUnequip(moyo, "outerClothing", force: true), "Could not take the hardsuit off.");
            Assert.That(toggle.TryActivate(field!.Value, moyo, predicted: false), "The field won't form once the hardsuit is off.");
        });
    }

    /// <summary>A body runs a cooling field or an energy shield, not both: each way round, the field gives way.</summary>
    [Test]
    public async Task FieldGivesWayToAnEnergyShieldTest()
    {
        var (moyo, field) = await Dress(Kit.Field, null);
        var inventory = Server.System<InventorySystem>();
        var toggle = Server.System<ItemToggleSystem>();
        EntityUid shield = default;
        await Server.WaitAssertion(() =>
        {
            shield = SEntMan.SpawnAttachedTo("WGEnergyShieldCivilian", SEntMan.GetComponent<TransformComponent>(moyo).Coordinates);
            Assert.That(inventory.TryEquip(moyo, shield, "neck2", force: true), "Could not put the shield emitter on.");
            Assert.That(toggle.TryActivate(shield, moyo, predicted: false), "The shield won't start.");
        });

        await Pair.RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WGEnergyShieldWearerComponent>(moyo), "The shield isn't running.");
            Assert.That(toggle.IsActivated(field!.Value), Is.False, "The field runs beside an energy shield.");
            Assert.That(toggle.TryActivate(field.Value, moyo, predicted: false), Is.False, "The field formed beside an energy shield.");
            Assert.That(toggle.TryDeactivate(shield, moyo, predicted: false), "The shield won't stop.");
        });

        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
            Assert.That(toggle.TryActivate(field!.Value, moyo, predicted: false), "The field won't form once the shield is off."));
    }

    /// <summary>With two fields running, switching one off leaves the body in the other.</summary>
    [Test]
    public async Task SecondFieldOffLeavesTheFirstTest()
    {
        var (moyo, field) = await Dress(Kit.Field, null);
        var toggle = Server.System<ItemToggleSystem>();
        await Server.WaitAssertion(() =>
        {
            var second = SEntMan.SpawnAttachedTo(Field, SEntMan.GetComponent<TransformComponent>(moyo).Coordinates);
            Assert.That(Server.System<InventorySystem>().TryEquip(moyo, second, "neck2", force: true), "Could not put the second emitter on.");
            Assert.That(toggle.TryActivate(second, moyo, predicted: false), "The second field won't form.");
            Assert.That(toggle.TryDeactivate(second, moyo, predicted: false), "The second field won't stop.");
        });

        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(toggle.IsActivated(field!.Value), "The first field went out.");
            Assert.That(SEntMan.TryGetComponent<WGMoyoCoolingFieldWearerComponent>(moyo, out var around), "The Moyo left the field still running.");
            Assert.That(around!.Field, Is.EqualTo(field.Value), "The Moyo is in a field that is off.");
        });
    }

    /// <summary>The field draws its cell while it runs, goes out when the cell is flat, and won't start without one.</summary>
    [Test]
    public async Task FieldRunsOnItsCellTest()
    {
        var (_, field) = await Dress(Kit.Field, null);
        var cells = Server.System<PowerCellSystem>();
        var toggle = Server.System<ItemToggleSystem>();
        var charge = 0f;
        await Server.WaitAssertion(() =>
        {
            Assert.That(cells.TryGetBatteryFromSlot(field!.Value, out var battery), "The emitter has no cell.");
            charge = battery!.CurrentCharge;
        });

        await Pair.RunSeconds(10);
        await Server.WaitAssertion(() =>
        {
            Assert.That(cells.TryGetBatteryFromSlot(field!.Value, out var cell, out var battery));
            var used = charge - battery!.CurrentCharge;
            Assert.That(used, Is.InRange(3f, 7f), $"Ten seconds took {used} J from the cell; the field draws half a watt.");
            Server.System<BatterySystem>().SetCharge(cell!.Value, 0f, battery);
        });

        await Pair.RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(toggle.IsActivated(field!.Value), Is.False, "The field runs on a flat cell.");
            var slots = Server.System<ItemSlotsSystem>();
            Assert.That(slots.TryEject(field.Value, "cell_slot", null, out _, excludeUserAudio: true), "Could not take the cell out.");
            Assert.That(toggle.TryActivate(field.Value, null, predicted: false), Is.False, "The field formed without a cell.");
        });
    }

    /// <summary>The field's light takes its colour from the emitter's third colour, and goes out with it.</summary>
    [Test]
    public async Task FieldLightsInItsColourTest()
    {
        var (moyo, field) = await Dress(Kit.Field, null, activate: false);
        var toggle = Server.System<ItemToggleSystem>();
        var lights = Server.System<SharedPointLightSystem>();
        await Server.WaitAssertion(() =>
        {
            Server.System<SharedWGGagsSystem>().SetColors(field!.Value, new List<Color> { Color.Gray, Color.White, Color.Red });
            Assert.That(lights.TryGetLight(field.Value, out var light) && !light.Enabled, "The light is on before the field.");
            Assert.That(toggle.TryActivate(field.Value, moyo, predicted: false), "The field won't form.");
            Assert.That(lights.TryGetLight(field.Value, out light) && light.Enabled, "The field gives no light.");
            Assert.That(light!.Color, Is.EqualTo(Color.Red), "The light isn't the field's colour.");
            Assert.That(toggle.TryDeactivate(field.Value, moyo, predicted: false));
            Assert.That(light.Enabled, Is.False, "The light stays on without the field.");
        });
    }

    /// <summary>Held in a hand the emitter won't start: it has to be worn on the neck.</summary>
    [Test]
    public async Task FieldFormsOnlyOnTheNeckTest()
    {
        await Server.WaitIdleAsync();
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords);
            var field = SEntMan.SpawnAttachedTo(Field, map.GridCoords);
            Assert.That(Server.System<SharedHandsSystem>().TryPickupAnyHand(moyo, field), "Could not pick the emitter up.");
            Assert.That(Server.System<ItemToggleSystem>().TryActivate(field, moyo, predicted: false), Is.False, "The field formed in a hand.");
        });
    }

    /// <summary>The ClothesMate sells every piece, the loadout window offers it, and each has a name and description.</summary>
    [Test]
    public async Task GearIsOnSaleTest()
    {
        await Server.WaitAssertion(() =>
        {
            var prototypes = Server.ResolveDependency<IPrototypeManager>();
            var stock = prototypes.Index(ClothesMate).StartingInventory;
            var offered = prototypes.EnumeratePrototypes<LoadoutGroupPrototype>().SelectMany(g => g.Loadouts).ToHashSet();
            Assert.Multiple(() =>
            {
                foreach (var (id, loadout) in new[] { (ColdSuit, "WGLoadoutMoyoColdSuit"), (Field, "WGLoadoutMoyoCoolingField"), (WarmingFieldTest.Field, "WGLoadoutMoyoWarmingField") })
                {
                    var proto = prototypes.Index<EntityPrototype>(id);
                    Assert.That(proto.Name, Is.Not.Empty, $"{id} has no name.");
                    Assert.That(proto.Description, Is.Not.Empty, $"{id} has no description.");
                    Assert.That(stock.ContainsKey(id), $"The ClothesMate does not sell {id}.");
                    Assert.That(prototypes.Index<LoadoutPrototype>(loadout).Equipment.Values, Does.Contain(new EntProtoId(id)), $"{loadout} gives no {id}.");
                    Assert.That(offered, Does.Contain(new ProtoId<LoadoutPrototype>(loadout)), $"No loadout group offers {loadout}.");
                }
            });
        });
    }

    /// <summary>
    /// A Moyo (or another body) for the kit, at the Okay line of thirst, on a map of this air (station air if none).
    /// The cold suit comes with a breath mask and a water vapour tank on the back, on its internals; the field is
    /// worn on the neck and switched on.
    /// </summary>
    private async Task<(EntityUid Body, EntityUid? Field)> Dress(Kit kit, float? kelvin, string body = "WGMobMoyo",
        bool activate = true)
    {
        await Server.WaitIdleAsync();
        var map = await CreateTestMap();
        var inventory = Server.System<InventorySystem>();
        EntityUid mob = default;
        EntityUid? field = null;
        await Server.WaitAssertion(() =>
        {
            if (kelvin is { } temperature)
                Server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, Air(temperature));

            mob = SEntMan.SpawnAttachedTo(body, map.GridCoords);
            var thirst = SEntMan.GetComponent<ThirstComponent>(mob);
            Server.System<ThirstSystem>().SetThirst(mob, thirst, thirst.ThirstThresholds[ThirstThreshold.Okay]);

            void Wear(string id, string slot) =>
                Assert.That(inventory.TryEquip(mob, SEntMan.SpawnAttachedTo(id, map.GridCoords), slot, force: true), $"Could not put {id} on.");

            switch (kit)
            {
                case Kit.Jumpsuit:
                    Wear("ClothingUniformJumpsuitColorWhite", "jumpsuit");
                    break;
                case Kit.ColdSuit:
                case Kit.ColdSuitUnderHardsuit:
                    Wear(ColdSuit, "jumpsuit");
                    if (kit == Kit.ColdSuitUnderHardsuit)
                    {
                        Wear("ClothingOuterHardsuitBasic", "outerClothing");
                        Wear("ClothingHeadHelmetHardsuitBasic", "head");
                    }
                    else
                    {
                        Wear("ClothingMaskBreath", "mask");
                    }

                    Wear(WaterTank, "back");
                    Server.System<InternalsSystem>().ToggleInternals(mob, mob, true);
                    break;
                case Kit.Field:
                    field = SEntMan.SpawnAttachedTo(Field, map.GridCoords);
                    Assert.That(inventory.TryEquip(mob, field.Value, "neck", force: true), "Could not put the emitter on.");
                    break;
            }
        });
        await Pair.RunTicksSync(5);

        if (field != null && activate)
        {
            await Server.WaitAssertion(() =>
                Assert.That(Server.System<ItemToggleSystem>().TryActivate(field.Value, mob, predicted: false), "The field won't form."));
        }

        return (mob, field);
    }

    /// <summary>Runs this many seconds, at a run from the given second on; returns the hottest the skin got.</summary>
    private async Task<float> Endure(EntityUid moyo, int seconds, int runFrom)
    {
        var exertion = Server.System<WGMoyoExertionSystem>();
        var hottest = 0f;
        for (var i = 0; i < seconds; i++)
        {
            await Pair.RunSeconds(1);
            var second = i;
            await Server.WaitPost(() =>
            {
                if (second >= runFrom)
                    exertion.Exert((moyo, SEntMan.GetComponent<WGMoyoExertionComponent>(moyo)), 1f);
                hottest = MathF.Max(hottest, SEntMan.GetComponent<TemperatureComponent>(moyo).CurrentTemperature);
            });
        }

        return hottest;
    }

    /// <summary>Station air at this temperature, at the pressure it has at 50 C.</summary>
    private static GasMixture Air(float kelvin)
    {
        var air = new GasMixture(2500f) { Temperature = kelvin };
        air.SetMoles(Gas.Oxygen, 19.8f);
        air.SetMoles(Gas.Nitrogen, 74.5f);
        return air;
    }

    /// <summary>
    /// The skin temperature at which the Hot alert first shows: two thirds of the way from the body's normal
    /// temperature to its heat damage line (TemperatureSystem.ServerAlert).
    /// </summary>
    private float HotAlertLine(EntityUid body)
    {
        var normal = SEntMan.GetComponent<ThermalRegulatorComponent>(body).NormalBodyTemperature;
        var damage = SEntMan.GetComponent<TemperatureComponent>(body).HeatDamageThreshold;
        return damage - 0.66f * (damage - normal);
    }

    private float Core(EntityUid body) =>
        Server.System<WolfmedBodyTemperatureSystem>().GetCore(body) ?? SEntMan.GetComponent<TemperatureComponent>(body).CurrentTemperature;

    private FixedPoint2 Damage(EntityUid body, string type) =>
        SEntMan.GetComponent<DamageableComponent>(body).Damage.DamageDict.GetValueOrDefault(type);
}
