#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Tests._WG.AdminObserver;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._EinsteinEngines.Language;
using Content.Server._WG.AdminObserver;
using Content.Server.Administration.Commands;
using Content.Server.Atmos.Components;
using Content.Shared._Shitmed.Body.Components;
using Content.Shared._WG.AdminObserver;
using Content.Shared._WG.AdminTech;
using Content.Shared.Antag;
using Content.Shared.Damage.Components;
using Content.Shared.Interaction.Components;
using Content.Shared.Inventory;
using Content.Shared.Overlays;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Content.Shared.Roles;
using Content.Shared.Storage;
using Content.Shared.Tag;
using Content.Shared.Whitelist;
using Robust.Server.Player;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.AdminTech;

/// <summary>The technician's gear: it all exists, the outfits dress a body, and each piece's power comes and goes with it.</summary>
[TestFixture]
[TestOf(typeof(WGAdminGearSystem))]
public sealed class AdminTechGearTest
{
    private static readonly string[] Outfits = { "WGAdminTechBluespace", "WGAdminTechSubspace" };

    [Test]
    public async Task EverythingSpawnsAndBothOutfitsDress()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var inventory = server.System<InventorySystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var ids = server.ProtoMan.EnumeratePrototypes<EntityPrototype>()
                .Where(p => p.ID.StartsWith("WGAdminTech") && !p.Abstract)
                .Select(p => p.ID)
                .ToList();
            Assert.That(ids, Has.Count.GreaterThan(40), "The gear and tools should all be there.");
            foreach (var id in ids)
            {
                Assert.That(entMan.EntityExists(entMan.SpawnAtPosition(id, map.GridCoords)), id);
            }

            foreach (var outfit in Outfits)
            {
                var gear = server.ProtoMan.Index<StartingGearPrototype>(outfit);
                var body = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
                Assert.That(SetOutfitCommand.SetOutfit(body, outfit, entMan), $"{outfit} should dress a body.");
                Assert.Multiple(() =>
                {
                    foreach (var (slot, item) in gear.Equipment)
                    {
                        Assert.That(inventory.TryGetSlotEntity(body, slot, out var worn), $"{outfit}: nothing in {slot}.");
                        Assert.That(entMan.GetComponent<MetaDataComponent>(worn!.Value).EntityPrototype?.ID, Is.EqualTo(item.Id), $"{outfit}: the wrong thing in {slot}.");
                    }
                });
            }
        });

        // The client gets every one of them; a missing sprite state would be logged as an error and fail this.
        await pair.RunTicksSync(30);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EachPowerComesAndGoesWithItsPiece()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var inventory = server.System<InventorySystem>();
        var tags = server.System<TagSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var body = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            Assert.That(SetOutfitCommand.SetOutfit(body, Outfits[0], entMan), "The outfit should dress a body.");

            // slot -> what wearing it gives.
            var powers = new (string Slot, (string Name, Func<bool> Has)[] Given)[]
            {
                ("gloves", new (string, Func<bool>)[]
                {
                    ("BypassInteractionChecks", () => entMan.HasComponent<BypassInteractionChecksComponent>(body)),
                    ("IgnoreUIRange", () => entMan.HasComponent<IgnoreUIRangeComponent>(body)),
                    ("the BypassInteractionRangeChecks tag", () => tags.HasTag(body, "BypassInteractionRangeChecks")),
                    ("the InstantDoAfters tag", () => tags.HasTag(body, "InstantDoAfters")),
                }),
                ("neck", new (string, Func<bool>)[]
                {
                    ("Godmode", () => entMan.HasComponent<GodmodeComponent>(body)),
                }),
                ("mask", new (string, Func<bool>)[]
                {
                    ("BreathingImmunity", () => entMan.HasComponent<BreathingImmunityComponent>(body)),
                    ("PressureImmunity", () => entMan.HasComponent<PressureImmunityComponent>(body)),
                }),
                ("head", new (string, Func<bool>)[]
                {
                    ("UniversalLanguageSpeaker", () => entMan.HasComponent<UniversalLanguageSpeakerComponent>(body)),
                    ("ShowAntagIcons", () => entMan.HasComponent<ShowAntagIconsComponent>(body)),
                    ("ShowSyndicateIcons", () => entMan.HasComponent<ShowSyndicateIconsComponent>(body)),
                }),
                ("jumpsuit", new (string, Func<bool>)[]
                {
                    ("the staff marker", () => entMan.HasComponent<WGStaffMarkerComponent>(body)),
                }),
            };

            Assert.Multiple(() =>
            {
                foreach (var (slot, given) in powers)
                {
                    foreach (var (name, has) in given)
                    {
                        Assert.That(has(), $"Wearing the {slot} piece should give {name}.");
                    }
                }
            });
            Assert.That(entMan.GetComponent<WGStaffMarkerComponent>(body).Label, Is.EqualTo("Staff"), "A body nobody is in is plain Staff.");

            // The uniform comes off last: taking it off drops what is worn over it.
            foreach (var (slot, given) in powers)
            {
                Assert.That(inventory.TryUnequip(body, slot, force: true), $"Could not take off the {slot} piece.");
                Assert.Multiple(() =>
                {
                    foreach (var (name, has) in given)
                    {
                        Assert.That(has(), Is.False, $"Taking off the {slot} piece should take {name} away.");
                    }
                });
            }

            // A power the body had of its own is not taken away with the piece.
            entMan.AddComponent<GodmodeComponent>(body);
            var projector = entMan.SpawnAtPosition("WGAdminTechShieldProjectorBluespace", map.GridCoords);
            Assert.That(inventory.TryEquip(body, projector, "neck", force: true), "The projector should go on.");
            Assert.That(inventory.TryUnequip(body, "neck", force: true), "The projector should come off.");
            Assert.That(entMan.HasComponent<GodmodeComponent>(body), "A power the body had of its own should stay.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A power goes only with the piece that gave it, on every wearing of the same piece, and stays while anything else
    /// worn gives it too.
    /// </summary>
    [Test]
    public async Task APowerGoesWithTheLastPieceThatGivesIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var inventory = server.System<InventorySystem>();
        var map = await WolfmedGameTest.CreateTestMap(pair);

        await server.WaitAssertion(() =>
        {
            EntityUid Wear(EntityUid wearer, string id, string slot)
            {
                var item = entMan.SpawnAtPosition(id, map.GridCoords);
                Assert.That(inventory.TryEquip(wearer, item, slot, force: true), $"{id} should go in {slot}.");
                return item;
            }

            void TakeOff(EntityUid wearer, string slot)
            {
                Assert.That(inventory.TryUnequip(wearer, slot, force: true), $"What is in {slot} should come off.");
            }

            // One projector, worn twice, with a power of the wearer's own in between.
            var body = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            var projector = Wear(body, "WGAdminTechShieldProjectorBluespace", "neck");
            Assert.That(entMan.HasComponent<GodmodeComponent>(body), "The projector gives Godmode.");
            TakeOff(body, "neck");
            Assert.That(entMan.HasComponent<GodmodeComponent>(body), Is.False, "The projector takes back the Godmode it gave.");
            entMan.AddComponent<GodmodeComponent>(body);
            Assert.That(inventory.TryEquip(body, projector, "neck", force: true), "The same projector should go on again.");
            TakeOff(body, "neck");
            Assert.That(entMan.HasComponent<GodmodeComponent>(body), "Godmode the projector did not give this time should stay.");

            // Two projectors, taken off in the order they went on.
            var twice = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            Wear(twice, "WGAdminTechShieldProjectorBluespace", "neck");
            Wear(twice, "WGAdminTechShieldProjectorSubspace", "neck3");
            TakeOff(twice, "neck");
            Assert.That(entMan.HasComponent<GodmodeComponent>(twice), "Godmode should stay while the second projector is worn.");
            TakeOff(twice, "neck3");
            Assert.That(entMan.HasComponent<GodmodeComponent>(twice), Is.False, "Godmode should go with the last projector.");

            // The same between staff gear and an item of the game's own.
            var suited = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            Wear(suited, "ClothingOuterExosuitAurora", "outerClothing");
            Wear(suited, "WGAdminTechMaskBluespace", "mask");
            TakeOff(suited, "outerClothing");
            Assert.That(entMan.HasComponent<PressureImmunityComponent>(suited), "Pressure immunity should stay while the mask is worn.");
            TakeOff(suited, "mask");
            Assert.That(entMan.HasComponent<PressureImmunityComponent>(suited), Is.False, "Pressure immunity should go with the mask.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The headset carries every channel there is, but for those no headset can use.</summary>
    [Test]
    public async Task TheHeadsetHasEveryChannel()
    {
        // A new channel goes on the headset (WGAdminTechHeadsetBase), or here with the reason it can't.
        var unusable = new[]
        {
            "WGCompany", // given to a member's body; the company system refuses it from a radio
            "WGCompanyCommand", // as WGCompany
            "WGCrew", // given to a crew member's body; the crew system refuses it from a radio
            "CorticalBorer", // borers speak over the collective mind of that name, and nothing uses the channel
        };

        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var all = server.ProtoMan.EnumeratePrototypes<RadioChannelPrototype>().Select(c => c.ID).ToList();
            Assert.Multiple(() =>
            {
                foreach (var id in new[] { "WGAdminTechHeadsetBluespace", "WGAdminTechHeadsetSubspace" })
                {
                    var headset = entMan.SpawnAtPosition(id, map.GridCoords);
                    var holder = entMan.GetComponent<EncryptionKeyHolderComponent>(headset);
                    Assert.That(all.Except(holder.Channels), Is.EquivalentTo(unusable), $"{id}: the channels it lacks should be the unusable ones.");
                    Assert.That(holder.KeyContainer.ContainedEntities, Has.Count.LessThanOrEqualTo(holder.KeySlots), $"{id}: its keys should fit.");
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The uniform's marker names its wearer's player only while they are in the body; manifesting keeps its own.</summary>
    [Test]
    public async Task TheUniformReadsStaffOnceItsPlayerLeaves()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var players = server.ResolveDependency<IPlayerManager>();
        var inventory = server.System<InventorySystem>();
        var store = server.System<WGAdminObserverStore>();
        var map = await WolfmedGameTest.CreateTestMap(pair);
        var session = await AdminKitFixture.Admin(pair);
        await server.WaitPost(() => store.Change(session, data => data.Marker.Wording = WGMarkerWording.Name));
        var body = await AdminKitFixture.Living(pair, map.GridCoords);

        await server.WaitAssertion(() =>
        {
            var uniform = entMan.SpawnAtPosition("WGAdminTechUniformBluespace", map.GridCoords);
            Assert.That(inventory.TryEquip(body, uniform, "jumpsuit", force: true), "The uniform should go on.");
            var marker = entMan.GetComponent<WGStaffMarkerComponent>(body);
            Assert.That(marker.Label, Is.EqualTo(session.Name), "The marker should read as the admin chose.");
            Assert.That(marker.Host, "The marker should have the admin's sigil.");

            players.SetAttachedEntity(session, null);
            Assert.Multiple(() =>
            {
                Assert.That(marker.Label, Is.EqualTo("Staff"), "With its player gone the uniform should read as one nobody is in.");
                Assert.That(marker.Host, Is.False, "With its player gone the uniform should lose their sigil.");
            });

            players.SetAttachedEntity(session, body);
            Assert.That(marker.Label, Is.EqualTo(session.Name), "The marker should name the player again once they are back.");
        });

        var observer = await AdminKitFixture.Enter(pair, session, map.GridCoords);
        await server.WaitAssertion(() =>
        {
            var manifest = server.System<WGManifestSystem>();
            Assert.That(manifest.TryManifest(session, null, out var message), $"The observer should manifest: {message}");
            var marker = entMan.GetComponent<WGStaffMarkerComponent>(observer);
            Assert.That(marker.Label, Is.EqualTo(session.Name), "The manifested marker should read as the admin chose.");
            players.SetAttachedEntity(session, null);
            Assert.That(marker.Label, Is.EqualTo(session.Name), "The marker of manifesting should stay as it was.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The ID hangs on the jumpsuit: a stranger can't get at a locked one by taking the jumpsuit.</summary>
    [Test]
    public async Task ALockedIdHoldsTheJumpsuitOn()
    {
        const string jumpsuit = "ClothingUniformJumpsuitColorGrey";
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var inventory = server.System<InventorySystem>();
        var map = await WolfmedGameTest.CreateTestMap(pair);
        await AdminKitFixture.Admin(pair);
        var admin = await AdminKitFixture.Living(pair, map.GridCoords);

        await server.WaitAssertion(() =>
        {
            EntityUid Dressed(string id)
            {
                var wearer = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
                Assert.That(inventory.TryEquip(wearer, entMan.SpawnAtPosition(jumpsuit, map.GridCoords), "jumpsuit", force: true), "The jumpsuit should go on.");
                Assert.That(inventory.TryEquip(wearer, entMan.SpawnAtPosition(id, map.GridCoords), "id", force: true), $"{id} should go on.");
                return wearer;
            }

            var stranger = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            var staff = Dressed("WGAdminTechIdBluespace");
            Assert.Multiple(() =>
            {
                Assert.That(inventory.CanUnequip(stranger, staff, "jumpsuit", out var reason), Is.False, "A stranger should not get the jumpsuit off.");
                Assert.That(reason, Is.EqualTo("wg-admin-gear-strip-blocked"), "The refusal should be the locked gear's own.");
                Assert.That(inventory.TryUnequip(stranger, staff, "jumpsuit", silent: true), Is.False, "Trying it should do nothing.");
                Assert.That(inventory.TryGetSlotEntity(staff, "id", out _), "The staff ID should still be worn.");
                Assert.That(inventory.CanUnequip(admin, staff, "jumpsuit", out _), "An admin can take the jumpsuit off.");
                Assert.That(inventory.CanUnequip(staff, staff, "jumpsuit", out _), "The wearer can take the jumpsuit off.");
            });
            Assert.That(inventory.TryUnequip(stranger, staff, "jumpsuit", silent: true, force: true), "A forced removal goes through.");
            Assert.That(inventory.TryGetSlotEntity(staff, "id", out _), Is.False, "A forced removal takes the ID with it.");

            var player = Dressed("PassengerIDCard");
            Assert.That(inventory.TryUnequip(stranger, player, "jumpsuit", silent: true), "An ordinary jumpsuit comes off.");
            Assert.That(inventory.TryGetSlotEntity(player, "id", out _), Is.False, "An ordinary ID drops with the jumpsuit.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OnlyTheWearerOrAnAdminTakesItOff()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var inventory = server.System<InventorySystem>();
        var map = await pair.CreateTestMap();
        await AdminKitFixture.Admin(pair);
        var admin = await AdminKitFixture.Living(pair, map.GridCoords);

        await server.WaitAssertion(() =>
        {
            var wearer = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            var stranger = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            Assert.That(SetOutfitCommand.SetOutfit(wearer, Outfits[1], entMan), "The outfit should dress a body.");

            Assert.Multiple(() =>
            {
                Assert.That(inventory.CanUnequip(stranger, wearer, "gloves", out var reason), Is.False, "A player cannot strip staff gear.");
                Assert.That(reason, Is.EqualTo("wg-admin-gear-strip-blocked"), "The gear should say why.");
                Assert.That(inventory.CanUnequip(wearer, wearer, "gloves", out _), "The wearer takes their own gear off.");
                Assert.That(inventory.CanUnequip(admin, wearer, "gloves", out _), "An admin can take it off them.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Nothing staff carry can be kept between rounds, and only what is worn as gear is locked on.</summary>
    [Test]
    public async Task NoDepositBoxTakesIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var whitelist = server.System<EntityWhitelistSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var box = entMan.SpawnAtPosition("SafetyDepositBoxLarge", map.GridCoords);
            var refused = entMan.GetComponent<StorageComponent>(box).Blacklist;
            Assert.Multiple(() =>
            {
                foreach (var proto in server.ProtoMan.EnumeratePrototypes<EntityPrototype>())
                {
                    if (proto.Abstract || !proto.ID.StartsWith("WGAdminTech") && !proto.ID.StartsWith("WGAdminKitPouch"))
                        continue;

                    var item = entMan.SpawnAtPosition(proto.ID, map.GridCoords);
                    Assert.That(whitelist.IsBlacklistPass(refused, item), Is.True, $"A deposit box should refuse {proto.ID}.");
                    entMan.DeleteEntity(item);
                }
            });

            // The satchels' own fills: the administrative tools in them are refused as well once taken out.
            foreach (var (satchel, tools) in new[] { ("WGAdminTechSatchelBluespace", 1), ("WGAdminTechSatchelSubspace", 2) })
            {
                var found = new List<string>();
                foreach (var stored in entMan.GetComponent<StorageComponent>(entMan.SpawnAtPosition(satchel, map.GridCoords)).StoredItems.Keys)
                {
                    var id = entMan.GetComponent<MetaDataComponent>(stored).EntityPrototype!.ID;
                    if (!server.ProtoMan.EnumerateAllParents<EntityPrototype>(id, includeSelf: true)
                            .Any(p => p.id is "RCDExperimental" or "AdminHypo"))
                        continue;

                    found.Add(id);
                    Assert.That(whitelist.IsBlacklistPass(refused, stored), Is.True, $"A deposit box should refuse the {id} of {satchel}.");
                }

                Assert.That(found, Has.Count.EqualTo(tools), $"{satchel} should hold its administrative tools, but has: {string.Join(", ", found)}.");
            }

            var carbine = entMan.SpawnAtPosition("WGAdminTechCarbine", map.GridCoords);
            Assert.That(entMan.GetComponent<WGAdminGearComponent>(carbine).Locked, Is.False, "A tool handed to a player should come off like any other.");
        });

        await pair.CleanReturnAsync();
    }
}
