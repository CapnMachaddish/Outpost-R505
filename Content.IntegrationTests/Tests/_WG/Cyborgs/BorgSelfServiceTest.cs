#nullable enable
using System.IO;
using System.Linq;
using Content.Server._WG.Cyborgs;
using Content.Server.Silicons.Borgs;
using Content.Server.Stack;
using Content.Shared._Common.Consent;
using Content.Shared._Goobstation.CCVars;
using Content.Shared._NF.Interaction.Components;
using Content.Shared._NF.Interaction.Systems;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Silicons.Borgs;
using Content.Shared._WG.Cyborgs;
using Content.Shared.Access;
using Content.Shared.Access.Systems;
using Content.Shared.CartridgeLoader;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Lock;
using Content.Shared.Mech.Components;
using Content.Shared.Mech.EntitySystems;
using Content.Shared.Silicons.Borgs;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Tiles;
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
using Robust.Shared.Prototypes;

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
    private const string Gripper = "WGBorgModuleGripper";
    private const string Construction = "BorgModuleConstruction";
    private const string AdvancedTool = "BorgModuleAdvancedTool";
    private const string Spare = "BorgModuleGPS";
    private const string Jetpack = "BorgModuleJetpack";
    private const string Extinguisher = "BorgModuleFireExtinguisher";
    private const string FuelCan = "JerryCan";
    private const string Tile = "FloorTileItemSteel";
    private const string OldTile = "WGFloorTileItemSteelBorg";
    private const string OldItems = "nf-droppable-items";
    private const string OldPlaceholders = "nf-item-placeholders";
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

    /// <summary>
    /// With its panel open and five seconds to spare, a cyborg swaps its own cell and adds a module. The old cell ends up in
    /// the hand the new one came from.
    /// </summary>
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
        EntityUid old = default;
        EntityUid gripper = default;
        string? hand = null;

        await server.WaitAssertion(() =>
        {
            borg = SpawnBorg(entMan, map);
            old = containers.GetContainer(borg, "cell_slot").ContainedEntities.Single();
            gripper = Select(entMan, borg, Gripper);
            Assert.That(hands.TryDrop(borg, Held(entMan, borg, Gripped)), "The cyborg could not empty its gripper hand.");

            cell = entMan.SpawnAttachedTo(NewCell, map.GridCoords);
            Grip(entMan, borg, cell);
            Assert.That(hands.IsHolding(borg, cell, out var held), "The gripper hand should take a power cell.");
            hand = held!.Name;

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
            Assert.That(entMan.GetComponent<BorgChassisComponent>(borg).SelectedModule, Is.EqualTo(gripper), "The cyborg did not take its gripper module out again.");
            Assert.That(hands.IsHolding(borg, old, out var held) && held.Name == hand, "The old cell is not in the hand the new one came from.");
            Assert.That(GripperHands(entMan, borg), Is.EqualTo(4), "The cyborg lost a gripper hand.");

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

    /// <summary>A module opens on its first built-in tool, not on a gripper hand, unless that holds its main item.</summary>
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
            Install(entMan, map, borg, Extinguisher);
            foreach (var (module, item) in new[] { (Tool, FirstTool), (Construction, FirstMaterial), (Extinguisher, "FireExtinguisher") })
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
            var module = Select(entMan, borg, Gripper);
            var gripper = entMan.GetComponent<DroppableBorgModuleComponent>(module);
            var stowed = entMan.System<SharedContainerSystem>().GetContainer(module, gripper.ContainerId);

            // Destroyed while put away.
            borgs.UnselectModule(borg);
            entMan.DeleteEntity(stowed.ContainedEntities.Single(e => Proto(entMan, e) == Gripped));
            borgs.SelectModule(borg, module);
            Assert.That(GripperHands(entMan, borg), Is.EqualTo(gripper.Items.Count), "The cyborg lost a gripper hand with its item.");
            Assert.That(entMan.System<SharedHandsSystem>().EnumerateHeld(borg).Count(entMan.HasComponent<HandPlaceholderComponent>), Is.EqualTo(1));

            // Saved before the module had this hand: neither the item nor its placeholder is there.
            borgs.UnselectModule(borg);
            var blank = stowed.ContainedEntities.Single(entMan.HasComponent<HandPlaceholderComponent>);
            entMan.DeleteEntity(blank);
            borgs.SelectModule(borg, module);
            Assert.That(GripperHands(entMan, borg), Is.EqualTo(gripper.Items.Count), "The module was not given its new hand.");
            Assert.That(Held(entMan, borg, Gripped).IsValid());

            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The gripper module's loose hands take sealed loot, mech gear, harpoons, cartridges, reactor parts, vehicle keys, deposit boxes, fuel rods and modules.</summary>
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
    [TestCase("RMCVehicleKey")]
    [TestCase("VehicleKeySecway")]
    [TestCase("WGHeavyVehicleLicence")]
    [TestCase("SafetyDepositBoxSmall")]
    [TestCase("SafetyDepositBoxMedium")]
    [TestCase("SafetyDepositBoxLarge")]
    [TestCase("HandLabeler")]
    [TestCase("FuelPlasma")]
    [TestCase("FuelUranium")]
    [TestCase("FuelBananium")]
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
            Select(entMan, borg, Gripper);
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
            Select(entMan, borg, Gripper);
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
            Select(entMan, borg, Gripper);
            Assert.That(hands.TryDrop(borg, Held(entMan, borg, Gripped)));
            Assert.That(hands.TryDrop(borg, Held(entMan, borg, FuelCan)));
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
            Select(entMan, borg, Gripper);
            var cell = Held(entMan, borg, Gripped);
            var placeholder = entMan.GetComponent<HandPlaceholderRemoveableComponent>(cell).Placeholder;
            entMan.System<HandPlaceholderSystem>().WgUpdate(placeholder,
                new DroppableBorgItem { Id = Gripped, Whitelist = new EntityWhitelist { Components = new[] { "PowerCell" } } });

            Select(entMan, borg, Gripper);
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

            var module = entMan.SpawnAttachedTo(Gripper, map.GridCoords);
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

    /// <summary>A cyborg empties the part exchanger it can't take parts out of by hand, and it takes a moment.</summary>
    [Test]
    public async Task EmptiesPartExchangerTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;
        EntityUid borg = default;
        EntityUid part = default;
        BaseContainer parts = default!;

        await server.WaitAssertion(() =>
        {
            borg = SpawnBorg(entMan, map);
            Select(entMan, borg, Construction);

            var exchanger = Held(entMan, borg, Exchanger);
            parts = entMan.GetComponent<StorageComponent>(exchanger).Container;
            part = entMan.SpawnAttachedTo(Part, map.GridCoords);
            Assert.That(entMan.System<SharedContainerSystem>().Insert(part, parts));

            entMan.System<SharedVerbSystem>().GetLocalVerbs(exchanger, borg, typeof(AlternativeVerb))
                .Single(v => v.Text == Loc.GetString("dump-verb-name")).Act!();
            Assert.That(parts.Contains(part), "The part exchanger emptied at once.");
        });
        await pair.RunSeconds(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(parts.ContainedEntities, Is.Empty, "The part exchanger kept its parts.");
            Assert.That(entMan.EntityExists(part));

            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A tool module saved with gripper hands gives back what a player left in them. A card with access replaces the
    /// cyborg's unused one; any other card is put down, and the cyborg can pick it up.
    /// </summary>
    [Test]
    [TestCase(true)]
    [TestCase(false)]
    public async Task OldToolModuleGivesItemsBackTest(bool used)
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var containers = entMan.System<SharedContainerSystem>();
            var hands = entMan.System<SharedHandsSystem>();
            var cards = entMan.System<WGBorgIdCardSystem>();
            var borg = SpawnBorg(entMan, map);
            entMan.System<BorgSystem>().InstallAllModules(borg);
            Assert.That(cards.TryGetCard(borg, out var own));

            var module = entMan.SpawnAttachedTo(Tool, map.GridCoords);
            var items = containers.EnsureContainer<Container>(module, OldItems);
            var placeholders = containers.EnsureContainer<Container>(module, OldPlaceholders);
            var card = StowOld(entMan, map, items, placeholders, Card);
            if (used)
                entMan.System<SharedAccessSystem>().TrySetTags(card, new ProtoId<AccessLevelPrototype>[] { "Medical" });

            var steel = StowOld(entMan, map, items, placeholders, Material);
            // The third hand was empty: its placeholder is stowed in place of an item.
            var cell = StowOld(entMan, map, items, placeholders, Gripped);
            var empty = entMan.GetComponent<HandPlaceholderRemoveableComponent>(cell).Placeholder;
            entMan.DeleteEntity(cell);
            Assert.That(containers.Insert(empty, items, force: true));

            entMan.System<BorgSystem>().InsertModule((borg, entMan.GetComponent<BorgChassisComponent>(borg)), module);
            entMan.System<BorgSystem>().InstallAllModules(borg);

            foreach (var item in used ? new[] { steel } : new[] { card, steel })
            {
                Assert.That(entMan.EntityExists(item), "The old module destroyed what was in it.");
                Assert.That(containers.IsEntityInContainer(item), Is.False, "The old module kept what was in it.");
                Assert.That(entMan.HasComponent<HandPlaceholderRemoveableComponent>(item), Is.False);
            }

            Assert.That(items.ContainedEntities, Is.Empty);
            Assert.That(placeholders.ContainedEntities, Is.Empty);
            Assert.That(cards.TryGetCard(borg, out var now));
            Assert.That(now, Is.EqualTo(used ? card : own), used ? "The used card did not become the cyborg's own." : "The cyborg lost its own card.");
            Assert.That(entMan.EntityExists(own), Is.EqualTo(!used), "The unused card should go only when a used one replaces it.");

            Select(entMan, borg, Gripper);
            Assert.That(GripperHands(entMan, borg), Is.EqualTo(4));
            Assert.That(hands.IsHolding(borg, now), "The cyborg's card is not in its gripper hand.");
            Assert.That(hands.TryDrop(borg, now));
            Grip(entMan, borg, card);
            Assert.That(hands.IsHolding(borg, card), "The cyborg could not pick the old card up.");

            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A cyborg saved before the gripper module, with no free slot, is given one that takes over its used ID card. It gets
    /// one only once. If the chassis refuses the module, the card stays in the chassis for the next one.
    /// </summary>
    [Test]
    [TestCase(true)]
    [TestCase(false)]
    public async Task SavedCyborgGetsGripperTest(bool fits)
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var containers = entMan.System<SharedContainerSystem>();
            var borgs = entMan.System<BorgSystem>();
            var cards = entMan.System<WGBorgIdCardSystem>();
            var borg = SpawnBorg(entMan, map);
            var chassis = entMan.GetComponent<BorgChassisComponent>(borg);
            foreach (var module in chassis.ModuleContainer.ContainedEntities.Where(m => Proto(entMan, m) is Tool or Gripper).ToArray())
            {
                Assert.That(containers.Remove(module, chassis.ModuleContainer));
                entMan.DeleteEntity(module);
            }

            var slots = chassis.ModuleContainer.ContainedEntities.Count + 1;
            borgs.SetMaxModules((borg, chassis), slots);
            if (!fits)
                borgs.SetModuleWhitelist((borg, chassis), new EntityWhitelist { Components = new[] { "PowerCell" } });

            var (old, card, steel) = OldToolModule(entMan, map);
            var issued = entMan.Count<WGBorgIdCardComponent>();
            borgs.InsertModule((borg, chassis), old);
            borgs.InstallAllModules(borg);

            Assert.That(Grippers(), Is.EqualTo(fits ? 1 : 0));
            Assert.That(chassis.MaxModules, Is.EqualTo(fits ? slots + 1 : slots));
            AssertCard(inChassis: !fits);
            Assert.That(entMan.EntityExists(steel) && !containers.IsEntityInContainer(steel), "The old module's steel was not put down.");

            if (!fits)
            {
                borgs.SetModuleWhitelist((borg, chassis), null);
                Install(entMan, map, borg, Gripper);
                borgs.InstallAllModules(borg);
                AssertCard(inChassis: false);
            }

            Select(entMan, borg, Gripper);
            Assert.That(entMan.System<SharedHandsSystem>().IsHolding(borg, card), "The cyborg's card is not in its gripper hand.");
            Assert.That(GripperHands(entMan, borg), Is.EqualTo(4));

            // Installed again without the gripper module, the emptied old module brings no other.
            var gripper = chassis.ModuleContainer.ContainedEntities.Single(m => Proto(entMan, m) == Gripper);
            var max = chassis.MaxModules;
            borgs.DisableAllModules(borg);
            Assert.That(containers.Remove(gripper, chassis.ModuleContainer));
            borgs.InstallAllModules(borg);
            Assert.That(Grippers(), Is.Zero, "The old module gave the cyborg a second gripper module.");
            Assert.That(chassis.MaxModules, Is.EqualTo(max));

            entMan.DeleteEntity(gripper);
            entMan.DeleteEntity(borg);
            return;

            int Grippers() => chassis.ModuleContainer.ContainedEntities.Count(m => Proto(entMan, m) == Gripper);

            void AssertCard(bool inChassis)
            {
                Assert.That(cards.TryGetCard(borg, out var own) && own == card, "The cyborg lost its card.");
                Assert.That(entMan.System<SharedAccessSystem>().TryGetTags(card)?.Count(), Is.EqualTo(1), "The card lost its access.");
                Assert.That(entMan.HasComponent<ShuttleDeedComponent>(card), "The card lost its deed.");
                Assert.That(containers.GetContainer(borg, WGBorgIdCardSystem.ContainerId).ContainedEntities, Has.Count.EqualTo(inChassis ? 1 : 0));
                Assert.That(entMan.Count<WGBorgIdCardComponent>(), Is.EqualTo(issued), "The cyborg was left a second card.");
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The two loose hands take the same items, but an empty one doesn't take what the other holds.</summary>
    [Test]
    public async Task LooseHandLeavesTheOtherAloneTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var hands = entMan.System<SharedHandsSystem>();
            var borgs = entMan.System<BorgSystem>();
            var borg = SpawnBorg(entMan, map);
            var module = Select(entMan, borg, Gripper);
            Assert.That(hands.TryDrop(borg, Held(entMan, borg, Gripped)));

            var can = Held(entMan, borg, FuelCan);
            Assert.That(hands.IsHolding(borg, can, out var before));
            var name = before!.Name;
            Grip(entMan, borg, can);
            Assert.That(hands.IsHolding(borg, can, out var after) && after.Name == name, "The empty hand took the item out of the other.");

            borgs.UnselectModule(borg);
            borgs.SelectModule(borg, module);
            Assert.That(hands.IsHolding(borg, can), "The item was dropped at a module switch.");
            Assert.That(GripperHands(entMan, borg), Is.EqualTo(4));

            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A used construction module from before it had an RPED and a tile hand gets both. Its machine part is put down and
    /// its old tile stack is taken out, except for the tiles a player added.
    /// </summary>
    [Test]
    public async Task OldConstructionModuleIsUpdatedTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var containers = entMan.System<SharedContainerSystem>();
            var borgs = entMan.System<BorgSystem>();
            var borg = SpawnBorg(entMan, map);
            var module = Select(entMan, borg, Construction);
            borgs.UnselectModule(borg);

            var provided = entMan.GetComponent<ItemBorgModuleComponent>(module).ProvidedContainer;
            entMan.DeleteEntity(provided.ContainedEntities.Single(e => Proto(entMan, e) == Exchanger));
            var oldTile = entMan.SpawnAttachedTo(OldTile, map.GridCoords);
            entMan.System<StackSystem>().SetCount(oldTile, 20);
            Assert.That(containers.Insert(oldTile, provided));

            var gripper = entMan.GetComponent<DroppableBorgModuleComponent>(module);
            var items = containers.GetContainer(module, gripper.ContainerId);
            var placeholders = containers.GetContainer(module, gripper.PlaceholderContainerId);
            var tile = items.ContainedEntities.Single(e => Proto(entMan, e) == Tile);
            entMan.DeleteEntity(entMan.GetComponent<HandPlaceholderRemoveableComponent>(tile).Placeholder);
            entMan.DeleteEntity(tile);
            var part = StowOld(entMan, map, items, placeholders, Part);

            borgs.SelectModule(borg, module);
            Assert.That(Held(entMan, borg, Exchanger).IsValid());
            Assert.That(Held(entMan, borg, Tile).IsValid());
            Assert.That(entMan.EntityExists(oldTile), Is.False, "The old tile stack is still in the module.");
            Assert.That(entMan.EntityExists(part) && !containers.IsEntityInContainer(part), "The machine part was not put down.");
            Assert.That(entMan.System<SharedHandsSystem>().EnumerateHeld(borg).Count(), Is.EqualTo(13));

            var loose = 0;
            var stacks = entMan.EntityQueryEnumerator<FloorTileComponent, StackComponent>();
            while (stacks.MoveNext(out var uid, out _, out var stack))
            {
                if (entMan.GetComponent<TransformComponent>(uid).ParentUid == map.Grid.Owner)
                    loose += stack.Count;
            }

            Assert.That(loose, Is.EqualTo(5), "The tiles added past the issued 15 were not put down.");

            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An advanced tool module saved with an RPED puts down the parts in it.</summary>
    [Test]
    public async Task OldExchangerIsEmptiedTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var containers = entMan.System<SharedContainerSystem>();
            var borg = SpawnBorg(entMan, map);
            Install(entMan, map, borg, AdvancedTool);
            var module = Select(entMan, borg, AdvancedTool);
            entMan.System<BorgSystem>().UnselectModule(borg);

            var exchanger = entMan.SpawnAttachedTo(Exchanger, map.GridCoords);
            var part = entMan.SpawnAttachedTo(Part, map.GridCoords);
            Assert.That(containers.Insert(part, entMan.GetComponent<StorageComponent>(exchanger).Container));
            Assert.That(containers.Insert(exchanger, entMan.GetComponent<ItemBorgModuleComponent>(module).ProvidedContainer));

            Select(entMan, borg, AdvancedTool);
            Assert.That(entMan.EntityExists(exchanger), Is.False, "The advanced tool module kept its RPED.");
            Assert.That(entMan.EntityExists(part) && !containers.IsEntityInContainer(part), "The parts went with the RPED.");

            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Every type with a tool module starts with the gripper module, and none starts with a second GPS.</summary>
    [Test]
    public async Task StartingModulesTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var type in server.ProtoMan.EnumeratePrototypes<BorgTypePrototype>())
                {
                    var modules = type.DefaultModules.Select(m => m.Id).ToArray();
                    if (modules.Contains(Tool))
                        Assert.That(modules, Does.Contain(Gripper), $"{type.ID} starts without a gripper module.");

                    if (modules.Contains(Jetpack))
                        Assert.That(modules, Does.Not.Contain(Spare), $"{type.ID} starts with two sets of GPS items.");
                }
            });

            var borg = SpawnBorg(entMan, map);
            foreach (var (module, count) in new[] { (Tool, 8), (Gripper, 4), (Construction, 13) })
            {
                Select(entMan, borg, module);
                Assert.That(entMan.System<SharedHandsSystem>().EnumerateHeld(borg).Count(), Is.EqualTo(count), $"{module} has the wrong number of hands.");
            }

            var chassis = entMan.GetComponent<BorgChassisComponent>(borg);
            Assert.That(chassis.MaxModules - chassis.ModuleContainer.Count, Is.EqualTo(5), "The gripper module took a spare slot.");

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

    private static void Install(IEntityManager entMan, TestMapData map, EntityUid borg, string module)
    {
        entMan.System<BorgSystem>().InsertModule((borg, entMan.GetComponent<BorgChassisComponent>(borg)), entMan.SpawnAttachedTo(module, map.GridCoords));
    }

    /// <summary>Stows an item with a placeholder for its hand, as a module saved on a ship holds one.</summary>
    private static EntityUid StowOld(IEntityManager entMan, TestMapData map, BaseContainer items, BaseContainer placeholders, string proto)
    {
        var item = entMan.SpawnAttachedTo(proto, map.GridCoords);
        Assert.That(entMan.System<SharedContainerSystem>().Insert(item, items));
        entMan.System<HandPlaceholderSystem>().SpawnPlaceholder(placeholders, item, proto, new EntityWhitelist());
        return item;
    }

    /// <summary>A tool module as saved before the gripper module, with a deed and access on the ID card in its hand.</summary>
    private static (EntityUid Module, EntityUid Card, EntityUid Steel) OldToolModule(IEntityManager entMan, TestMapData map)
    {
        var containers = entMan.System<SharedContainerSystem>();
        var module = entMan.SpawnAttachedTo(Tool, map.GridCoords);
        var items = containers.EnsureContainer<Container>(module, OldItems);
        var placeholders = containers.EnsureContainer<Container>(module, OldPlaceholders);
        var card = StowOld(entMan, map, items, placeholders, Card);
        entMan.EnsureComponent<ShuttleDeedComponent>(card);
        entMan.System<SharedAccessSystem>().TrySetTags(card, new ProtoId<AccessLevelPrototype>[] { "Medical" });
        return (module, card, StowOld(entMan, map, items, placeholders, Material));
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
