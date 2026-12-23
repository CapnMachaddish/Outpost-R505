#nullable enable
using System.IO;
using System.Linq;
using Content.Server._WG.Cyborgs;
using Content.Server.Silicons.Borgs;
using Content.Shared._Common.Consent;
using Content.Shared._Goobstation.CCVars;
using Content.Shared._NF.Interaction.Components;
using Content.Shared._NF.Interaction.Systems;
using Content.Shared._NF.Silicons.Borgs;
using Content.Shared._WG.Cyborgs;
using Content.Shared.CartridgeLoader;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Lock;
using Content.Shared.Mech.Components;
using Content.Shared.Mech.EntitySystems;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Storage;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Whitelist;
using Content.Shared.Wires;
using Robust.Shared.Containers;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._WG.Cyborgs;

/// <summary>
/// What a cyborg does for itself: fitting modules and cells, gripping sealed loot and heavy gear, emptying its part
/// exchanger, and plugging in a PDA cartridge.
/// </summary>
[TestFixture]
[TestOf(typeof(WGBorgSelfInstallSystem))]
public sealed partial class BorgSelfServiceTest
{
    private const string Borg = "BorgChassisEngineer";
    private const string User = "MobHuman";
    private const string OldCell = "PowerCellMedium";
    private const string NewCell = "PowerCellHigh";
    private const string Tool = "BorgModuleTool";
    private const string Construction = "BorgModuleConstruction";
    private const string AdvancedTool = "BorgModuleAdvancedTool";
    private const string Spare = "BorgModuleGPS";
    private const string Gripped = "PowerCellSmallPrinted";
    private const string FirstTool = "Crowbar";
    private const string FirstMaterial = "WGSheetSteelBorg";
    private const string Exchanger = "RPED";
    private const string Part = "CapacitorStockPart";
    private const string Present = "PresentRandom";
    private const string MechDrill = "WeaponMechMeleeDrill";
    private const string MechGun = "LightMechaSMG";
    private const string Mech = "MechRipley";
    private const string Card = "WGBorgIdCard";
    private const string Material = "SheetSteel1";
    private const string ConsentText = "wg consent save test";
    private const string Cartridge = "NotekeeperCartridge";

    /// <summary>With its panel open and five seconds to spare, a cyborg swaps its own cell and adds a module.</summary>
    [Test]
    public async Task InstallsIntoItselfTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;
        var containers = entMan.System<SharedContainerSystem>();
        var hands = entMan.System<SharedHandsSystem>();
        var install = entMan.System<WGBorgSelfInstallSystem>();

        EntityUid borg = default;
        EntityUid cell = default;
        EntityUid module = default;

        await server.WaitAssertion(() =>
        {
            borg = SpawnBorg(entMan, map);
            Select(entMan, borg, Tool);
            Assert.That(hands.TryDrop(borg, Held(entMan, borg, Gripped)), "The cyborg could not empty its gripper hand.");

            cell = entMan.SpawnAttachedTo(NewCell, map.GridCoords);
            Grip(entMan, borg, cell);
            Assert.That(hands.IsHolding(borg, cell), "The gripper hand should take a power cell.");

            Assert.That(install.TryStart(borg, cell), Is.False, "The cyborg reached its cell through a shut panel.");
            entMan.System<LockSystem>().Unlock(borg, null);
            Assert.That(entMan.System<SharedWiresSystem>().TogglePanel(borg, entMan.GetComponent<WiresPanelComponent>(borg), true));
            Assert.That(install.TryStart(borg, cell), "The cyborg could not start fitting the cell.");
            Assert.That(containers.GetContainer(borg, "cell_slot").Contains(cell), Is.False, "Fitting a cell took no time.");
        });
        await pair.RunSeconds(6);

        await server.WaitAssertion(() =>
        {
            Assert.That(containers.GetContainer(borg, "cell_slot").ContainedEntities, Is.EqualTo(new[] { cell }), "The new cell did not replace the old one.");
            Assert.That(entMan.GetComponent<BorgChassisComponent>(borg).SelectedModule, Is.Not.Null, "The cyborg did not power back up on the new cell.");

            // A module in someone else's hands is out of reach; the same one on the floor is not.
            module = entMan.SpawnAttachedTo(Spare, map.GridCoords);
            var user = entMan.SpawnAttachedTo(User, map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(user, module));
            Assert.That(install.TryStart(borg, module), Is.False, "The cyborg took a module out of someone's hands.");
            Assert.That(hands.TryDrop(user, module));
            entMan.DeleteEntity(user); // It stands on the cyborg and would push it.
            Assert.That(install.TryStart(borg, module), "The cyborg could not start fitting the module.");
        });
        await pair.RunSeconds(6);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<BorgChassisComponent>(borg).ModuleContainer.ContainedEntities, Does.Contain(module), "The module was not fitted.");
            Assert.That(install.TryStart(borg, module), Is.False, "A fitted module can't be fitted again.");
            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A module opens on its first built-in tool, not on a gripper hand.</summary>
    [Test]
    public async Task ModuleStartsOnAToolTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var borg = SpawnBorg(entMan, map);
            foreach (var (module, item) in new[] { (Tool, FirstTool), (Construction, FirstMaterial) })
            {
                Select(entMan, borg, module);
                var active = entMan.GetComponent<HandsComponent>(borg).ActiveHandEntity;
                Assert.That(active, Is.Not.Null);
                Assert.That(Proto(entMan, active!.Value), Is.EqualTo(item), $"{module} did not start on its first tool.");
            }

            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A module missing a stowed item gives an empty hand for it, or the item if it never had that hand.</summary>
    [Test]
    public async Task ShortModuleStillSelectsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var borg = SpawnBorg(entMan, map);
            var borgs = entMan.System<BorgSystem>();
            var tool = Select(entMan, borg, Tool);
            var gripper = entMan.GetComponent<DroppableBorgModuleComponent>(tool);
            var stowed = entMan.System<SharedContainerSystem>().GetContainer(tool, gripper.ContainerId);

            // Destroyed while put away.
            borgs.UnselectModule(borg);
            entMan.DeleteEntity(stowed.ContainedEntities.Single(e => Proto(entMan, e) == Gripped));
            borgs.SelectModule(borg, tool);
            Assert.That(GripperHands(entMan, borg), Is.EqualTo(gripper.Items.Count), "The cyborg lost a gripper hand with its item.");
            Assert.That(entMan.System<SharedHandsSystem>().EnumerateHeld(borg).Count(entMan.HasComponent<HandPlaceholderComponent>), Is.EqualTo(1));

            // Saved before the module had this hand: neither the item nor its placeholder is there.
            borgs.UnselectModule(borg);
            var blank = stowed.ContainedEntities.Single(entMan.HasComponent<HandPlaceholderComponent>);
            entMan.DeleteEntity(blank);
            borgs.SelectModule(borg, tool);
            Assert.That(GripperHands(entMan, borg), Is.EqualTo(gripper.Items.Count), "The module was not given its new hand.");
            Assert.That(Held(entMan, borg, Gripped).IsValid());

            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The first gripper hand takes sealed loot, mech gear, harpoons, cartridges, reactor parts and modules.</summary>
    [Test]
    [TestCase(Present)]
    [TestCase("ClothingBackpackDroneLootT1")]
    [TestCase(MechDrill)]
    [TestCase(MechGun)]
    [TestCase("WGShipHarpoon")]
    [TestCase(Cartridge)]
    [TestCase("UraniumReactorFuelRod")]
    [TestCase("WGTetherInstaller")]
    [TestCase("VehicleAmmoBoxCupola")]
    [TestCase("VehicleHumveeWheel")]
    [TestCase("WGVehicleRepairKit")]
    [TestCase("WGVehicleBeaconATV")]
    [TestCase(Spare)]
    public async Task GripperTakesTest(string proto)
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var borg = SpawnBorg(entMan, map);
            var hands = entMan.System<SharedHandsSystem>();
            Select(entMan, borg, Tool);
            hands.TryDrop(borg, Held(entMan, borg, Gripped));

            var item = entMan.SpawnAttachedTo(proto, map.GridCoords);
            Grip(entMan, borg, item);
            Assert.That(hands.IsHolding(borg, item), $"The gripper hand should take {proto}.");

            if (proto == Present)
            {
                entMan.System<SharedInteractionSystem>().UseInHandInteraction(borg, item);
                Assert.That(hands.IsHolding(borg, item), Is.False, "The cyborg could not open the present.");
                Assert.That(hands.EnumerateHeld(borg).Any(entMan.HasComponent<HandPlaceholderComponent>), "Opening the present cost the cyborg a hand.");
            }

            if (proto == MechDrill)
            {
                var swing = new AttemptMeleeEvent();
                entMan.EventBus.RaiseLocalEvent(item, ref swing);
                Assert.That(swing.Cancelled, "The cyborg can fight with a mech's drill.");
            }

            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// With mech guns allowed outside mechs, a cyborg still can't fire the one it carries. A person can, and so can a cyborg
    /// from inside the mech.
    /// </summary>
    [Test]
    public async Task CarriedMechGunDoesNotFireTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var hands = entMan.System<SharedHandsSystem>();
            var containers = entMan.System<SharedContainerSystem>();
            var borg = SpawnBorg(entMan, map);
            Select(entMan, borg, Tool);
            Assert.That(hands.TryDrop(borg, Held(entMan, borg, Gripped)));

            // The mech system only reads this setting when it changes.
            server.CfgMan.SetCVar(GoobCVars.MechGunOutsideMech, false);
            server.CfgMan.SetCVar(GoobCVars.MechGunOutsideMech, true);

            var gun = entMan.SpawnAttachedTo(MechGun, map.GridCoords);
            Grip(entMan, borg, gun);
            Assert.That(hands.IsHolding(borg, gun), "The gripper hand should take a mech gun.");
            Assert.That(ShotBlocked(entMan, borg, gun), "The cyborg can fire the mech gun it carries.");

            var user = entMan.SpawnAttachedTo(User, map.GridCoords);
            Assert.That(hands.TryDrop(borg, gun));
            Assert.That(hands.TryPickupAnyHand(user, gun));
            Assert.That(ShotBlocked(entMan, user, gun), Is.False, "A person can't fire a carried mech gun.");

            var mech = entMan.SpawnAttachedTo(Mech, map.GridCoords);
            Assert.That(hands.TryDrop(user, gun));
            Assert.That(containers.Insert(gun, entMan.GetComponent<MechComponent>(mech).EquipmentContainer));
            Assert.That(ShotBlocked(entMan, borg, gun), Is.False, "A cyborg pilot can't fire the mech's gun.");

            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Getting into a mech takes two hands. A cyborg's empty gripper hands count, so it keeps its ID card.</summary>
    [Test]
    public async Task KeepsCardEnteringMechTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var hands = entMan.System<SharedHandsSystem>();
            var borg = SpawnBorg(entMan, map);
            Select(entMan, borg, Tool);
            Assert.That(hands.TryDrop(borg, Held(entMan, borg, Gripped)));
            Assert.That(hands.TryDrop(borg, Held(entMan, borg, Material)));
            var card = Held(entMan, borg, Card);

            var mech = entMan.SpawnAttachedTo(Mech, map.GridCoords);
            Assert.That(entMan.System<SharedMechSystem>().TryInsert(mech, borg), "The cyborg could not get into the mech.");
            Assert.That(hands.IsHolding(borg, card), "The cyborg dropped its ID card getting into the mech.");

            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A module with an outdated whitelist picks up what its prototype lists once it is selected.</summary>
    [Test]
    public async Task OldModuleGetsNewWhitelistTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var hands = entMan.System<SharedHandsSystem>();
            var borg = SpawnBorg(entMan, map);
            Select(entMan, borg, Tool);
            var cell = Held(entMan, borg, Gripped);
            var placeholder = entMan.GetComponent<HandPlaceholderRemoveableComponent>(cell).Placeholder;
            entMan.System<HandPlaceholderSystem>().WgSetWhitelist(placeholder, new EntityWhitelist { Components = new[] { "PowerCell" } });

            Select(entMan, borg, Tool);
            Assert.That(hands.TryDrop(borg, cell));
            var present = entMan.SpawnAttachedTo(Present, map.GridCoords);
            Grip(entMan, borg, present);
            Assert.That(hands.IsHolding(borg, present), "The gripper hand kept its old whitelist.");

            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A module saved before it carried an ID card takes the card its cyborg was issued.</summary>
    [Test]
    public async Task OldModuleTakesIssuedCardTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var borgs = entMan.System<BorgSystem>();
            var containers = entMan.System<SharedContainerSystem>();
            var borg = SpawnBorg(entMan, map);
            borgs.InstallAllModules(borg);

            var module = entMan.SpawnAttachedTo(Tool, map.GridCoords);
            var stowed = containers.GetContainer(module, entMan.GetComponent<DroppableBorgModuleComponent>(module).ContainerId);
            var blank = stowed.ContainedEntities.Single(e => Proto(entMan, e) == Card);
            entMan.DeleteEntity(entMan.GetComponent<HandPlaceholderRemoveableComponent>(blank).Placeholder);
            entMan.DeleteEntity(blank);

            var own = containers.EnsureContainer<Container>(borg, WGBorgIdCardSystem.ContainerId);
            var issued = entMan.SpawnAttachedTo(Card, map.GridCoords);
            Assert.That(containers.Insert(issued, own));

            borgs.InsertModule((borg, entMan.GetComponent<BorgChassisComponent>(borg)), module);
            borgs.InstallAllModules(borg);
            Assert.That(stowed.ContainedEntities.Where(e => Proto(entMan, e) == Card), Is.EqualTo(new[] { issued }),
                "The module carries a blank card in place of the issued one.");

            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A cyborg empties the part exchanger it can't take parts out of by hand.</summary>
    [Test]
    public async Task EmptiesPartExchangerTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var borg = SpawnBorg(entMan, map);
            var borgs = entMan.System<BorgSystem>();
            var advanced = entMan.SpawnAttachedTo(AdvancedTool, map.GridCoords);
            borgs.InsertModule((borg, entMan.GetComponent<BorgChassisComponent>(borg)), advanced);
            Select(entMan, borg, AdvancedTool);

            var exchanger = Held(entMan, borg, Exchanger);
            var parts = entMan.GetComponent<StorageComponent>(exchanger).Container;
            var part = entMan.SpawnAttachedTo(Part, map.GridCoords);
            Assert.That(entMan.System<SharedContainerSystem>().Insert(part, parts));

            entMan.System<SharedVerbSystem>().GetLocalVerbs(exchanger, borg, typeof(AlternativeVerb))
                .Single(v => v.Text == Loc.GetString("dump-verb-name")).Act!();
            Assert.That(parts.ContainedEntities, Is.Empty, "The part exchanger kept its parts.");
            Assert.That(entMan.EntityExists(part));

            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Only the cyborg itself can use the cartridge slot of its PDA, and one cartridge fills it.</summary>
    [Test]
    public async Task OwnCartridgeSlotTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var slots = entMan.System<ItemSlotsSystem>();
            var borg = SpawnBorg(entMan, map);
            var user = entMan.SpawnAttachedTo(User, map.GridCoords);
            var first = entMan.SpawnAttachedTo(Cartridge, map.GridCoords);
            var second = entMan.SpawnAttachedTo(Cartridge, map.GridCoords);
            Assert.That(slots.TryGetSlot(borg, CartridgeLoaderComponent.CartridgeSlotId, out var slot));

            Assert.That(slots.CanInsert(borg, first, user, slot!), Is.False, "Someone else can plug a cartridge into a cyborg.");
            Assert.That(slots.TryInsert(borg, slot!, first, borg), "A cyborg can't plug a cartridge into itself.");
            Assert.That(slots.CanInsert(borg, second, borg, slot!, slot!.Swap), Is.False, "A second cartridge would be dropped.");
            Assert.That(slots.CanEject(borg, user, slot), Is.False, "Someone else can pull a cyborg's cartridge.");
            Assert.That(slots.CanEject(borg, borg, slot), "A cyborg can't take its own cartridge out.");

            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A player's consent settings stay out of ship saves, where they stopped a cyborg or AI from saving.</summary>
    [Test]
    public async Task ConsentIsNotSavedTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            // A plain save leaves mobs out, so the settings go on an item.
            var item = entMan.SpawnAttachedTo(FirstTool, map.GridCoords);
            entMan.EnsureComponent<ConsentComponent>(item).ConsentSettings = new PlayerConsentSettings(ConsentText, new());

            using var writer = new StringWriter();
            Assert.That(entMan.System<MapLoaderSystem>().TrySaveEntity(item, writer), "Consent settings stopped an entity from saving.");
            var saved = writer.ToString();
            Assert.That(saved, Does.Contain(FirstTool));
            Assert.That(saved, Does.Not.Contain(ConsentText), "A player's consent settings were saved.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A powered cyborg with its modules running. Its cell goes straight in, as the chassis is locked.</summary>
    private static EntityUid SpawnBorg(IEntityManager entMan, TestMapData map)
    {
        var containers = entMan.System<SharedContainerSystem>();
        var borg = entMan.SpawnAttachedTo(Borg, map.GridCoords);
        var cell = entMan.SpawnAttachedTo(OldCell, map.GridCoords);
        Assert.That(containers.Insert(cell, containers.GetContainer(borg, "cell_slot"), force: true), "The cyborg did not take a power cell.");
        return borg;
    }

    private static EntityUid Select(IEntityManager entMan, EntityUid borg, string module)
    {
        var borgs = entMan.System<BorgSystem>();
        var uid = entMan.GetComponent<BorgChassisComponent>(borg).ModuleContainer.ContainedEntities.Single(m => Proto(entMan, m) == module);
        borgs.InstallAllModules(borg);
        borgs.UnselectModule(borg);
        borgs.SelectModule(borg, uid);
        return uid;
    }

    /// <summary>Clicks an item with each of the cyborg's empty gripper hands.</summary>
    private static void Grip(IEntityManager entMan, EntityUid borg, EntityUid item)
    {
        var interaction = entMan.System<SharedInteractionSystem>();
        var coords = entMan.GetComponent<TransformComponent>(item).Coordinates;
        foreach (var hand in entMan.System<SharedHandsSystem>().EnumerateHeld(borg).Where(entMan.HasComponent<HandPlaceholderComponent>).ToArray())
        {
            interaction.RangedInteractDoBefore(borg, hand, item, coords, canReach: true);
        }
    }

    private static EntityUid Held(IEntityManager entMan, EntityUid borg, string proto)
    {
        return entMan.System<SharedHandsSystem>().EnumerateHeld(borg).Single(held => Proto(entMan, held) == proto);
    }

    /// <summary>Whether a shot is refused, asked of the gun and then its user as the gun system does.</summary>
    private static bool ShotBlocked(IEntityManager entMan, EntityUid user, EntityUid gun)
    {
        var shot = new ShotAttemptedEvent { User = user, Used = (gun, entMan.GetComponent<GunComponent>(gun)) };
        entMan.EventBus.RaiseLocalEvent(gun, ref shot);
        if (!shot.Cancelled)
            entMan.EventBus.RaiseLocalEvent(user, ref shot);

        return shot.Cancelled;
    }

    private static int GripperHands(IEntityManager entMan, EntityUid borg)
    {
        return entMan.System<SharedHandsSystem>().EnumerateHeld(borg).Count(held =>
            entMan.HasComponent<HandPlaceholderComponent>(held) || entMan.HasComponent<HandPlaceholderRemoveableComponent>(held));
    }

    private static string? Proto(IEntityManager entMan, EntityUid uid)
    {
        return entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID;
    }
}
