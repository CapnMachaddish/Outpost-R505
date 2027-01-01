using System.Numerics;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.SuitTank;
using Content.Shared._WG.Wolfmed.CCVar;
using Content.Shared.Actions;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Atmos.EntitySystems;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Clothing.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.SuitTank;

/// <summary>
/// A tank in a worn suit's 2x2 storage feeds internals and lets go when the suit comes off.
/// </summary>
[TestOf(typeof(WGSuitTankStorageSystem))]
public sealed class WGSuitTankTest
{
    [Test]
    public async Task SuitStorageTankFeedsInternals()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        var inventory = entities.System<InventorySystem>();
        var storage = entities.System<SharedStorageSystem>();
        var internals = entities.System<SharedInternalsSystem>();

        EntityUid mob = default;
        EntityUid tank = default;

        await server.WaitAssertion(() =>
        {
            var coords = new EntityCoordinates(map.Grid, new Vector2(0.5f, 0.5f));
            mob = entities.SpawnAttachedTo("MobHuman", coords);
            var suit = entities.SpawnAttachedTo("ClothingOuterHardsuitEVA", coords);
            tank = entities.SpawnAttachedTo("OxygenTankFilled", coords);
            var mask = entities.SpawnAttachedTo("ClothingMaskBreath", coords);
            var jetpack = entities.SpawnAttachedTo("JetpackBlueFilled", coords);
            var crowbar = entities.SpawnAttachedTo("Crowbar", coords);
            var emergencyA = entities.SpawnAttachedTo("EmergencyOxygenTankFilled", coords);
            var emergencyB = entities.SpawnAttachedTo("EmergencyOxygenTankFilled", coords);

            Assert.That(entities.HasComponent<WGSuitTankStorageComponent>(suit));
            Assert.That(inventory.TryEquip(mob, mask, "mask", silent: true, force: true));
            Assert.That(inventory.TryEquip(mob, suit, "outerClothing", silent: true, force: true));

            Assert.That(storage.CanInsert(suit, jetpack, out _), Is.False, "Jetpacks don't go in the suit.");
            Assert.That(storage.CanInsert(suit, crowbar, out _), Is.False, "Only gas tanks go in the suit.");

            // 2x2 holds two small emergency tanks.
            Assert.That(storage.Insert(suit, emergencyA, out _, playSound: false));
            Assert.That(storage.Insert(suit, emergencyB, out _, playSound: false));
            Assert.That(storage.CanInsert(suit, tank, out _), Is.False, "The grid is full.");
            entities.DeleteEntity(emergencyA);
            entities.DeleteEntity(emergencyB);

            Assert.That(storage.Insert(suit, tank, out _, playSound: false));
            Assert.That(inventory.TryGetSlotEntity(mob, "suitstorage", out _), Is.False,
                "The tank leaves suit storage free.");

            Assert.That(internals.FindBestGasTank(mob)?.Owner, Is.EqualTo(tank));
            Assert.That(internals.ToggleInternals(mob, mob, force: true));
        });

        // Past the gas tank system's delayed parent check.
        await pair.RunTicksSync(60);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<InternalsComponent>(mob).GasTankEntity, Is.EqualTo(tank),
                "A tank in the worn suit stays connected.");
            Assert.That(internals.AreInternalsWorking(mob));

            Assert.That(inventory.TryUnequip(mob, "outerClothing", silent: true, force: true));
            Assert.That(entities.GetComponent<InternalsComponent>(mob).GasTankEntity, Is.Null,
                "Taking the suit off disconnects its tank.");
            Assert.That(internals.FindBestGasTank(mob), Is.Null);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// On magboots that hold gas, the magnet action leaves the air alone and the air action leaves the magnets alone.
    /// </summary>
    [Test]
    public async Task GasMagbootActionsStaySeparate()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var actions = entities.System<SharedActionsSystem>();
        var inventory = entities.System<InventorySystem>();
        var toggle = entities.System<ItemToggleSystem>();

        await server.WaitAssertion(() =>
        {
            var coords = new EntityCoordinates(map.Grid, new Vector2(0.5f, 0.5f));
            var mob = entities.SpawnAttachedTo("MobHuman", coords);
            var mask = entities.SpawnAttachedTo("ClothingMaskBreath", coords);
            var boots = entities.SpawnAttachedTo("ClothingShoesBootsMagSyndie", coords);
            Assert.That(inventory.TryEquip(mob, mask, "mask", silent: true, force: true));
            Assert.That(inventory.TryEquip(mob, boots, "shoes", silent: true, force: true));

            var breather = entities.GetComponent<InternalsComponent>(mob);

            Perform(entities.GetComponent<ToggleClothingComponent>(boots).ActionEntity);
            Assert.That(toggle.IsActivated(boots), Is.True, "The magnets stayed off.");
            Assert.That(breather.GasTankEntity, Is.Null, "The magnet action opened the air.");

            Perform(entities.GetComponent<GasTankComponent>(boots).ToggleActionEntity);
            Assert.That(breather.GasTankEntity, Is.EqualTo(boots), "The air stayed off.");
            Assert.That(toggle.IsActivated(boots), Is.True, "The air action switched the magnets.");

            void Perform(EntityUid? uid)
            {
                Assert.That(actions.TryGetActionData(uid, out var action));
                actions.PerformAction(mob, null, uid!.Value, action!, action!.BaseEvent, TimeSpan.Zero, false);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// With two tanks in the suit, internals start on the fuller one and move to the other when it runs out.
    /// </summary>
    [Test]
    public async Task SuitStorageSwitchesTanks()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        var inventory = entities.System<InventorySystem>();
        var storage = entities.System<SharedStorageSystem>();
        var internals = entities.System<SharedInternalsSystem>();

        EntityUid mob = default;
        EntityUid first = default;
        EntityUid second = default;

        await server.WaitAssertion(() =>
        {
            var coords = new EntityCoordinates(map.Grid, new Vector2(0.5f, 0.5f));
            mob = entities.SpawnAttachedTo("MobHuman", coords);
            var suit = entities.SpawnAttachedTo("ClothingOuterHardsuitEVA", coords);
            var mask = entities.SpawnAttachedTo("ClothingMaskBreath", coords);
            first = entities.SpawnAttachedTo("EmergencyOxygenTankFilled", coords);
            second = entities.SpawnAttachedTo("EmergencyOxygenTankFilled", coords);

            Assert.That(inventory.TryEquip(mob, mask, "mask", silent: true, force: true));
            Assert.That(inventory.TryEquip(mob, suit, "outerClothing", silent: true, force: true));
            Assert.That(storage.Insert(suit, first, out _, playSound: false));
            Assert.That(storage.Insert(suit, second, out _, playSound: false));

            // The second tank goes in fuller, so it should be picked over storage order.
            entities.GetComponent<GasTankComponent>(first).Air.Remove(0.01f);
            Assert.That(internals.FindBestGasTank(mob)?.Owner, Is.EqualTo(second));
            Assert.That(internals.ToggleInternals(mob, mob, force: true));

            entities.GetComponent<GasTankComponent>(second).Air.Clear();
        });

        await pair.RunTicksSync(90);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<InternalsComponent>(mob).GasTankEntity, Is.EqualTo(first),
                "Internals move to the other suit tank once the connected one runs out.");
            Assert.That(entities.GetComponent<GasTankComponent>(second).User, Is.Null);
            Assert.That(internals.AreInternalsWorking(mob));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A tank built into a hardsuit is half oxygen, and still gives its wearer a whole breath.</summary>
    [TestCase("ClothingOuterHardsuitEngineering")]
    [TestCase("ClothingOuterHardsuitEngineeringWhite")]
    public async Task BuiltInSuitTankKeepsTheWearerBreathing(string suitId)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var inventory = entities.System<InventorySystem>();
        var internals = entities.System<SharedInternalsSystem>();

        EntityUid mob = default;

        await server.WaitAssertion(() =>
        {
            // A body nobody is near would otherwise rest, and stop breathing altogether.
            server.CfgMan.SetCVar(WolfmedCVars.WellBodyRestSeconds, 0f);

            // Air round the body keeps the cold and the vacuum out of it; internals supply every breath anyway.
            var air = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
            air.AdjustMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
            air.AdjustMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);
            entities.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, air);

            var coords = new EntityCoordinates(map.Grid, new Vector2(0.5f, 0.5f));
            mob = entities.SpawnAttachedTo("MobHuman", coords);
            var suit = entities.SpawnAttachedTo(suitId, coords);
            var mask = entities.SpawnAttachedTo("ClothingMaskBreath", coords);

            Assert.That(inventory.TryEquip(mob, mask, "mask", silent: true, force: true));
            Assert.That(inventory.TryEquip(mob, suit, "outerClothing", silent: true, force: true));
            Assert.That(internals.FindBestGasTank(mob)?.Owner, Is.EqualTo(suit));
            Assert.That(internals.ToggleInternals(mob, mob, force: true));
        });

        await pair.RunSeconds(30);

        await server.WaitAssertion(() =>
        {
            var breather = entities.GetComponent<RespiratorComponent>(mob);
            Assert.Multiple(() =>
            {
                Assert.That(internals.AreInternalsWorking(mob));
                Assert.That(breather.SuffocationCycles, Is.Zero, "The suit tank starves its wearer of oxygen.");
                Assert.That(breather.Saturation, Is.GreaterThan(breather.SuffocationThreshold));
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Taking the mask off, dropping the tank or swapping tanks inside a tank's one-second delay lets it go on both
    /// sides, so it connects again.
    /// </summary>
    [Test]
    public async Task TankLetGoAtOnceConnectsAgain()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var inventory = entities.System<InventorySystem>();
        var internals = entities.System<SharedInternalsSystem>();
        var tanks = entities.System<SharedGasTankSystem>();
        var hands = entities.System<SharedHandsSystem>();

        EntityUid mob = default;
        EntityUid mask = default;
        EntityUid back = default;
        EntityUid held = default;

        await server.WaitAssertion(() =>
        {
            var coords = new EntityCoordinates(map.Grid, new Vector2(0.5f, 0.5f));
            mob = entities.SpawnAttachedTo("MobHuman", coords);
            mask = entities.SpawnAttachedTo("ClothingMaskBreath", coords);
            back = entities.SpawnAttachedTo("OxygenTankFilled", coords);
            held = entities.SpawnAttachedTo("EmergencyOxygenTankFilled", coords);

            Assert.That(inventory.TryEquip(mob, mask, "mask", silent: true, force: true));
            Assert.That(inventory.TryEquip(mob, back, "back", silent: true, force: true));
            Assert.That(internals.ToggleInternals(mob, mob, force: true));
            Assert.That(inventory.TryUnequip(mob, "mask", silent: true, force: true));
            Assert.That(entities.GetComponent<GasTankComponent>(back).IsConnected, Is.False,
                "The tank kept hold of a body with no mask.");
        });

        await pair.RunSeconds(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(inventory.TryEquip(mob, mask, "mask", silent: true, force: true));
            Assert.That(internals.ToggleInternals(mob, mob, force: true));
            Assert.That(internals.AreInternalsWorking(mob), "Internals didn't come back on.");

            // Straight on to a second tank, inside the first one's delay.
            Assert.That(hands.TryPickupAnyHand(mob, held, checkActionBlocker: false));
            Assert.That(tanks.ConnectToInternals((held, entities.GetComponent<GasTankComponent>(held)), mob));
            Assert.That(entities.GetComponent<GasTankComponent>(back).IsConnected, Is.False,
                "The first tank still claims the body.");

            // And dropped at once.
            Assert.That(hands.TryDrop(mob, held, checkActionBlocker: false));
        });

        // Past the gas tank system's delayed parent check.
        await pair.RunSeconds(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<GasTankComponent>(held).IsConnected, Is.False,
                "A dropped tank stayed connected.");
            Assert.That(entities.GetComponent<InternalsComponent>(mob).GasTankEntity, Is.Null);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Every MODsuit chestplate carries the same 2x2 tank storage as a hardsuit.</summary>
    [Test]
    public async Task EveryModsuitChestplateHasTankStorage()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var prototypes = server.ResolveDependency<IPrototypeManager>();
        var factory = server.ResolveDependency<IComponentFactory>();

        await server.WaitAssertion(() =>
        {
            foreach (var proto in prototypes.EnumeratePrototypes<EntityPrototype>())
            {
                if (proto.Abstract
                    || (!proto.ID.Contains("ModsuitChestplate", StringComparison.Ordinal)
                        && !proto.ID.Contains("ModsuitBody", StringComparison.Ordinal))
                    || !proto.TryComp<ModPartComponent>(out _, factory))
                {
                    continue;
                }

                Assert.That(proto.TryComp<WGSuitTankStorageComponent>(out _, factory), Is.True,
                    $"{proto.ID} should have a suit tank storage");
                Assert.That(proto.TryComp<StorageComponent>(out _, factory), Is.True,
                    $"{proto.ID} should have a suit tank storage grid");
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A tank in a worn MODsuit chestplate feeds internals like a hardsuit tank.</summary>
    [Test]
    public async Task ModsuitChestplateTankFeedsInternals()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        var inventory = entities.System<InventorySystem>();
        var storage = entities.System<SharedStorageSystem>();
        var internals = entities.System<SharedInternalsSystem>();

        EntityUid mob = default;
        EntityUid tank = default;

        await server.WaitAssertion(() =>
        {
            var coords = new EntityCoordinates(map.Grid, new Vector2(0.5f, 0.5f));
            mob = entities.SpawnAttachedTo("MobHuman", coords);
            var chestplate = entities.SpawnAttachedTo("ClothingModsuitChestplateStandard", coords);
            tank = entities.SpawnAttachedTo("OxygenTankFilled", coords);
            var mask = entities.SpawnAttachedTo("ClothingMaskBreath", coords);
            var crowbar = entities.SpawnAttachedTo("Crowbar", coords);

            Assert.That(inventory.TryEquip(mob, mask, "mask", silent: true, force: true));
            Assert.That(inventory.TryEquip(mob, chestplate, "outerClothing", silent: true, force: true));

            Assert.That(storage.CanInsert(chestplate, crowbar, out _), Is.False,
                "Only gas tanks go in the chestplate tank storage.");
            Assert.That(storage.Insert(chestplate, tank, out _, playSound: false));
            Assert.That(internals.FindBestGasTank(mob)?.Owner, Is.EqualTo(tank));
        });

        await pair.CleanReturnAsync();
    }
}
