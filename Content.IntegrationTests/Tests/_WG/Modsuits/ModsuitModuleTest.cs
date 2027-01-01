using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.Modsuits;
using Content.Client.Overlays;
using Content.IntegrationTests.Tests._WG.EngineCompat;
using Content.Server._HL.Silicons.Synths.Battery;
using Content.Server.Cargo.Systems;
using Content.Server.Damage.Systems;
using Content.Server.Medical.Components;
using Content.Server.Weapons.Melee;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared._HL.Silicons.Synths.Battery;
using Content.Shared._WG.ArmorSpecialization;
using Content.Shared._WG.Modsuits;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Modsuits.Modules;
using Content.Shared._WG.Modsuits.Systems;
using Content.Shared._Mono.PersonalShield;
using Content.Shared.Actions;
using Content.Shared.Armor;
using Content.Shared.Atmos.Components;
using Content.Shared.Body.Components;
using Content.Shared.Clothing;
using Content.Shared.Clothing.Components;
using Content.Shared.CombatMode;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Emp;
using Content.Shared.Examine;
using Content.Shared.Explosion.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Players;
using Content.Shared.Power;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Research.Prototypes;
using Content.Shared.Slippery;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Tag;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Wires;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;

namespace Content.IntegrationTests.Tests._WG.Modsuits;

/// <summary>Checks a MODsuit deploys, seals, takes modules through the native module system, and stays within its slowdown cap.</summary>
[TestFixture]
public sealed class ModsuitModuleTest
{
    [Test]
    public async Task SuitDeploysSealsAndAcceptsModule()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var modSuit = entMan.System<ModSuitSystem>();
        var inventory = entMan.System<InventorySystem>();
        var wires = entMan.System<SharedWiresSystem>();
        var batteries = entMan.System<SharedBatterySystem>();
        EntityUid human = default;
        EntityUid suit = default;
        EntityUid module = default;
        EntityUid flashlight = default;
        EntityUid jetpack = default;

        await server.WaitAssertion(() =>
        {
            var maps = entMan.System<SharedMapSystem>();
            maps.CreateMap(out var mapId);
            var coords = new MapCoordinates(0, 0, mapId);

            human = entMan.Spawn("MobHuman", coords);
            suit = entMan.Spawn("ClothingModsuitStandardPowerCell", coords);
            module = entMan.Spawn("ModsuitModuleStorageCompact", coords);
            flashlight = entMan.Spawn("ModsuitModuleFlashlight", coords);
            jetpack = entMan.Spawn("ModsuitModuleJetpack", coords);

            Assert.That(inventory.TryEquip(human, suit, "back", silent: true, force: true));
        });

        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<ModSuitComponent>(suit), "the control unit should use the native module system");
            var comp = entMan.GetComponent<ModSuitComponent>(suit);
            Assert.That(comp.Parts, Has.Count.EqualTo(4), $"the prototype should name four parts, got {comp.Parts.Count}");
            Assert.That(comp.PartEntities, Has.Count.EqualTo(4), $"the suit should spawn its four parts, got {comp.PartEntities.Count}");
            var battery = modSuit.GetBattery((suit, comp));
            Assert.That(battery, Is.Not.Null, "the standard core should carry a power cell");
            Assert.That(modSuit.GetCharge(battery!.Value), Is.GreaterThan(0f), "the core cell should start charged");
            var core = modSuit.GetCore((suit, comp));
            Assert.That(core, Is.Not.Null);
            Assert.That(comp.ModulesContainer.ContainedEntities, Has.Count.EqualTo(3), "the power-cell suit should ship with its three basic modules");

            var panel = entMan.GetComponent<WiresPanelComponent>(suit);
            Assert.That(wires.TogglePanel(suit, panel, true, human));

            Assert.That(modSuit.TryInstallModule((suit, comp), module, human), Is.False,
                "a second storage module should be rejected as a duplicate");
            Assert.That(modSuit.TryInstallModule((suit, comp), flashlight, human), Is.False,
                "a second flashlight should be rejected as a duplicate");
            Assert.That(modSuit.TryInstallModule((suit, comp), jetpack, human), "a jetpack module should install");

            Assert.That(modSuit.GetComplexity((suit, comp)), Is.EqualTo(6));
            Assert.That(entMan.HasComponent<StorageComponent>(suit), Is.True,
                "the compact storage module should grant storage as soon as it is installed");
            Assert.That(wires.TogglePanel(suit, panel, false, human), "the panel should close before sealing");

            Assert.That(comp.Wearer, Is.EqualTo(human), "the suit should know its wearer");
            modSuit.ToggleAllParts((suit, comp), human);
            Assert.That(comp.DeployQueue, Is.Not.Empty, "deploying should queue the parts");
        });

        await server.WaitRunTicks(120);

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ModSuitComponent>(suit);
            Assert.That(modSuit.AllPartsDeployed((suit, comp)), "all four parts should be deployed");
            Assert.That(modSuit.TryToggleActivation((suit, comp), human));
        });

        await server.WaitRunTicks(360);

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ModSuitComponent>(suit);
            Assert.That(comp.State, Is.EqualTo(ModSuitState.Active), "the suit should finish sealing");
            Assert.That(modSuit.TryUseModule(jetpack, human), "the ion jetpack should switch on in weightless space");
            Assert.That(entMan.HasComponent<ActiveJetpackComponent>(jetpack), "the jetpack should be active");
            var jetpackComp = entMan.GetComponent<JetpackComponent>(jetpack);
            Assert.That(jetpackComp.JetpackUser, Is.EqualTo(human),
                "the jetpack should track its wearer so the client can draw particles");
            Assert.That(jetpackComp.Acceleration, Is.GreaterThan(1f), "the ion jetpack acceleration should match a normal jetpack");
            Assert.That(jetpackComp.WeightlessModifier, Is.GreaterThan(2f), "the ion jetpack should not move at half speed");
            var coreBattery = modSuit.GetBattery((suit, comp))!.Value;
            batteries.ChangeCharge(coreBattery.Owner, -100000f);

            EntityUid? installedFlashlight = null;
            foreach (var installed in comp.ModulesContainer.ContainedEntities)
            {
                if (entMan.GetComponent<MetaDataComponent>(installed).EntityPrototype?.ID == "ModsuitModuleFlashlight")
                {
                    installedFlashlight = installed;
                    break;
                }
            }

            Assert.That(installedFlashlight, Is.Not.Null);
            Assert.That(modSuit.TryUseModule(installedFlashlight!.Value, human), Is.False,
                "a powered module must not run on an empty core");
            foreach (var part in comp.PartEntities.Values)
            {
                Assert.That(entMan.GetComponent<ModPartComponent>(part).Sealed,
                    $"every deployed part should be sealed; part {entMan.ToPrettyString(part)} failed");
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StandardSuitShipsReadyToUse()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var modSuit = entMan.System<ModSuitSystem>();

        await server.WaitAssertion(() =>
        {
            var maps = entMan.System<SharedMapSystem>();
            maps.CreateMap(out var mapId);

            var suit = entMan.Spawn("ClothingModsuitStandardPowerCell", new MapCoordinates(0, 0, mapId));
            var comp = entMan.GetComponent<ModSuitComponent>(suit);

            var battery = modSuit.GetBattery((suit, comp));
            Assert.That(battery, Is.Not.Null, "the standard core should ship with a power cell");
            Assert.That(modSuit.GetCharge(battery!.Value), Is.GreaterThan(0f), "the shipped cell should be charged");
            Assert.That(comp.ModulesContainer.ContainedEntities, Has.Count.EqualTo(3),
                "the power-cell suit should ship with storage, welding and a flashlight");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CoreAndCellAreItemSlots()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var modSuit = entMan.System<ModSuitSystem>();
        var wires = entMan.System<SharedWiresSystem>();
        var itemSlots = entMan.System<ItemSlotsSystem>();

        EntityUid human = default;
        EntityUid suit = default;

        await server.WaitAssertion(() =>
        {
            var maps = entMan.System<SharedMapSystem>();
            maps.CreateMap(out var mapId);
            var coords = new MapCoordinates(0, 0, mapId);

            human = entMan.Spawn("MobHuman", coords);
            suit = entMan.Spawn("ClothingModsuitStandardPowerCell", coords);
            var comp = entMan.GetComponent<ModSuitComponent>(suit);
            var core = modSuit.GetCore((suit, comp));
            Assert.That(core, Is.Not.Null, "the standard suit should ship with a core");

            Assert.That(itemSlots.TryEject(suit, comp.CoreSlotId, human, out _), Is.False,
                "the sealed maintenance panel should block ejecting the core");
            Assert.That(modSuit.GetCore((suit, comp)), Is.Not.Null);

            var panel = entMan.GetComponent<WiresPanelComponent>(suit);
            Assert.That(wires.TogglePanel(suit, panel, true, human));
            Assert.That(itemSlots.TryEject(suit, comp.CoreSlotId, human, out var ejected), Is.True,
                "the core should eject with the panel open");
            Assert.That(ejected, Is.EqualTo(core));
            Assert.That(modSuit.GetCore((suit, comp)), Is.Null);

            Assert.That(itemSlots.TryEject(core.Value, "cell_slot", human, out var cell), Is.True,
                "the cell should come out of a loose core");
            Assert.That(cell, Is.Not.Null);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CoreRejectsMediumAndHighPowerCages()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var itemSlots = entMan.System<ItemSlotsSystem>();

        await server.WaitAssertion(() =>
        {
            var maps = entMan.System<SharedMapSystem>();
            maps.CreateMap(out var mapId);
            var coords = new MapCoordinates(0, 0, mapId);

            var core = entMan.Spawn("ModsuitCoreStandard", coords);
            var small = entMan.Spawn("PowerCageSmall", coords);
            Assert.That(itemSlots.TryInsert(core, "cell_slot", small, null), Is.True,
                "a small power cage should fit a MODsuit core");
            Assert.That(itemSlots.TryEject(core, "cell_slot", null, out _), Is.True);

            var medium = entMan.Spawn("PowerCageMedium", coords);
            Assert.That(itemSlots.TryInsert(core, "cell_slot", medium, null), Is.False,
                "a medium power cage gives a MODsuit core too much energy");

            var high = entMan.Spawn("PowerCageHigh", coords);
            Assert.That(itemSlots.TryInsert(core, "cell_slot", high, null), Is.False,
                "a high power cage gives a MODsuit core too much energy");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RemovingStorageModuleDropsContentsAndRemovesStorage()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var modSuit = entMan.System<ModSuitSystem>();
        var storage = entMan.System<SharedStorageSystem>();
        var wires = entMan.System<SharedWiresSystem>();

        EntityUid human = default;
        EntityUid suit = default;
        EntityUid module = default;
        var items = new List<EntityUid>();

        await server.WaitAssertion(() =>
        {
            var maps = entMan.System<SharedMapSystem>();
            maps.CreateMap(out var mapId);
            var coords = new MapCoordinates(0, 0, mapId);

            human = entMan.Spawn("MobHuman", coords);
            suit = entMan.Spawn("ClothingModsuitStandardPowerCell", coords);

            var suitComp = entMan.GetComponent<ModSuitComponent>(suit);
            var panel = entMan.GetComponent<WiresPanelComponent>(suit);
            Assert.That(wires.TogglePanel(suit, panel, true, human));

            module = suitComp.ModulesContainer.ContainedEntities.First(m =>
                entMan.GetComponent<MetaDataComponent>(m).EntityPrototype?.ID == "ModsuitModuleStorageCompact");
            Assert.That(entMan.TryGetComponent<StorageComponent>(suit, out var suitStorage), Is.True);

            foreach (var proto in new[] { "Wrench", "Screwdriver" })
            {
                var item = entMan.Spawn(proto, coords);
                items.Add(item);
                Assert.That(storage.Insert(suit, item, out _, user: human, storageComp: suitStorage, playSound: false),
                    Is.True, $"{proto} should fit in the suit storage");
            }

            Assert.That(modSuit.TryRemoveModule((suit, suitComp), module, human), Is.True,
                "the storage module should be removable with the panel open");
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<StorageComponent>(suit), Is.False,
                "removing the storage module should remove the suit's storage");

            foreach (var item in items)
            {
                Assert.That(entMan.EntityExists(item), Is.True, "the stored item should still exist");
                Assert.That(entMan.GetComponent<TransformComponent>(item).ParentUid,
                    Is.Not.EqualTo(suit), "the stored item should be dropped out of the suit");
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EveryModSuitNamesItsParts()
    {
        await using var pair = await PoolManager.GetServerClient();
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var prototypes = client.ResolveDependency<IPrototypeManager>();
            var factory = client.ResolveDependency<IComponentFactory>();

            foreach (var proto in prototypes.EnumeratePrototypes<EntityPrototype>())
            {
                if (proto.Abstract || !proto.TryComp<ModSuitComponent>(out var suit, factory))
                    continue;

                Assert.That(suit.Parts, Has.Count.EqualTo(4),
                    $"{proto.ID} should name four suit parts");

                foreach (var (slot, partId) in suit.Parts)
                {
                    Assert.That(prototypes.TryIndex<EntityPrototype>(partId, out var part), Is.True,
                        $"{proto.ID} names missing part {partId} for {slot}");
                    Assert.That(part!.TryComp<ModSuitSealedVisualsComponent>(out var visuals, factory), Is.True,
                        $"{partId} has no ModSuitSealedVisuals component for its deployed state");
                    Assert.That(visuals!.ClothingVisuals.ContainsKey(slot), Is.True,
                        $"{partId} has no sealed visual for the {slot} slot");
                }
            }
        });

        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var modSuit = entMan.System<ModSuitSystem>();
            var maps = entMan.System<SharedMapSystem>();
            maps.CreateMap(out var mapId);
            var coords = new MapCoordinates(0, 0, mapId);

            foreach (var id in new[]
                     {
                         "ClothingModsuitUSSPVaryagPowerCell",
                         "ClothingModsuitVoltaPowerCell",
                         "ADTClothingModsuitBackClownPowerCell",
                     })
            {
                var suit = entMan.Spawn(id, coords);
                var comp = entMan.GetComponent<ModSuitComponent>(suit);

                Assert.That(comp.Parts, Has.Count.EqualTo(4), $"{id} should name four suit parts");
                Assert.That(comp.PartEntities, Has.Count.EqualTo(4), $"{id} should spawn its four suit parts");

                var core = modSuit.GetCore((suit, comp));
                Assert.That(core, Is.Not.Null, $"{id} should ship with a core");
                Assert.That(entMan.HasComponent<ModCoreComponent>(core!.Value), Is.True,
                    $"{id} should use a MOD core");
                Assert.That(modSuit.GetBattery((suit, comp)), Is.Not.Null, $"{id} should ship with a charged cell");
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The Monolith control units and parts only name sprite states that exist in their RSIs.</summary>
    [Test]
    public async Task MonoModSuitPartsHaveAllSpriteStates()
    {
        await using var pair = await PoolManager.GetServerClient();
        var client = pair.Client;
        var prototypes = client.ResolveDependency<IPrototypeManager>();
        var factory = client.ResolveDependency<IComponentFactory>();
        var cache = client.ResolveDependency<IResourceCache>();

        await client.WaitAssertion(() =>
        {
            var missing = new List<string>();

            foreach (var id in new[]
                     {
                         "ClothingModsuitUSSPVaryag",
                         "ClothingModsuitUSSPZastavnik",
                         "ClothingModsuitRogue",
                         "ClothingModsuitVolta",
                         "ClothingModsuitMercenary",
                         "ClothingModsuitHelmetUSSPVaryag",
                         "ClothingModsuitHelmetUSSPZastavnik",
                         "ClothingModsuitHelmetRogue",
                         "ClothingModsuitHelmetVolta",
                         "ClothingModsuitHelmetMercenary",
                         "ClothingModsuitChestplateUSSPVaryag",
                         "ClothingModsuitChestplateUSSPZastavnik",
                         "ClothingModsuitChestplateRogue",
                         "ClothingModsuitChestplateVolta",
                         "ClothingModsuitChestplateMercenary",
                         "ClothingModsuitGauntletsUSSPVaryag",
                         "ClothingModsuitGauntletsUSSPZastavnik",
                         "ClothingModsuitGauntletsRogue",
                         "ClothingModsuitGauntletsVolta",
                         "ClothingModsuitGauntletsMercenary",
                         "ClothingModsuitBootsUSSPVaryag",
                         "ClothingModsuitBootsUSSPZastavnik",
                         "ClothingModsuitBootsRogue",
                         "ClothingModsuitBootsVolta",
                         "ClothingModsuitBootsMercenary",
                     })
            {
                var proto = prototypes.Index<EntityPrototype>(id);
                Assert.That(proto.TryComp<SpriteComponent>(out _, factory), Is.True,
                    $"{proto.ID} has no sprite");
                var rsi = WGPrototypeRsi.BaseRsi(prototypes, cache, proto);
                Assert.That(rsi, Is.Not.Null, $"{proto.ID} has no RSI");

                if (proto.TryComp<ModSuitSealedVisualsComponent>(out var sealedVisuals, factory))
                {
                    foreach (var layer in sealedVisuals!.ClothingVisuals.Values.SelectMany(l => l))
                    {
                        if (layer.RsiPath != null || layer.State is not { } state)
                            continue;

                        if (!rsi!.TryGetState(state, out _))
                            missing.Add($"{proto.ID} names missing sealed sprite state {state} in {rsi.Path}");
                    }
                }

                if (proto.TryComp<ClothingComponent>(out var clothing, factory))
                {
                    foreach (var layer in clothing!.ClothingVisuals.Values.SelectMany(l => l))
                    {
                        if (layer.RsiPath != null || layer.State is not { } state)
                            continue;

                        if (!rsi!.TryGetState(state, out _))
                            missing.Add($"{proto.ID} names missing clothing sprite state {state} in {rsi.Path}");
                    }
                }
            }

            Assert.That(missing, Is.Empty, string.Join("\n", missing));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EveryPortedModuleHasAComponent()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var prototypes = server.ResolveDependency<IPrototypeManager>();
        var factory = server.ResolveDependency<IComponentFactory>();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var maps = entMan.System<SharedMapSystem>();
            maps.CreateMap(out var mapId);
            var coords = new MapCoordinates(0, 0, mapId);

            foreach (var proto in prototypes.EnumeratePrototypes<EntityPrototype>())
            {
                if (proto.Abstract || !proto.ID.StartsWith("ModsuitModule", StringComparison.Ordinal))
                    continue;

                Assert.That(proto.TryComp<ModModuleComponent>(out _, factory), Is.True,
                    $"{proto.ID} is a module prototype but has no ModModule component");
                Assert.DoesNotThrow(() => entMan.Spawn(proto.ID, coords),
                    $"{proto.ID} should initialise");
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Every deployed suit stays at 10% slowdown at most, or 5% when its piercing protection is low.</summary>
    [Test]
    public async Task EveryModSuitStaysUnderItsSlowdownCap()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var prototypes = server.ResolveDependency<IPrototypeManager>();
        var factory = server.ResolveDependency<IComponentFactory>();

        await server.WaitAssertion(() =>
        {
            foreach (var proto in prototypes.EnumeratePrototypes<EntityPrototype>())
            {
                if (proto.Abstract || !proto.TryComp<ModSuitComponent>(out var suit, factory))
                    continue;

                var parts = suit.Parts;
                if (!parts.ContainsKey("outerClothing")
                    || !prototypes.TryIndex(parts["outerClothing"], out var chest))
                    continue;

                var piercing = 1f;
                if (chest.TryComp<ArmorComponent>(out var armor, factory)
                    && armor.Modifiers.Coefficients.TryGetValue("Piercing", out var value))
                    piercing = value;

                var cap = piercing <= 0.6f ? 0.10f : 0.05f;
                var walk = 1f;
                var sprint = 1f;

                foreach (var partId in parts.Values)
                {
                    if (!prototypes.TryIndex(partId, out var part)
                        || !part.TryComp<ClothingSpeedModifierComponent>(out var speed, factory))
                        continue;

                    walk *= speed.WalkModifier;
                    sprint *= speed.SprintModifier;
                }

                if (proto.TryComp<ClothingSpeedModifierComponent>(out var suitSpeed, factory))
                {
                    walk *= suitSpeed.WalkModifier;
                    sprint *= suitSpeed.SprintModifier;
                }

                Assert.Multiple(() =>
                {
                    Assert.That(1f - walk, Is.LessThanOrEqualTo(cap + 0.0001f),
                        $"{proto.ID} has {1f - walk:P2} walk slowdown, cap is {cap:P0}");
                    Assert.That(1f - sprint, Is.LessThanOrEqualTo(cap + 0.0001f),
                        $"{proto.ID} has {1f - sprint:P2} sprint slowdown, cap is {cap:P0}");
                });
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A worn suit's core charges while its wearer is inside a cyborg recharger.</summary>
    [Test]
    public async Task SuitChargesInsideBorgCharger()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var batteries = entMan.System<BatterySystem>();
        var containers = entMan.System<SharedContainerSystem>();
        var inventory = entMan.System<InventorySystem>();
        var modSuit = entMan.System<ModSuitSystem>();

        EntityUid wearer = default, suit = default;
        await server.WaitPost(() =>
        {
            wearer = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            suit = entMan.SpawnAttachedTo("ClothingModsuitStandardPowerCell", map.GridCoords);
            Assert.That(inventory.TryEquip(wearer, suit, "back", force: true), Is.True);

            var suitComp = entMan.GetComponent<ModSuitComponent>(suit);
            var battery = modSuit.GetBattery((suit, suitComp));
            Assert.That(battery, Is.Not.Null);
            batteries.SetCharge(battery!.Value.Owner, 0f, battery.Value.Comp);

            var charger = entMan.SpawnAttachedTo("BorgCharger", map.GridCoords);
            Assert.That(entMan.GetComponent<TransformComponent>(charger).Anchored, Is.True,
                "the cyborg recharger should spawn anchored");
            var receiver = entMan.EnsureComponent<ApcPowerReceiverComponent>(charger);
            receiver.NeedsPower = false;
            receiver.Powered = true;

            Assert.That(containers.TryGetContainer(charger, "entity_storage", out var container), Is.True);
            Assert.That(containers.Insert(wearer, container!), Is.True);
        });

        await server.WaitRunTicks(pair.SecondsToTicks(2f));

        await server.WaitAssertion(() =>
        {
            var suitComp = entMan.GetComponent<ModSuitComponent>(suit);
            var battery = modSuit.GetBattery((suit, suitComp));
            Assert.That(battery, Is.Not.Null);
            Assert.That(battery!.Value.Comp.CurrentCharge, Is.GreaterThan(1500f),
                "the suit core charged far too slowly in the cyborg recharger");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A synth with a full cell of its own still gets its worn suit charged, and only while inside.</summary>
    [Test]
    public async Task SynthSuitChargesInsideBorgCharger()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var batteries = entMan.System<BatterySystem>();
        var containers = entMan.System<SharedContainerSystem>();
        var inventory = entMan.System<InventorySystem>();
        var modSuit = entMan.System<ModSuitSystem>();
        var synthBattery = entMan.System<SynthBatterySystem>();

        EntityUid synth = default, cell = default;
        BaseContainer storage = null;
        await server.WaitPost(() => synth = entMan.SpawnAttachedTo("MobSynth", map.GridCoords));

        // SynthBatteryPowerSystem seats the starting cell on its once-a-second update.
        await server.WaitRunTicks(90);

        await server.WaitPost(() =>
        {
            entMan.GetComponent<SynthBatteryComponent>(synth).DrawRate = 0f;
            Assert.That(synthBattery.TryGetBattery(synth, out var own), Is.True, "the synth has no cell");
            batteries.SetCharge(own!.Value.Owner, own.Value.Comp.MaxCharge, own.Value.Comp);

            var suit = entMan.SpawnAttachedTo("ClothingModsuitStandardPowerCell", map.GridCoords);
            Assert.That(inventory.TryEquip(synth, suit, "back", force: true), Is.True);
            var battery = modSuit.GetBattery((suit, entMan.GetComponent<ModSuitComponent>(suit)));
            Assert.That(battery, Is.Not.Null);
            cell = battery!.Value.Owner;
            batteries.SetCharge(cell, 0f, battery.Value.Comp);

            var charger = entMan.SpawnAttachedTo("BorgCharger", map.GridCoords);
            var receiver = entMan.EnsureComponent<ApcPowerReceiverComponent>(charger);
            receiver.NeedsPower = false;
            receiver.Powered = true;

            Assert.That(containers.TryGetContainer(charger, "entity_storage", out var found), Is.True);
            storage = found;
            Assert.That(containers.Insert(synth, storage!), Is.True);
        });

        await server.WaitRunTicks(pair.SecondsToTicks(2f));

        var charged = 0f;
        await server.WaitAssertion(() =>
        {
            charged = entMan.GetComponent<BatteryComponent>(cell).CurrentCharge;
            Assert.That(charged, Is.GreaterThan(1500f), "a full synth's suit did not charge in the cyborg recharger");
            Assert.That(containers.Remove(synth, storage!), Is.True);
        });

        await server.WaitRunTicks(pair.SecondsToTicks(1f));

        await server.WaitAssertion(() =>
            Assert.That(entMan.GetComponent<BatteryComponent>(cell).CurrentCharge, Is.LessThanOrEqualTo(charged),
                "the suit went on charging outside the cyborg recharger"));

        await pair.CleanReturnAsync();
    }

    /// <summary>A suit can start with some parts retracted, but modules only work while their part is deployed.</summary>
    [Test]
    public async Task SuitActivatesWithOnlyDeployedParts()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var inventory = entMan.System<InventorySystem>();
        var modSuit = entMan.System<ModSuitSystem>();

        EntityUid wearer = default, suit = default;
        await server.WaitPost(() =>
        {
            wearer = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            suit = entMan.SpawnAttachedTo("ClothingModsuitEngineerPowerCell", map.GridCoords);
            Assert.That(inventory.TryEquip(wearer, suit, "back", force: true), Is.True);
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ModSuitComponent>(suit);
            Assert.That(modSuit.TryStartActivation((suit, comp), wearer), Is.True,
                "the suit refused to activate with every part retracted");
        });
        await server.WaitRunTicks(pair.SecondsToTicks(3f));
        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ModSuitComponent>(suit);
            Assert.That(comp.State, Is.EqualTo(ModSuitState.Active));
            foreach (var (slot, part) in comp.PartEntities)
            {
                Assert.That(entMan.GetComponent<ModPartComponent>(part).Sealed, Is.False,
                    $"{slot} sealed while it was retracted");
            }

            modSuit.StartDeactivation((suit, comp));
        });
        await server.WaitRunTicks(pair.SecondsToTicks(6f));

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ModSuitComponent>(suit);
            Assert.That(comp.State, Is.EqualTo(ModSuitState.Inactive));
            Assert.That(modSuit.TryDeployPart((suit, comp), "head", wearer), Is.True);
            Assert.That(modSuit.TryStartActivation((suit, comp), wearer), Is.True);
        });
        await server.WaitRunTicks(pair.SecondsToTicks(3f));

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ModSuitComponent>(suit);
            Assert.That(comp.State, Is.EqualTo(ModSuitState.Active));
            Assert.That(entMan.GetComponent<ModPartComponent>(comp.PartEntities["head"]).Sealed, Is.True,
                "the deployed helmet did not seal");
            Assert.That(entMan.GetComponent<ModPartComponent>(comp.PartEntities["shoes"]).Sealed, Is.False,
                "the retracted boots sealed");

            EntityUid? flashlight = null;
            EntityUid? magboots = null;
            foreach (var module in comp.ModulesContainer.ContainedEntities)
            {
                switch (entMan.GetComponent<MetaDataComponent>(module).EntityPrototype?.ID)
                {
                    case "ModsuitModuleFlashlight":
                        flashlight = module;
                        break;
                    case "ModsuitModuleMagboots":
                        magboots = module;
                        break;
                }
            }

            Assert.That(flashlight, Is.Not.Null);
            Assert.That(magboots, Is.Not.Null);
            Assert.That(modSuit.TryUseModule(flashlight!.Value, wearer), Is.True,
                "a module whose part is deployed should still work");
            Assert.That(modSuit.TryUseModule(magboots!.Value, wearer), Is.False,
                "a module whose part is retracted should not work");

            Assert.That(modSuit.TryDeployPart((suit, comp), "shoes", wearer), Is.True,
                "the suit should deploy a part while active");
            Assert.That(entMan.GetComponent<ModPartComponent>(comp.PartEntities["shoes"]).Sealed, Is.True,
                "a part deployed while active should seal immediately");
            Assert.That(modSuit.TryUseModule(magboots.Value, wearer), Is.True,
                "the module should work once its part is deployed");
            modSuit.ToggleAllParts((suit, comp), wearer);
        });
        await server.WaitRunTicks(pair.SecondsToTicks(2f));

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ModSuitComponent>(suit);
            Assert.That(comp.State, Is.EqualTo(ModSuitState.Active));
            foreach (var (slot, part) in comp.PartEntities)
            {
                Assert.That(entMan.GetComponent<ModPartComponent>(part).Sealed, Is.True,
                    $"{slot} should be deployed and sealed");
            }

            Assert.That(modSuit.TryRetractPart((suit, comp), "shoes", wearer), Is.True,
                "the suit should retract a part while active");
            Assert.That(modSuit.IsPartDeployed((suit, comp), "shoes"), Is.False);
            Assert.That(entMan.GetComponent<ModPartComponent>(comp.PartEntities["shoes"]).Sealed, Is.False,
                "a part retracted while active should unseal");

            EntityUid? bootModule = null;
            foreach (var module in comp.ModulesContainer.ContainedEntities)
            {
                if (entMan.GetComponent<MetaDataComponent>(module).EntityPrototype?.ID == "ModsuitModuleMagboots")
                {
                    bootModule = module;
                    break;
                }
            }

            Assert.That(bootModule, Is.Not.Null);
            Assert.That(entMan.GetComponent<ModModuleComponent>(bootModule!.Value).Active, Is.False,
                "retracting the boots should shut off modules that need them");

            Assert.That(modSuit.TryDeployPart((suit, comp), "shoes", wearer), Is.True);
            modSuit.ToggleAllParts((suit, comp), wearer);
        });
        await server.WaitRunTicks(pair.SecondsToTicks(3f));

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ModSuitComponent>(suit);
            Assert.That(comp.State, Is.EqualTo(ModSuitState.Active),
                "retracting parts should not turn the suit off");
            foreach (var (slot, part) in comp.PartEntities)
            {
                Assert.That(modSuit.IsPartDeployed((suit, comp), slot), Is.False,
                    $"{slot} should be retracted");
                Assert.That(entMan.GetComponent<ModPartComponent>(part).Sealed, Is.False,
                    $"{slot} should be unsealed");
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Every ready suit installs every module its prototype and theme list.</summary>
    [Test]
    public async Task EveryModSuitInstallsItsStartingModules()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var prototypes = server.ResolveDependency<IPrototypeManager>();
        var factory = server.ResolveDependency<IComponentFactory>();

        await server.WaitAssertion(() =>
        {
            var maps = entMan.System<SharedMapSystem>();
            maps.CreateMap(out var mapId);
            var coords = new MapCoordinates(0, 0, mapId);

            foreach (var proto in prototypes.EnumeratePrototypes<EntityPrototype>())
            {
                if (proto.Abstract || !proto.TryComp<ModSuitComponent>(out var suit, factory))
                    continue;

                var theme = prototypes.Index(suit.Theme);
                var expected = suit.StartingModules.Count + suit.InbuiltModules.Count + theme.InbuiltModules.Count;
                var suitEntity = entMan.Spawn(proto.ID, coords);
                var comp = entMan.GetComponent<ModSuitComponent>(suitEntity);
                Assert.That(comp.ModulesContainer.ContainedEntities.Count, Is.EqualTo(expected),
                    $"{proto.ID} installed {comp.ModulesContainer.ContainedEntities.Count} of {expected} modules");
                entMan.DeleteEntity(suitEntity);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The Mono suits leave storage to their modules so a swapped module changes the space.</summary>
    [Test]
    public async Task MonoSuitsUseStorageModules()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var prototypes = server.ResolveDependency<IPrototypeManager>();
        var factory = server.ResolveDependency<IComponentFactory>();

        await server.WaitAssertion(() =>
        {
            foreach (var id in new[]
                     {
                         "ClothingModsuitRogue",
                         "ClothingModsuitVolta",
                         "ClothingModsuitMercenary",
                     })
            {
                var proto = prototypes.Index<EntityPrototype>(id);
                Assert.That(proto.TryComp<StorageComponent>(out _, factory), Is.False,
                    $"{id} hard-codes Storage, which blocks its storage module");
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Examining a MOD shell names its build steps instead of showing raw loc keys.</summary>
    [Test]
    public async Task ModsuitShellExamineUsesLocalizedBuildSteps()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid shell = default;
        EntityUid viewer = default;

        await server.WaitPost(() =>
        {
            viewer = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            shell = entMan.SpawnAttachedTo("ModsuitShell", map.GridCoords);
        });

        await server.WaitAssertion(() =>
        {
            var text = entMan.System<ExamineSystemShared>().GetExamineText(shell, viewer).ToMarkup();
            Assert.That(text, Does.Contain("MOD core"));
            Assert.That(text, Does.Not.Contain("construction-graph-tag-mod-core"));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The built-in night vision module shows and clears the wearer's overlay when toggled.</summary>
    [Test]
    public async Task NightVisionModuleShowsOverlay()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var modSuit = entMan.System<ModSuitSystem>();
        var inventory = entMan.System<InventorySystem>();
        var minds = entMan.System<SharedMindSystem>();
        var session = server.PlayerMan.GetSessionById(client.Session!.UserId);
        var map = await pair.CreateTestMap();

        EntityUid wearer = default;
        EntityUid suit = default;
        EntityUid module = default;

        await server.WaitPost(() =>
        {
            minds.WipeMind(session.ContentData()?.Mind);
            wearer = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            minds.TransferTo(minds.CreateMind(session.UserId).Owner, wearer);
            suit = entMan.SpawnAttachedTo("ClothingModsuitSyndicate", map.GridCoords);
            Assert.That(inventory.TryEquip(wearer, suit, "back", force: true), Is.True);
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ModSuitComponent>(suit);
            module = comp.ModulesContainer.ContainedEntities.Single(m =>
                entMan.GetComponent<MetaDataComponent>(m).EntityPrototype?.ID == "ModsuitModuleBuiltinNightVision");
            modSuit.ToggleAllParts((suit, comp), wearer);
        });
        await server.WaitRunTicks(150);

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ModSuitComponent>(suit);
            Assert.That(modSuit.TryStartActivation((suit, comp), wearer), Is.True);
        });
        await server.WaitRunTicks(360);

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ModSuitComponent>(suit);
            Assert.That(comp.State, Is.EqualTo(ModSuitState.Active));
            Assert.That(modSuit.TryUseModule(module, wearer), Is.True, "The night vision module didn't toggle on.");
        });
        await pair.RunTicksSync(20);

        bool Overlay() => client.ResolveDependency<IOverlayManager>().HasOverlay<NightVisionOverlay>();
        await client.WaitAssertion(() => Assert.That(Overlay(), Is.True, "The night vision module gave no overlay."));

        await server.WaitAssertion(() =>
            Assert.That(modSuit.TryUseModule(module, wearer), Is.True, "The night vision module didn't toggle off."));
        await pair.RunTicksSync(20);

        await client.WaitAssertion(() => Assert.That(Overlay(), Is.False, "The night vision overlay stayed on."));

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// The sanitater suit's built-in toggle gives its gauntlets a free, unremovable healing punch; switched off (#1601),
    /// the gauntlets leave the wearer's own fists alone.
    /// </summary>
    [Test]
    public async Task ParamedicSuitGrantsHealingGauntlets()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var modSuit = entMan.System<ModSuitSystem>();
        var inventory = entMan.System<InventorySystem>();
        var map = await pair.CreateTestMap();

        EntityUid wearer = default;
        EntityUid suit = default;
        EntityUid module = default;

        await server.WaitPost(() =>
        {
            wearer = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            suit = entMan.SpawnAttachedTo("ClothingModsuitParamedicPowerCell", map.GridCoords);
            Assert.That(inventory.TryEquip(wearer, suit, "back", force: true), Is.True);
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ModSuitComponent>(suit);
            module = comp.ModulesContainer.ContainedEntities.Single(m =>
                entMan.GetComponent<MetaDataComponent>(m).EntityPrototype?.ID == "ModsuitModuleBuiltinHealingHands");
            var moduleComp = entMan.GetComponent<ModModuleComponent>(module);
            Assert.That(moduleComp.Removable, Is.False, "The healing hands module should be built in.");
            Assert.That(moduleComp.IdlePower, Is.Zero);
            Assert.That(moduleComp.ActivePower, Is.Zero);
            Assert.That(modSuit.TryDeployPart((suit, comp), "gloves", wearer), Is.True);
        });
        await server.WaitRunTicks(60);

        // Off, the deployed gauntlets carry no attack of their own, so the wearer punches with their own fists.
        await server.WaitAssertion(() =>
        {
            var gloves = modSuit.GetPart((suit, entMan.GetComponent<ModSuitComponent>(suit)), "gloves");
            Assert.That(gloves, Is.Not.Null);
            Assert.That(entMan.HasComponent<MeleeWeaponComponent>(gloves!.Value), Is.False,
                "The healing punch is on before it was switched on.");
            Assert.That(modSuit.TryUseModule(module, wearer), Is.True, "The healing hands module didn't toggle on.");
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ModSuitComponent>(suit);
            var gloves = modSuit.GetPart((suit, comp), "gloves");
            Assert.That(gloves, Is.Not.Null);
            Assert.That(entMan.TryGetComponent<MeleeWeaponComponent>(gloves!.Value, out var melee), Is.True,
                "The healing hands module did not give the gauntlets a melee attack.");
            Assert.That(melee!.Damage.GetTotal() < 0, Is.True,
                "The gauntlets should heal on hit, not deal positive damage.");

            var target = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            entMan.System<SharedCombatModeSystem>().SetInCombatMode(wearer, true);
            var damageable = entMan.System<DamageableSystem>();
            damageable.TryChangeDamage(target,
                new DamageSpecifier { DamageDict = { ["Blunt"] = 20 } }, ignoreResistances: true);
            var hurt = entMan.GetComponent<DamageableComponent>(target).TotalDamage;

            Assert.That(entMan.System<MeleeWeaponSystem>()
                    .AttemptLightAttack(wearer, gloves.Value, melee, target),
                Is.True, "The healing gauntlets refused the punch.");
            var healed = entMan.GetComponent<DamageableComponent>(target).TotalDamage;
            Assert.That(healed, Is.LessThan(hurt), "The punch did not heal the target.");

            Assert.That(modSuit.TryUseModule(module, wearer), Is.True, "The healing hands module didn't toggle off.");
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            var gloves = modSuit.GetPart((suit, entMan.GetComponent<ModSuitComponent>(suit)), "gloves");
            Assert.That(entMan.HasComponent<MeleeWeaponComponent>(gloves!.Value), Is.False,
                "Switched off, the gauntlets still take the wearer's punches.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A wearer who stops being able to interact cannot start a kinesis grab.</summary>
    [Test]
    public async Task KinesisRejectsGrabsWhileIncapacitated()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var kinesis = entMan.System<ModKinesisSystem>();
        var mobs = entMan.System<MobStateSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var user = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var target = entMan.SpawnAttachedTo("WeaponPistolMk58", map.GridCoords);
            var module = entMan.SpawnAttachedTo("ModsuitModuleKinesis", map.GridCoords);
            var comp = entMan.GetComponent<ModKinesisModuleComponent>(module);

            Assert.That(kinesis.CanGrab((module, comp), user, target), Is.True,
                "a healthy wearer should be able to grab");

            mobs.ChangeMobState(user, MobState.Critical);

            Assert.That(kinesis.CanGrab((module, comp), user, target), Is.False,
                "a critical wearer grabbed an object");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Client cursor coordinates that do not resolve to a finite map position are rejected.</summary>
    [Test]
    public async Task KinesisRejectsInvalidCursorCoordinates()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var kinesis = entMan.System<ModKinesisSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var netMap = entMan.GetNetEntity(map.MapUid);

            Assert.That(kinesis.TryGetCursor(new NetCoordinates(netMap, new Vector2(float.NaN, 0f)), out _),
                Is.False, "a NaN cursor was accepted");
            Assert.That(kinesis.TryGetCursor(new NetCoordinates(netMap, new Vector2(1f, 2f)), out var cursor),
                Is.True, "a valid cursor was rejected");
            Assert.That(cursor.Position, Is.EqualTo(new Vector2(1f, 2f)));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The kinesis highlight tints a held sprite and puts its colour back on release.</summary>
    [Test]
    public async Task KinesisHighlightTintsAndRestoresHeldSprite()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var cEntMan = client.EntMan;
        var minds = entMan.System<SharedMindSystem>();
        var session = server.PlayerMan.GetSessionById(client.Session!.UserId);
        var map = await pair.CreateTestMap();

        NetEntity gun = default;

        await server.WaitPost(() =>
        {
            minds.WipeMind(session.ContentData()?.Mind);
            var wearer = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            minds.TransferTo(minds.CreateMind(session.UserId).Owner, wearer);
            gun = entMan.GetNetEntity(entMan.SpawnAttachedTo("WeaponPistolMk58", map.GridCoords));
        });
        await pair.RunTicksSync(20);

        Color original = default;
        await client.WaitAssertion(() =>
        {
            Assert.That(cEntMan.TryGetEntity(gun, out var item), Is.True, "the client never received the held item");
            original = cEntMan.GetComponent<SpriteComponent>(item!.Value).Color;
        });

        await server.WaitPost(() =>
            entMan.AddComponent<ModKinesisHeldComponent>(entMan.GetEntity(gun)));
        await pair.RunTicksSync(5);

        await client.WaitAssertion(() =>
        {
            var sprite = cEntMan.GetComponent<SpriteComponent>(cEntMan.GetEntity(gun));
            Assert.That(sprite.Color, Is.Not.EqualTo(original), "the held sprite was not highlighted");
        });

        await server.WaitPost(() =>
            entMan.RemoveComponent<ModKinesisHeldComponent>(entMan.GetEntity(gun)));
        await pair.RunTicksSync(5);

        await client.WaitAssertion(() =>
        {
            var sprite = cEntMan.GetComponent<SpriteComponent>(cEntMan.GetEntity(gun));
            Assert.That(sprite.Color, Is.EqualTo(original), "the held sprite kept its highlight after release");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Installing an action module into a worn suit hands its action to the wearer.</summary>
    [Test]
    public async Task ActionModulesInstallOnAWornSuit()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var modSuit = entMan.System<ModSuitSystem>();
        var inventory = entMan.System<InventorySystem>();
        var wires = entMan.System<SharedWiresSystem>();
        var actions = entMan.System<SharedActionsSystem>();
        var map = await pair.CreateTestMap();

        EntityUid human = default;
        EntityUid suit = default;

        await server.WaitPost(() =>
        {
            human = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            suit = entMan.SpawnAttachedTo("ClothingModsuitStandardPowerCell", map.GridCoords);
            Assert.That(inventory.TryEquip(human, suit, "back", silent: true, force: true));
        });

        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var panel = entMan.GetComponent<WiresPanelComponent>(suit);
            Assert.That(wires.TogglePanel(suit, panel, true, human));

            var comp = entMan.GetComponent<ModSuitComponent>(suit);
            EntityUid Install(string proto)
            {
                var module = entMan.SpawnAttachedTo(proto, map.GridCoords);
                Assert.That(modSuit.TryInstallModule((suit, comp), module, human), Is.True,
                    $"installing {proto} failed");
                return module;
            }

            var recycler = Install("ModsuitModuleRecycler");
            var recyclerComp = entMan.GetComponent<ModRecyclerModuleComponent>(recycler);
            Assert.That(actions.TryGetActionData(recyclerComp.UnloadActionEntity, out var unload), Is.True,
                "the recycler should create its unload action");
            Assert.That(unload!.AttachedEntity, Is.EqualTo(human), "the recycler action should belong to the wearer");

            var assistant = Install("ModsuitModuleShootingAssistant");
            var assistantComp = entMan.GetComponent<ModShootingAssistantModuleComponent>(assistant);
            Assert.That(actions.TryGetActionData(assistantComp.CycleActionEntity, out var cycle), Is.True,
                "the shooting assistant should create its cycle action");
            Assert.That(cycle!.AttachedEntity, Is.EqualTo(human), "the assistant action should belong to the wearer");

            var stamper = entMan.SpawnAttachedTo("ModsuitModuleStamper", map.GridCoords);
            var selectorComp = entMan.GetComponent<ModDeviceSelectorComponent>(stamper);
            Assert.That(selectorComp.SelectActionEntity, Is.Not.Null, "the stamper should create its action on spawn");
            Assert.That(modSuit.TryInstallModule((suit, comp), stamper, human), Is.True, "installing the stamper failed");
            Assert.That(actions.TryGetActionData(selectorComp.SelectActionEntity, out var select), Is.True,
                "the stamper should create its select action");
            Assert.That(select!.AttachedEntity, Is.EqualTo(human), "the stamper action should belong to the wearer");

            Install("ModsuitModuleHatStabilizer");
            Assert.That(entMan.HasComponent<ModHatHolderComponent>(comp.PartEntities["head"]), Is.True,
                "the hat stabilizer should add its hat slot to the helmet");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The department MODsuit chestplates keep their old hardsuit armor specializations.</summary>
    [Test]
    public async Task DepartmentChestplatesKeepArmorSpecializations()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var prototypes = server.ResolveDependency<IPrototypeManager>();
        var factory = server.ResolveDependency<IComponentFactory>();

        await server.WaitAssertion(() =>
        {
            void Has<T>(string id) where T : IComponent
            {
                var proto = prototypes.Index<EntityPrototype>(id);
                Assert.That(proto.HasComp(typeof(T), factory), Is.True,
                    $"{id} lost its {typeof(T).Name}");
            }

            Has<WGWoundWardComponent>("ClothingModsuitChestplateStandard");
            Has<WGWoundWardComponent>("ClothingModsuitChestplateSecurity");
            Has<WGBlastLinerComponent>("ClothingModsuitChestplateHeadOfSecurity");
            Has<WGWoundWardComponent>("ClothingModsuitChestplateHeadOfSecurity");
            Has<WGSteadyHandsComponent>("ClothingModsuitChestplateParamedic");
            Has<WGStasisWeaveComponent>("ClothingModsuitChestplateParamedic");
            Has<WGPlasmaReserveComponent>("ClothingModsuitChestplateParamedic");
            Has<WGServoAssistComponent>("ClothingModsuitChestplateEngineer");
            Has<WGWoundWardComponent>("ClothingModsuitChestplateEngineer");
            Has<WGAblativeCoatComponent>("ClothingModsuitChestplateAtmostech");
            Has<WGWoundWardComponent>("ClothingModsuitChestplateAtmostech");
            Has<WGEmpHardenedComponent>("ClothingModsuitChestplateResearchDirector");
            Has<WGDeconCoatingComponent>("ClothingModsuitChestplateResearchDirector");
            Has<WGEmpHardenedComponent>("ClothingModsuitChestplateCaptain");
            Has<WGWoundWardComponent>("ClothingModsuitChestplateCaptain");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The EMP shield keeps a pulse from draining the suit cell.</summary>
    [Test]
    public async Task EmpShieldProtectsTheSuitCell()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var modSuit = entMan.System<ModSuitSystem>();
        var inventory = entMan.System<InventorySystem>();
        var wires = entMan.System<SharedWiresSystem>();
        var emp = entMan.System<SharedEmpSystem>();
        var map = await pair.CreateTestMap();

        EntityUid human = default;
        EntityUid suit = default;

        await server.WaitPost(() =>
        {
            human = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            suit = entMan.SpawnAttachedTo("ClothingModsuitStandardPowerCell", map.GridCoords);
            Assert.That(inventory.TryEquip(human, suit, "back", silent: true, force: true));
        });
        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ModSuitComponent>(suit);
            var panel = entMan.GetComponent<WiresPanelComponent>(suit);
            Assert.That(wires.TogglePanel(suit, panel, true, human));

            // The EMP pulse module carries a shield that works without the suit being sealed.
            var shield = entMan.SpawnAttachedTo("ModsuitModuleEmpPulse", map.GridCoords);
            Assert.That(modSuit.TryInstallModule((suit, comp), shield, human), Is.True);

            var battery = modSuit.GetBattery((suit, comp));
            Assert.That(battery, Is.Not.Null);
            var before = GetCharge(entMan, battery!.Value.Owner);

            Assert.That(emp.TryEmpEffects(battery.Value.Owner, 500f, TimeSpan.FromSeconds(1)), Is.False,
                "the EMP shield did not reject a pulse aimed at the suit cell");
            Assert.That(GetCharge(entMan, battery.Value.Owner), Is.EqualTo(before),
                "the EMP drained the suit cell through its shield");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The advanced EMP module wards the wearer's contained equipment once the suit is sealed.</summary>
    [Test]
    public async Task AdvancedEmpWardProtectsContainedEquipment()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var modSuit = entMan.System<ModSuitSystem>();
        var inventory = entMan.System<InventorySystem>();
        var wires = entMan.System<SharedWiresSystem>();
        var containers = entMan.System<SharedContainerSystem>();
        var emp = entMan.System<SharedEmpSystem>();
        var map = await pair.CreateTestMap();

        EntityUid human = default;
        EntityUid suit = default;

        await server.WaitPost(() =>
        {
            human = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            suit = entMan.SpawnAttachedTo("ClothingModsuitStandardPowerCell", map.GridCoords);
            Assert.That(inventory.TryEquip(human, suit, "back", silent: true, force: true));
        });
        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ModSuitComponent>(suit);
            var panel = entMan.GetComponent<WiresPanelComponent>(suit);
            Assert.That(wires.TogglePanel(suit, panel, true, human));

            var shield = entMan.SpawnAttachedTo("ModsuitModuleEmpShieldAdvanced", map.GridCoords);
            Assert.That(modSuit.TryInstallModule((suit, comp), shield, human), Is.True);
            Assert.That(wires.TogglePanel(suit, panel, false, human));

            modSuit.ToggleAllParts((suit, comp), human);
        });
        await server.WaitRunTicks(120);

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ModSuitComponent>(suit);
            Assert.That(modSuit.TryToggleActivation((suit, comp), human), Is.True);
        });
        await server.WaitRunTicks(360);

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ModSuitComponent>(suit);
            Assert.That(comp.State, Is.EqualTo(ModSuitState.Active));
            Assert.That(entMan.HasComponent<ModEmpWardComponent>(human), Is.True,
                "the advanced EMP module did not ward its wearer");

            var container = containers.EnsureContainer<Container>(human, "test-emp-ward");
            var wardedBattery = entMan.SpawnAttachedTo("PowerCellHigh", map.GridCoords);
            var controlBattery = entMan.SpawnAttachedTo("PowerCellHigh", map.GridCoords);
            Assert.That(containers.Insert(wardedBattery, container), Is.True);

            var wardedCharge = modSuit.GetCharge((wardedBattery, entMan.GetComponent<BatteryComponent>(wardedBattery)));
            var controlCharge = modSuit.GetCharge((controlBattery, entMan.GetComponent<BatteryComponent>(controlBattery)));

            Assert.That(emp.TryEmpEffects(controlBattery, 500f, TimeSpan.FromSeconds(1)), Is.True,
                "an unwarded battery should react to the EMP");
            Assert.That(modSuit.GetCharge((controlBattery, entMan.GetComponent<BatteryComponent>(controlBattery))),
                Is.LessThan(controlCharge), "the unwarded EMP did not drain the battery");

            Assert.That(emp.TryEmpEffects(wardedBattery, 500f, TimeSpan.FromSeconds(1)), Is.False,
                "the advanced EMP ward did not shield contained equipment");
            Assert.That(modSuit.GetCharge((wardedBattery, entMan.GetComponent<BatteryComponent>(wardedBattery))),
                Is.EqualTo(wardedCharge), "the warded battery lost charge");

            var torso = entMan.GetComponent<BodyComponent>(human).RootContainer.ContainedEntity;
            Assert.That(torso, Is.Not.Null);
            Assert.That(emp.TryEmpEffects(torso!.Value, 500f, TimeSpan.FromSeconds(1)), Is.False,
                "the advanced EMP ward did not shield a cybernetic body part");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An empty core cuts the modules and unseals the suit.</summary>
    [Test]
    public async Task EmptyCoreTurnsTheSuitOff()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var modSuit = entMan.System<ModSuitSystem>();
        var inventory = entMan.System<InventorySystem>();
        var batteries = entMan.System<SharedBatterySystem>();
        var map = await pair.CreateTestMap();

        EntityUid human = default;
        EntityUid suit = default;

        await server.WaitPost(() =>
        {
            human = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            suit = entMan.SpawnAttachedTo("ClothingModsuitStandardPowerCell", map.GridCoords);
            Assert.That(inventory.TryEquip(human, suit, "back", silent: true, force: true));
        });
        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ModSuitComponent>(suit);
            modSuit.ToggleAllParts((suit, comp), human);
        });
        await server.WaitRunTicks(120);

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ModSuitComponent>(suit);
            Assert.That(modSuit.TryToggleActivation((suit, comp), human), Is.True);
        });
        await server.WaitRunTicks(360);

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ModSuitComponent>(suit);
            Assert.That(comp.State, Is.EqualTo(ModSuitState.Active));
            var battery = modSuit.GetBattery((suit, comp));
            Assert.That(battery, Is.Not.Null);

            batteries.ChangeCharge(battery!.Value.Owner, -100000f);
        });
        await server.WaitRunTicks(120);

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ModSuitComponent>(suit);
            Assert.That(comp.Powered, Is.False, "an empty core left the suit powered");
            Assert.That(comp.State, Is.Not.EqualTo(ModSuitState.Active), "an empty core left the suit sealed");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A cell gets MOD-sized capacity inside a core and its own capacity back outside.</summary>
    [Test]
    public async Task CoreScalesCellCapacityWhileInstalled()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var itemSlots = entMan.System<ItemSlotsSystem>();
        var pricing = entMan.System<PricingSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var core = entMan.SpawnAttachedTo("ModsuitCoreStandard", map.GridCoords);
            var cell = entMan.SpawnAttachedTo("PowerCellSmall", map.GridCoords);

            Assert.That(GetMaxCharge(entMan, cell), Is.EqualTo(360f).Within(0.1f));
            Assert.That(itemSlots.TryInsert(core, "cell_slot", cell, null), Is.True);
            Assert.That(GetMaxCharge(entMan, cell), Is.EqualTo(10_000f).Within(0.1f),
                "a small cell did not become a standard TG MOD cell in a core");

            Assert.That(itemSlots.TryEject(core, "cell_slot", null, out var ejected), Is.True);
            Assert.That(ejected, Is.EqualTo(cell));
            Assert.That(GetMaxCharge(entMan, cell), Is.EqualTo(360f).Within(0.1f),
                "the cell kept its MOD-sized capacity outside the core");

            var high = entMan.SpawnAttachedTo("PowerCellHigh", map.GridCoords);
            var highPrice = pricing.GetPrice(high);
            Assert.That(itemSlots.TryInsert(core, "cell_slot", high, null), Is.True);
            Assert.That(GetMaxCharge(entMan, high), Is.EqualTo(100_000f).Within(0.1f),
                "a high cell did not become a TG high MOD cell in a core");
            Assert.That(pricing.GetPrice(high), Is.EqualTo(highPrice).Within(0.01),
                "a core raised the sale price of the cell it scaled");

            var stockCore = entMan.SpawnAttachedTo("ModsuitCoreStandardHighCapacity", map.GridCoords);
            var stockSlots = entMan.GetComponent<ItemSlotsComponent>(stockCore);
            Assert.That(stockSlots.Slots["cell_slot"].Item, Is.Not.Null);
            Assert.That(GetMaxCharge(entMan, stockSlots.Slots["cell_slot"].Item!.Value),
                Is.EqualTo(100_000f).Within(0.1f), "a stock high-capacity core did not scale its starting cell");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The suits that used to carry built-in insulation and a shield still get them as modules.</summary>
    [Test]
    public async Task RestoredSuitModulesAreBuiltIn()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            void HasModule(string suitId, string moduleId)
            {
                var suit = entMan.SpawnAttachedTo(suitId, map.GridCoords);
                var comp = entMan.GetComponent<ModSuitComponent>(suit);
                var found = comp.ModulesContainer.ContainedEntities.Any(module =>
                    entMan.GetComponent<MetaDataComponent>(module).EntityPrototype?.ID == moduleId);
                Assert.That(found, Is.True, $"{suitId} is missing {moduleId}");
            }

            void IsBuiltIn(string id)
            {
                var module = entMan.SpawnAttachedTo(id, map.GridCoords);
                var comp = entMan.GetComponent<ModModuleComponent>(module);
                Assert.That(comp.Removable, Is.False, $"{id} should not be removable");
                Assert.That(comp.Complexity, Is.Zero, $"{id} should not cost complexity");
            }

            HasModule("WGAsfClothingModsuitFieldPowerCell", "ModsuitModuleBuiltinInsulation");
            HasModule("WGAsfClothingModsuitFieldPowerCell", "ModsuitModuleVoidBoots");
            HasModule("WGAsfClothingModsuitAegisPowerCell", "ModsuitModuleBuiltinInsulation");
            HasModule("WGAsfClothingModsuitAegisPowerCell", "ModsuitModuleBuiltinAegisShield");
            HasModule("WGAsfClothingModsuitAegisPowerCell", "ModsuitModuleVoidBoots");
            HasModule("ClothingModsuitVoltaPowerCell", "ModsuitModuleBuiltinInsulation");

            foreach (var suitId in new[] { "WGAsfClothingModsuitFieldPowerCell", "WGAsfClothingModsuitAegisPowerCell" })
            {
                var suit = entMan.SpawnAttachedTo(suitId, map.GridCoords);
                Assert.That(entMan.HasComponent<MagbootsComponent>(entMan.GetComponent<ModSuitComponent>(suit).PartEntities["shoes"]),
                    Is.False, $"{suitId} has permanent voidboots on its boots");
            }
            IsBuiltIn("ModsuitModuleBuiltinInsulation");
            IsBuiltIn("ModsuitModuleBuiltinAegisShield");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Sealing the Aegis suit raises its built-in hardlight shield module.</summary>
    [Test]
    public async Task AegisShieldModuleRaisesItsShield()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var modSuit = entMan.System<ModSuitSystem>();
        var inventory = entMan.System<InventorySystem>();
        var map = await pair.CreateTestMap();

        EntityUid human = default;
        EntityUid suit = default;

        await server.WaitPost(() =>
        {
            human = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            suit = entMan.SpawnAttachedTo("WGAsfClothingModsuitAegisPowerCell", map.GridCoords);
            Assert.That(inventory.TryEquip(human, suit, "back", silent: true, force: true));
        });
        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ModSuitComponent>(suit);
            modSuit.ToggleAllParts((suit, comp), human);
        });
        await server.WaitRunTicks(120);

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ModSuitComponent>(suit);
            Assert.That(modSuit.TryToggleActivation((suit, comp), human), Is.True);
        });
        await server.WaitRunTicks(360);

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ModSuitComponent>(suit);
            Assert.That(comp.State, Is.EqualTo(ModSuitState.Active));
            Assert.That(entMan.HasComponent<PersonalShieldComponent>(suit), Is.True,
                "the Aegis shield module did not grant its hardlight shield");

            var actionCount = entMan.GetComponent<ActionsComponent>(human).Actions.Count(action =>
                entMan.GetComponent<MetaDataComponent>(action).EntityPrototype?.ID == "ActionActivatePersonalShield");
            Assert.That(actionCount, Is.EqualTo(1), "the Aegis shield module granted the shield action more than once");

            var toggle = entMan.System<ItemToggleSystem>();
            Assert.That(toggle.TryActivate(suit), Is.True, "the Aegis shield would not switch on");
        });
        await server.WaitRunTicks(70);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<PersonalShieldComponent>(suit).IsUp, Is.True,
                "the Aegis hardlight shield never came up");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The voidboots module gives its boots back when it is switched off.</summary>
    [Test]
    public async Task VoidbootsModuleToggles()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var modSuit = entMan.System<ModSuitSystem>();
        var inventory = entMan.System<InventorySystem>();
        var wires = entMan.System<SharedWiresSystem>();
        var map = await pair.CreateTestMap();

        EntityUid human = default;
        EntityUid suit = default;
        EntityUid module = default;

        await server.WaitPost(() =>
        {
            human = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            suit = entMan.SpawnAttachedTo("ClothingModsuitStandardPowerCell", map.GridCoords);
            module = entMan.SpawnAttachedTo("ModsuitModuleVoidBoots", map.GridCoords);
            Assert.That(inventory.TryEquip(human, suit, "back", silent: true, force: true));
        });
        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ModSuitComponent>(suit);
            var panel = entMan.GetComponent<WiresPanelComponent>(suit);
            Assert.That(wires.TogglePanel(suit, panel, true, human));
            Assert.That(modSuit.TryInstallModule((suit, comp), module, human), Is.True);

            var moduleComp = entMan.GetComponent<ModModuleComponent>(module);
            Assert.That(moduleComp.Type, Is.EqualTo(ModModuleType.Toggle),
                "the voidboots module should be a toggle module");
            Assert.That(moduleComp.Active, Is.False, "the voidboots module started switched on");
            Assert.That(wires.TogglePanel(suit, panel, false, human));

            modSuit.ToggleAllParts((suit, comp), human);
        });
        await server.WaitRunTicks(120);

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ModSuitComponent>(suit);
            Assert.That(modSuit.TryToggleActivation((suit, comp), human), Is.True);
        });
        await server.WaitRunTicks(360);

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ModSuitComponent>(suit);
            var boots = comp.PartEntities["shoes"];
            var moduleComp = entMan.GetComponent<ModModuleComponent>(module);
            var pressure = entMan.EnsureComponent<MovedByPressureComponent>(human);

            Assert.That(comp.State, Is.EqualTo(ModSuitState.Active));
            Assert.That(moduleComp.Active, Is.False, "sealing the suit switched the voidboots on");
            Assert.That(entMan.HasComponent<MagbootsComponent>(boots), Is.False);
            Assert.That(pressure.Enabled, Is.True);

            Assert.That(modSuit.TryUseModule(module, human), Is.True);
            Assert.That(entMan.HasComponent<MagbootsComponent>(boots), Is.True,
                "switching the voidboots on gave the boots no magboots");
            Assert.That(entMan.HasComponent<NoSlipComponent>(boots), Is.True,
                "switching the voidboots on gave the boots no no-slip");
            Assert.That(pressure.Enabled, Is.False, "the voidboots did not hold the wearer down");

            Assert.That(modSuit.TryUseModule(module, human), Is.True);
            Assert.That(entMan.HasComponent<MagbootsComponent>(boots), Is.False,
                "the boots kept their magboots after the voidboots were switched off");
            Assert.That(entMan.HasComponent<NoSlipComponent>(boots), Is.False,
                "the boots kept no-slip after the voidboots were switched off");
            Assert.That(pressure.Enabled, Is.True,
                "the wearer stayed held down after the voidboots were switched off");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A power cage goes into a core without the container slot rejecting it.</summary>
    [Test]
    public async Task PowerCagesFitIntoACore()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var hands = entMan.System<SharedHandsSystem>();
        var interaction = entMan.System<SharedInteractionSystem>();
        var map = await pair.CreateTestMap();

        EntityUid cage = default;

        await server.WaitAssertion(() =>
        {
            var human = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var core = entMan.SpawnAttachedTo("ModsuitCoreStandard", map.GridCoords);
            cage = entMan.SpawnAttachedTo("PowerCageSmall", map.GridCoords);

            Assert.That(hands.TryPickupAnyHand(human, cage), Is.True, "the power cage could not be held");
            Assert.That(interaction.InteractUsing(human, cage, core,
                    entMan.GetComponent<TransformComponent>(core).Coordinates), Is.True);
            Assert.That(entMan.GetComponent<ItemSlotsComponent>(core).Slots["cell_slot"].Item, Is.EqualTo(cage));
            Assert.That(GetMaxCharge(entMan, cage), Is.EqualTo(10_000f).Within(0.1f),
                "the power cage did not get the standard TG MOD capacity");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A rejected core or cell tells the player why it did not fit.</summary>
    [Test]
    public async Task CoreSlotsExplainFailedInsertions()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var loc = server.ResolveDependency<ILocalizationManager>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var suit = entMan.SpawnAttachedTo("ClothingModsuitStandardPowerCell", map.GridCoords);
            var suitSlots = entMan.GetComponent<ItemSlotsComponent>(suit);
            var coreSlot = suitSlots.Slots["mod-core"];
            Assert.That(coreSlot.WhitelistFailPopup, Is.Not.Null, "the core slot has no rejection popup");
            Assert.That(loc.HasString(coreSlot.WhitelistFailPopup!.Value), Is.True);

            var core = entMan.SpawnAttachedTo("ModsuitCoreStandard", map.GridCoords);
            var coreSlots = entMan.GetComponent<ItemSlotsComponent>(core);
            var cellSlot = coreSlots.Slots["cell_slot"];
            Assert.That(cellSlot.WhitelistFailPopup, Is.Not.Null, "the cell slot has no rejection popup");
            Assert.That(loc.HasString(cellSlot.WhitelistFailPopup!.Value), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The voidboots module exists and is printable, while the Aegis shield is not.</summary>
    [Test]
    public async Task VoidbootsArePrintableButTheAegisShieldIsNot()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var prototypes = server.ResolveDependency<IPrototypeManager>();

        await server.WaitAssertion(() =>
        {
            Assert.That(prototypes.HasIndex<EntityPrototype>("ModsuitModuleVoidBoots"), Is.True);
            Assert.That(prototypes.HasIndex<LatheRecipePrototype>("ModsuitModuleVoidBoots"), Is.True,
                "the voidboots module has no lathe recipe");
            Assert.That(prototypes.HasIndex<LatheRecipePrototype>("ModsuitModuleBuiltinAegisShield"), Is.False,
                "the Aegis shield module should not be printable");
        });

        await pair.CleanReturnAsync();
    }

    private static float GetCharge(IEntityManager entMan, EntityUid uid)
    {
        var ev = new GetChargeEvent();
        entMan.EventBus.RaiseLocalEvent(uid, ref ev);
        return ev.CurrentCharge;
    }

    private static float GetMaxCharge(IEntityManager entMan, EntityUid uid)
    {
        var ev = new GetChargeEvent();
        entMan.EventBus.RaiseLocalEvent(uid, ref ev);
        return ev.MaxCharge;
    }

    /// <summary>The controller-based modules receive activation events and set up their state.</summary>
    [Test]
    public async Task ControllerModulesActivate()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var wearer = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var suit = entMan.SpawnAttachedTo("ClothingModsuitStandardPowerCell", map.GridCoords);
            var activated = new ModModuleActivatedEvent(suit, wearer);

            var kinesis = entMan.SpawnAttachedTo("ModsuitModuleKinesis", map.GridCoords);
            entMan.EventBus.RaiseLocalEvent(kinesis, ref activated);
            Assert.That(entMan.HasComponent<ModKinesisUserComponent>(wearer), Is.True,
                "The kinesis module did not register its user.");

            var dampener = entMan.SpawnAttachedTo("ModsuitModuleProjectileDampener", map.GridCoords);
            entMan.EventBus.RaiseLocalEvent(dampener, ref activated);
            Assert.That(entMan.HasComponent<ModDampenerFieldComponent>(wearer), Is.True,
                "The projectile dampener did not create its field.");

            var assistant = entMan.SpawnAttachedTo("ModsuitModuleShootingAssistant", map.GridCoords);
            entMan.EventBus.RaiseLocalEvent(assistant, ref activated);
            Assert.That(entMan.HasComponent<ModShootingAssistantComponent>(wearer), Is.True,
                "The shooting assistant did not attach to the wearer.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The balloon blower spawns a real balloon, not a copy of its own module.</summary>
    [Test]
    public async Task BalloonBlowerSpawnsBalloons()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var hands = entMan.System<SharedHandsSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var user = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var suit = entMan.SpawnAttachedTo("ClothingModsuitStandardPowerCell", map.GridCoords);
            var module = entMan.SpawnAttachedTo("ModsuitModuleBalloonBlower", map.GridCoords);

            var used = new ModModuleUsedEvent(suit, user);
            entMan.EventBus.RaiseLocalEvent(module, ref used);
            Assert.That(used.Handled, Is.True);

            var balloon = hands.EnumerateHeld(user).Single();
            Assert.That(entMan.GetComponent<MetaDataComponent>(balloon).EntityPrototype?.ID, Does.StartWith("ModsuitBalloon"));
            Assert.That(entMan.System<TagSystem>().HasTag(balloon, "Balloon"), Is.True,
                "the balloon module should spawn something tagged as a balloon");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The pepper shoulders module releases tear gas, not capsaicin oil.</summary>
    [Test]
    public async Task PepperShouldersUseTearGas()
    {
        await using var pair = await PoolManager.GetServerClient();
        var prototypes = pair.Server.ResolveDependency<IPrototypeManager>();
        var factory = pair.Server.ResolveDependency<IComponentFactory>();

        await pair.Server.WaitAssertion(() =>
        {
            var proto = prototypes.Index<EntityPrototype>("ModsuitPepperSmokeEffect");
            Assert.That(proto.TryComp<SmokeOnTriggerComponent>(out var smoke, factory), Is.True);
            Assert.That(smoke!.Solution.Contents.Any(c => c.Reagent.Prototype == "TearGas"), Is.True,
                "The pepper shoulders module should release TearGas.");
            Assert.That(smoke.Solution.Contents.Any(c => c.Reagent.Prototype == "CapsaicinOil"), Is.False,
                "The pepper shoulders module should no longer release CapsaicinOil.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The joint torsion description promises stacking, and the module must allow it.</summary>
    [Test]
    public async Task JointTorsionModulesStack()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var modSuit = entMan.System<ModSuitSystem>();
        var containers = entMan.System<SharedContainerSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var suit = entMan.SpawnAttachedTo("ClothingModsuitStandardPowerCell", map.GridCoords);
            var first = entMan.SpawnAttachedTo("ModsuitModuleJointTorsion", map.GridCoords);
            var second = entMan.SpawnAttachedTo("ModsuitModuleJointTorsion", map.GridCoords);
            var comp = entMan.GetComponent<ModSuitComponent>(suit);

            Assert.That(containers.Insert(first, comp.ModulesContainer), Is.True);
            Assert.That(modSuit.CanInstallModule((suit, comp),
                (second, entMan.GetComponent<ModModuleComponent>(second)), out var reason, ignorePanel: true),
                Is.True, $"a second joint torsion module should install: {reason}");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A magnetic harness catches a gun dropped from the hand in suit storage.</summary>
    [Test]
    public async Task MagneticHarnessCatchesDroppedGun()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var hands = entMan.System<SharedHandsSystem>();
        var inventory = entMan.System<InventorySystem>();
        var map = await pair.CreateTestMap();

        EntityUid mob = default;
        EntityUid gun = default;

        await server.WaitPost(() =>
        {
            mob = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            gun = entMan.SpawnAttachedTo("WeaponPistolMk58", map.GridCoords);
            entMan.EnsureComponent<ModMagneticHarnessComponent>(mob);

            Assert.That(hands.TryPickupAnyHand(mob, gun), Is.True);
            Assert.That(entMan.TryGetComponent<ModMagnetizedGunComponent>(gun, out var magnetized), Is.True);
            Assert.That(magnetized!.Slot, Is.EqualTo("suitstorage"));

            Assert.That(hands.TryDrop(mob, gun, checkActionBlocker: false), Is.True);
        });

        await server.WaitRunTicks(60);

        await server.WaitAssertion(() =>
        {
            Assert.That(inventory.TryGetSlotEntity(mob, "suitstorage", out var caught), Is.True,
                "The magnetic harness did not put the dropped gun into suit storage.");
            Assert.That(caught, Is.EqualTo(gun));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The shooting assistant needs the gun's holder set while the gun is in hand.</summary>
    [Test]
    public async Task ShootingAssistantSeesGunHolder()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var hands = entMan.System<SharedHandsSystem>();
        var map = await pair.CreateTestMap();

        EntityUid mob = default;
        EntityUid gun = default;

        await server.WaitPost(() =>
        {
            mob = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            gun = entMan.SpawnAttachedTo("WeaponPistolMk58", map.GridCoords);

            Assert.That(hands.TryPickupAnyHand(mob, gun), Is.True);
            Assert.That(entMan.GetComponent<GunComponent>(gun).Holder, Is.EqualTo(mob));

            Assert.That(hands.TryDrop(mob, gun, checkActionBlocker: false), Is.True);
            Assert.That(entMan.GetComponent<GunComponent>(gun).Holder, Is.Null);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The resin mister's foam leaves one wall per tile instead of stacking two.</summary>
    [Test]
    public async Task ResinMisterFoamLeavesOneWall()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitPost(() =>
        {
            var foam = entMan.SpawnAttachedTo("AluminiumMetalFoam", map.GridCoords);
            entMan.EnsureComponent<TimedDespawnComponent>(foam).Lifetime = 0.1f;
        });

        await server.WaitRunTicks(pair.SecondsToTicks(1f));

        var walls = entMan.AllEntities<MetaDataComponent>()
            .Count(e => e.Comp.EntityPrototype?.ID == "FoamedAluminiumMetal");
        Assert.That(walls, Is.EqualTo(1), "metal foam should leave exactly one wall");

        await pair.CleanReturnAsync();
    }

    /// <summary>The microreactor core slowly refills its own battery.</summary>
    [Test]
    public async Task MicroreactorCoreRechargesItself()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var batteries = entMan.System<BatterySystem>();

        EntityUid core = default;
        await server.WaitPost(() =>
        {
            core = entMan.SpawnAttachedTo("ModsuitCoreStandardMicroreactor", map.GridCoords);
            batteries.SetCharge(core, 0f);
        });
        await server.WaitRunTicks(pair.SecondsToTicks(3f));

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<BatteryComponent>(core).CurrentCharge, Is.GreaterThan(0f),
                "the microreactor core did not recharge");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The MOD health analyzer scans no farther than normal interaction range.</summary>
    [Test]
    public async Task ModsuitHealthAnalyzerUsesInteractionRange()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var prototypes = server.ResolveDependency<IPrototypeManager>();
        var factory = server.ResolveDependency<IComponentFactory>();

        var proto = prototypes.Index<EntityPrototype>("ModsuitDeviceHealthAnalyzer");
        Assert.That(proto.TryComp<HealthAnalyzerComponent>(out var analyzer, factory), Is.True);
        Assert.That(analyzer!.MaxScanRange, Is.LessThanOrEqualTo(1.5f));

        await pair.CleanReturnAsync();
    }

    /// <summary>A cards drawn at the same spot hide each other, so MODsuit techs must keep clear of other research.</summary>
    [Test]
    public async Task ModsuitTechnologiesDoNotOverlapOtherResearch()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var prototypes = server.ResolveDependency<IPrototypeManager>();

        var occupied = new Dictionary<Vector2i, string>();
        var modsuitPositions = new Dictionary<Vector2i, string>();

        foreach (var tech in prototypes.EnumeratePrototypes<TechnologyPrototype>())
        {
            if (!tech.ID.StartsWith("Modsuit", StringComparison.Ordinal))
            {
                occupied.TryAdd(tech.Position, tech.ID);
                continue;
            }

            Assert.That(occupied.TryGetValue(tech.Position, out var other), Is.False,
                $"{tech.ID} overlaps {other} at {tech.Position}");
            Assert.That(modsuitPositions.TryAdd(tech.Position, tech.ID), Is.True,
                $"{tech.ID} overlaps {modsuitPositions.GetValueOrDefault(tech.Position)} at {tech.Position}");
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>A chestplate cannot deploy over a hardsuit, and the suit refuses to seal while one is worn.</summary>
    [Test]
    public async Task HardsuitBlocksModsuitDeploymentAndActivation()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var inventory = entMan.System<InventorySystem>();
        var modSuit = entMan.System<ModSuitSystem>();
        var map = await pair.CreateTestMap();

        EntityUid human = default;
        EntityUid suit = default;
        await server.WaitPost(() =>
        {
            human = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var hardsuit = entMan.SpawnAttachedTo("ClothingOuterHardsuitSpatio", map.GridCoords);
            suit = entMan.SpawnAttachedTo("ClothingModsuitStandardPowerCell", map.GridCoords);
            Assert.That(inventory.TryEquip(human, hardsuit, "outerClothing", silent: true, force: true), Is.True);
            Assert.That(inventory.TryEquip(human, suit, "back", silent: true, force: true), Is.True);
        });
        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ModSuitComponent>(suit);
            Assert.That(modSuit.TryDeployPart((suit, comp), "outerClothing", human), Is.False,
                "the chestplate should refuse to deploy over a hardsuit");
            Assert.That(modSuit.TryStartActivation((suit, comp), human), Is.False,
                "the suit should refuse to seal while a hardsuit is worn");
            Assert.That(comp.State, Is.EqualTo(ModSuitState.Inactive));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The magnetic deployment module halves the time between sealing each part.</summary>
    [Test]
    public async Task MagneticDeploymentHalvesActivationTime()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var modSuit = entMan.System<ModSuitSystem>();
        var wires = entMan.System<SharedWiresSystem>();
        var prototypes = server.ResolveDependency<IPrototypeManager>();
        var map = await pair.CreateTestMap();

        EntityUid suit = default;
        await server.WaitPost(() =>
        {
            suit = entMan.SpawnAttachedTo("ClothingModsuitStandardPowerCell", map.GridCoords);
        });
        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ModSuitComponent>(suit);
            var panel = entMan.GetComponent<WiresPanelComponent>(suit);
            Assert.That(wires.TogglePanel(suit, panel, true), Is.True);

            var module = entMan.SpawnAttachedTo("ModsuitModuleMagneticDeployment", map.GridCoords);
            Assert.That(modSuit.TryInstallModule((suit, comp), module, null), Is.True);

            var springlock = entMan.SpawnAttachedTo("ModsuitModuleSpringlock", map.GridCoords);
            Assert.That(modSuit.TryInstallModule((suit, comp), springlock, null), Is.False,
                "deployment speed modules should not stack");

            var themeTime = prototypes.Index<ModThemePrototype>(comp.Theme).ActivationStepTime;
            Assert.That(modSuit.GetActivationStepTime((suit, comp)).TotalSeconds,
                Is.EqualTo(themeTime.TotalSeconds * 0.5).Within(0.001));
        });

        await pair.CleanReturnAsync();
    }
}
