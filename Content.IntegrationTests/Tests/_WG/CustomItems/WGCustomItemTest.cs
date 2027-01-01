#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.CustomItems;
using Content.Server.Database;
using Content.Server.Station.Systems;
using Content.Shared._WG.CustomItems;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Log;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._WG.CustomItems;

/// <summary>Custom item text from the saved profile to the spawned item, and who can read it there.</summary>
[TestFixture]
[TestOf(typeof(WGCustomItemSystem))]
public sealed class WGCustomItemTest
{
    private const string Role = "JobWGCustomItemTester";
    private const string Job = "WGCustomItemTester";
    private const string Suit = "WGCustomItemTestSuit";
    private const string SuitGroup = "WGCustomItemTestSuits";
    private const string ItemName = "Old Faithful";
    private const string ItemText = "Patched at both elbows.";

    [TestPrototypes]
    private const string Prototypes = @"
- type: playTimeTracker
  id: PlayTimeWGCustomItemTester

- type: loadout
  id: WGCustomItemTestSuit
  equipment:
    jumpsuit: ClothingUniformJumpsuitColorGrey

- type: loadout
  id: WGCustomItemTestBag
  equipment:
    back: ClothingBackpack

- type: loadout
  id: WGCustomItemTestPen
  storage:
    back:
    - Pen

- type: loadout
  id: WGCustomItemTestPda
  equipment:
    id: PassengerPDA

- type: loadout
  id: WGCustomItemTestStack
  storage:
    back:
    - SheetSteel1

- type: entity
  id: WGCustomItemTestCaseEntity
  parent: BriefcaseBrown
  components:
  - type: StorageFill
    contents:
    - id: Pen
      amount: 2
    - id: WGCustomItemTestBoxEntity
    - id: SheetSteel1

- type: entity
  id: WGCustomItemTestBoxEntity
  parent: BoxCardboard
  components:
  - type: Item
    size: Tiny
  - type: Storage
    maxItemSize: Tiny # nothing holds more than its own size
  - type: StorageFill
    contents:
    - id: CheapLighter

- type: loadout
  id: WGCustomItemTestCase
  inhand:
  - WGCustomItemTestCaseEntity

- type: loadoutGroup
  id: WGCustomItemTestSuits
  name: generic-unknown
  minLimit: 0
  loadouts:
  - WGCustomItemTestSuit

- type: loadoutGroup
  id: WGCustomItemTestThings
  name: generic-unknown
  minLimit: 0
  maxLimit: 4
  loadouts:
  - WGCustomItemTestBag
  - WGCustomItemTestPen
  - WGCustomItemTestPda
  - WGCustomItemTestStack
  - WGCustomItemTestCase

- type: roleLoadout
  id: JobWGCustomItemTester
  groups:
  - WGCustomItemTestSuits
  - WGCustomItemTestThings

- type: job
  id: WGCustomItemTester
  playTimeTracker: PlayTimeWGCustomItemTester
";

    private static Loadout Pick(string id, string? name = null, string? description = null)
    {
        return new Loadout { Prototype = id, WGCustomName = name, WGCustomDescription = description };
    }

    private static HumanoidCharacterProfile Character(params Loadout[] things)
    {
        var role = new RoleLoadout(Role);
        role.SelectedLoadouts[SuitGroup] = new List<Loadout> { Pick(Suit, ItemName, ItemText) };
        role.SelectedLoadouts["WGCustomItemTestThings"] = things.ToList();
        return HumanoidCharacterProfile.DefaultWithSpecies("Human").WithLoadout(role);
    }

    /// <summary>Bad input is cleaned, text on an item that takes none is dropped, and what is left survives the database.</summary>
    [Test]
    public async Task ProfileRoundTripTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var db = GetDb(server);
        var user = new NetUserId(Guid.NewGuid());
        var old = new NetUserId(Guid.NewGuid());

        HumanoidCharacterProfile valid = default!;
        HumanoidCharacterProfile plain = default!;
        await server.WaitAssertion(() =>
        {
            valid = (HumanoidCharacterProfile) Character(
                    Pick("WGCustomItemTestBag", new string('a', 5000), "[color=red]One\nline[/color]"),
                    Pick("WGCustomItemTestPda", "Captain's PDA"),
                    Pick("WGCustomItemTestStack", "Gold"))
                .Validated(pair.Player!, IoCManager.Instance!);

            var role = new RoleLoadout(Role);
            role.SelectedLoadouts[SuitGroup] = new List<Loadout> { Pick(Suit) };
            plain = (HumanoidCharacterProfile) HumanoidCharacterProfile.DefaultWithSpecies("Human").WithLoadout(role)
                .Validated(pair.Player!, IoCManager.Instance!);
        });

        await db.InitPrefsAsync(user, valid);
        await db.InitPrefsAsync(old, plain);
        var loaded = (HumanoidCharacterProfile) (await db.GetPlayerPreferencesAsync(user))!.Characters.Single().Value;
        var loadedPlain = (HumanoidCharacterProfile) (await db.GetPlayerPreferencesAsync(old))!.Characters.Single().Value;

        foreach (var profile in new[] { valid, loaded })
        {
            var picks = profile.Loadouts[Role].SelectedLoadouts.Values.SelectMany(l => l).ToDictionary(l => l.Prototype.Id);
            Assert.Multiple(() =>
            {
                Assert.That(picks[Suit].WGCustomName, Is.EqualTo(ItemName));
                Assert.That(picks[Suit].WGCustomDescription, Is.EqualTo(ItemText));
                Assert.That(picks["WGCustomItemTestBag"].WGCustomName, Has.Length.EqualTo(WGCustomItemRules.MaxNameLength));
                Assert.That(picks["WGCustomItemTestBag"].WGCustomDescription, Is.EqualTo("One line"));
                Assert.That(picks["WGCustomItemTestPda"].WGCustomName, Is.Null, "a PDA says who someone is");
                Assert.That(picks["WGCustomItemTestStack"].WGCustomName, Is.Null, "stacks merge");
            });
        }

        Assert.That(loadedPlain.Loadouts[Role].SelectedLoadouts[SuitGroup][0].WGCustomName, Is.Null,
            "a row without text loads without any");

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A case and what is inside it are named separately: only items that come in it take text, the text survives the
    /// database, and it lands on every copy of the item it was written for.
    /// </summary>
    [Test]
    public async Task NestedItemsTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var db = GetDb(server);
        var user = new NetUserId(Guid.NewGuid());

        HumanoidCharacterProfile valid = default!;
        await server.WaitAssertion(() =>
        {
            Assert.That(
                WGCustomItemRules.NestedOf(server.ProtoMan.Index<LoadoutPrototype>("WGCustomItemTestCase"), server.ProtoMan, entMan.ComponentFactory)
                    .Select(i => i.Id),
                Is.EqualTo(new[] { "Pen", "WGCustomItemTestBoxEntity", "CheapLighter" }),
                "the steel is a stack, the lighter lies one box deeper");

            var pick = Pick("WGCustomItemTestCase", "The case");
            pick.WGNestedText = new List<WGNestedItemText>
            {
                new() { Item = "Pen", Name = new string('a', 5000) },
                new() { Item = "Crowbar", Name = "Not in there" },
                new() { Item = "SheetSteel1", Name = "Gold" },
                new() { Item = "CheapLighter", Name = "Sparky", Description = "Never lit, twice." },
            };
            valid = (HumanoidCharacterProfile) Character(pick).Validated(pair.Player!, IoCManager.Instance!);
        });

        await db.InitPrefsAsync(user, valid);
        var loaded = (HumanoidCharacterProfile) (await db.GetPlayerPreferencesAsync(user))!.Characters.Single().Value;
        var penName = new string('a', WGCustomItemRules.MaxNameLength);
        foreach (var profile in new[] { valid, loaded })
        {
            var pick = profile.Loadouts[Role].SelectedLoadouts["WGCustomItemTestThings"].Single();
            Assert.That(pick.WGCustomName, Is.EqualTo("The case"));
            Assert.That(pick.WGNestedText?.Select(t => (t.Item.Id, t.Name, t.Description)), Is.EqualTo(new[]
            {
                ("Pen", (string?) penName, (string?) null),
                ("CheapLighter", "Sparky", "Never lit, twice."),
            }));
        }

        await server.WaitAssertion(() =>
        {
            var mob = entMan.System<StationSpawningSystem>()
                .SpawnPlayerMob(map.GridCoords, new ProtoId<JobPrototype>(Job), loaded, station: null);
            var briefcase = entMan.System<SharedHandsSystem>().EnumerateHeld(mob).Single();
            Assert.That(NameOf(briefcase), Is.EqualTo("The case"));

            var inside = Inside(briefcase).ToLookup(i => entMan.GetComponent<MetaDataComponent>(i).EntityPrototype!.ID);
            Assert.Multiple(() =>
            {
                Assert.That(inside["Pen"].Select(NameOf), Is.EqualTo(new[] { penName, penName }), "both pens carry the pen's name");
                Assert.That(inside["SheetSteel1"].Select(NameOf), Is.EqualTo(new string?[] { null }));
                Assert.That(inside["WGCustomItemTestBoxEntity"].Select(NameOf), Is.EqualTo(new string?[] { null }), "the box was given no name");
                Assert.That(inside["WGCustomItemTestBoxEntity"].SelectMany(Inside).Select(NameOf), Is.EqualTo(new[] { "Sparky" }));
            });
            entMan.DeleteEntity(mob);
        });

        await pair.CleanReturnAsync();

        string? NameOf(EntityUid item) => entMan.TryGetComponent(item, out WGCustomItemComponent? custom) ? custom.CustomName : null;

        List<EntityUid> Inside(EntityUid item) =>
            entMan.System<SharedContainerSystem>().GetAllContainers(item).SelectMany(c => c.ContainedEntities).ToList();
    }

    /// <summary>The text shows on the wearer with nothing over the item and their face showing, and never replaces the real name.</summary>
    [Test]
    public async Task ExamineTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var custom = entMan.System<WGCustomItemSystem>();
        var examine = entMan.System<ExamineSystemShared>();
        var inventory = entMan.System<InventorySystem>();

        EntityUid mob = default;
        EntityUid viewer = default;
        EntityUid ghost = default;
        EntityUid suit = default;
        await server.WaitPost(() =>
        {
            mob = entMan.System<StationSpawningSystem>().SpawnPlayerMob(map.GridCoords, new ProtoId<JobPrototype>(Job),
                Character(Pick("WGCustomItemTestBag"), Pick("WGCustomItemTestPen", "Lucky pen")), station: null);
            viewer = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            // A ghost is always in details range, so only the item's own rules can keep text from it.
            ghost = entMan.SpawnAttachedTo("MobObserver", map.GridCoords);
        });
        // Identity names are filled in on a later tick.
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(inventory.TryGetSlotEntity(mob, "jumpsuit", out var worn), Is.True);
            suit = worn!.Value;
            var real = server.ProtoMan.Index<EntityPrototype>("ClothingUniformJumpsuitColorGrey").Name;
            Assert.That(entMan.GetComponent<MetaDataComponent>(suit).EntityName, Is.EqualTo(real), "the item keeps its own name");

            var line = custom.InView(mob).Single();
            Assert.Multiple(() =>
            {
                Assert.That(line.Name, Is.EqualTo(ItemName), "the pen in the bag isn't listed");
                Assert.That(line.Description, Is.EqualTo(ItemText));
                Assert.That(line.Item, Is.EqualTo(real));
                Assert.That(line.WornLines()[0], Does.Contain(real), "the real name shows beside the custom one");
                Assert.That(line.WornLines()[1],
                    Is.EqualTo(Loc.GetString("wg-custom-item-examine-description", ("description", ItemText))),
                    "the description is labelled as the player's");
                Assert.That(Read(suit), Does.Contain(ItemName), "a worn item in view can be read off the item too");
            });

            var vest = entMan.SpawnAttachedTo("ClothingOuterVest", map.GridCoords);
            Assert.That(inventory.TryEquip(mob, vest, "outerClothing", silent: true, force: true));
            Assert.That(custom.InView(mob), Has.Count.EqualTo(1), "a vest leaves the jumpsuit in view");
            Assert.That(inventory.TryUnequip(mob, "outerClothing", silent: true, force: true));

            var coat = entMan.SpawnAttachedTo("ClothingOuterCoatLab", map.GridCoords);
            Assert.That(inventory.TryEquip(mob, coat, "outerClothing", silent: true, force: true));
            Assert.That(custom.InView(mob), Is.Empty, "a closed coat covers the jumpsuit");
            Assert.That(Read(suit), Does.Not.Contain(ItemName), "nor can it be read straight off the item");
            Assert.That(inventory.TryUnequip(mob, "outerClothing", silent: true, force: true));

            var mask = entMan.SpawnAttachedTo("ClothingMaskGas", map.GridCoords);
            Assert.That(inventory.TryEquip(mob, mask, "mask", silent: true, force: true));
            Assert.That(custom.InView(mob), Is.Empty, "a hidden face hides text that could give it away");
            Assert.That(Read(suit), Does.Not.Contain(ItemName), "on the item as well");
            Assert.That(inventory.TryUnequip(mob, "mask", silent: true, force: true));

            var scarf = entMan.SpawnAttachedTo("ClothingNeckScarfStripedRed", map.GridCoords);
            custom.Apply(mob, scarf, "Red Banner", null);
            Assert.That(inventory.TryEquip(mob, scarf, "neck2", silent: true, force: true));
            Assert.That(custom.InView(mob).Select(l => l.Name), Does.Contain("Red Banner"), "the second neck slot shows");
            Assert.That(Read(scarf), Does.Contain("Red Banner"));

            var pen = entMan.SpawnAttachedTo("Pen", map.GridCoords);
            custom.Apply(mob, pen, "Spare pen", null);
            Assert.That(Read(pen), Does.Contain("Spare pen"), "anyone can read it on the floor");
            Assert.That(inventory.TryEquip(mob, pen, "pocket1", silent: true, force: true));
            Assert.That(custom.InView(mob).Select(l => l.Name), Does.Not.Contain("Spare pen"), "a pocket hides it");
            Assert.That(Read(pen), Does.Not.Contain("Spare pen"));

            Assert.That(inventory.TryUnequip(mob, "jumpsuit", silent: true, force: true));
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(viewer, suit, checkActionBlocker: false));
            var text = examine.GetExamineText(suit, viewer).ToString();
            Assert.Multiple(() =>
            {
                Assert.That(text, Does.Contain(ItemName));
                Assert.That(text, Does.Contain(ItemText));
                Assert.That(text, Does.Contain(real));
            });

            custom.Clear(suit, viewer);
            Assert.That(examine.GetExamineText(suit, viewer).ToString(), Does.Not.Contain(ItemName), "staff can clear it");
        });

        await pair.CleanReturnAsync();

        string Read(EntityUid item) => examine.GetExamineText(item, ghost).ToString();
    }

    /// <summary>Every slot a body can have shows its custom items, but for the pockets and the wallet.</summary>
    [Test]
    public async Task EveryShownSlotIsCoveredTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var shown = server.ProtoMan.EnumeratePrototypes<InventoryTemplatePrototype>()
                .SelectMany(t => t.Slots)
                .Select(s => s.Name)
                .Where(n => !n.StartsWith("pocket") && n != "wallet")
                .Distinct();
            Assert.That(shown, Is.SubsetOf(WGCustomItemSystem.VisibleSlots));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A word the server blocks leaves the item plain, however it is split up.</summary>
    [Test]
    public async Task BlockedWordTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var cfg = server.ResolveDependency<IConfigurationManager>();

        await server.WaitAssertion(() =>
        {
            cfg.SetCVar(WGCustomItemCVars.BlockedWords, "scoundrel, bad phrase");
            var custom = entMan.System<WGCustomItemSystem>();
            var mob = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);

            foreach (var (name, kept) in new[] { ("Pen", true), ("The:Sc0undrel!", false), ("A bad  phrase", false), ("Phrase", true) })
            {
                var pen = entMan.SpawnAttachedTo("Pen", map.GridCoords);
                custom.Apply(mob, pen, name, null);
                Assert.That(entMan.HasComponent<WGCustomItemComponent>(pen), Is.EqualTo(kept), name);
            }

            var owner = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var briefcase = entMan.SpawnAttachedTo("WGCustomItemTestCaseEntity", map.GridCoords);
            custom.ApplyNested(owner, new[] { briefcase }, new[] { new WGNestedItemText { Item = "Pen", Name = "scoundrel" } });
            Assert.That(entMan.GetComponent<WGCustomItemOwnerComponent>(owner).Pending, Has.Count.EqualTo(1),
                "a word refused on two pens of a kind is told once");
            Assert.That(entMan.GetComponent<WGCustomItemOwnerComponent>(owner).Pending[0].Refused);

            cfg.SetCVar(WGCustomItemCVars.BlockedWords, WGCustomItemCVars.BlockedWords.DefaultValue);
        });

        await pair.CleanReturnAsync();
    }

    private static ServerDbSqlite GetDb(RobustIntegrationTest.ServerIntegrationInstance server)
    {
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var opsLog = server.ResolveDependency<ILogManager>().GetSawmill("db.ops");
        var builder = new DbContextOptionsBuilder<SqliteServerDbContext>();
        var conn = new SqliteConnection("Data Source=:memory:");
        conn.Open();
        builder.UseSqlite(conn);
        return new ServerDbSqlite(() => builder.Options, true, cfg, true, opsLog);
    }
}
