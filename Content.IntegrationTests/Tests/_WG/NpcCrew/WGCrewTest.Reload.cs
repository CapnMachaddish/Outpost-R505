#nullable enable
using System.Numerics;
using System.Collections.Generic;
using System.Linq;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged;
using Content.Shared.Weapons.Ranged.Components;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.Numob;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server.NPC.HTN;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Storage;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.NpcCrew;

public sealed partial class WGCrewTest
{
    /// <summary>
    /// Numob's reload as its operators run it on a crewman: load ammo he carries into the drawn gun and ready it, or
    /// stow a dry gun (the crew's holster, which draws the next loaded weapon). True when the gun was loaded.
    /// </summary>
    private bool NumobReload(EntityUid crew)
    {
        var inventory = Server.System<MobInventorySystem>();
        var weapons = Server.System<Content.Server._WG.Numob.MobInventorySystem>();
        var gun = SEntMan.GetComponent<MobInventoryComponent>(crew).Drawn!.Value;
        if (inventory.TryFindAmmo(crew, gun, out var item))
        {
            return (item == gun || inventory.Load((crew, SEntMan.GetComponent<MobInventoryComponent>(crew)), gun, item))
                && weapons.TryReady(crew);
        }

        if (inventory.CanStowGun(crew))
            inventory.StowGun(crew);
        return false;
    }

    /// <summary>A loaded magazine with an empty chamber is racked and can supply a real shot.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task CrewChambersLoadedGun(bool marine)
    {
        var deck = await CreateDeck(new Vector2(6, 0), 5, gravity: true);
        await Server.WaitAssertion(() =>
        {
            var mob = Server.System<WGCrewSystem>().SpawnCrewman(marine ? WGCrewRoles.Marine : WGCrewRoles.Deckhand,
                new EntityCoordinates(deck, new Vector2(2.5f)), "chamber")!.Value;
            SEntMan.GetComponent<HTNComponent>(mob).Enabled = false;
            var weapons = Server.System<Content.Server._WG.Numob.MobInventorySystem>();
            weapons.TryDraw(mob);
            var gun = SEntMan.GetComponent<MobInventoryComponent>(mob).Drawn!.Value;
            var slots = Server.System<ItemSlotsSystem>();
            if (slots.TryEject(gun, "gun_chamber", null, out var round))
                SEntMan.DeleteEntity(round.Value);
            Assert.That(Server.System<MobInventorySystem>().GetAmmo(gun), Is.GreaterThan(0));
            Assert.That(weapons.TryReady(mob), Is.True);
            var shot = new TakeAmmoEvent(1, new List<(EntityUid? Entity, IShootable Shootable)>(),
                SEntMan.GetComponent<TransformComponent>(mob).Coordinates, mob);
            SEntMan.EventBus.RaiseLocalEvent(gun, shot);
            Assert.That(shot.Ammo.Count, Is.EqualTo(1), "Loaded crew guns must fire rather than merely report magazine rounds.");
        });
    }

    /// <summary>A spent case left in the chamber counts as no round; readying the gun racks it out for a live one.</summary>
    [Test]
    public async Task CrewRacksSpentChamber()
    {
        var deck = await CreateDeck(new Vector2(6, 0), 5, gravity: true);
        await Server.WaitAssertion(() =>
        {
            var mob = Server.System<WGCrewSystem>().SpawnCrewman(WGCrewRoles.Marine,
                new EntityCoordinates(deck, new Vector2(2.5f)), "spent")!.Value;
            SEntMan.GetComponent<HTNComponent>(mob).Enabled = false;
            var weapons = Server.System<Content.Server._WG.Numob.MobInventorySystem>();
            var guns = Server.System<MobInventorySystem>();
            Assert.That(weapons.TryDraw(mob), Is.True);
            var gun = SEntMan.GetComponent<MobInventoryComponent>(mob).Drawn!.Value;
            Assert.That(Server.System<ItemSlotsSystem>().TryGetSlot(gun, "gun_chamber", out var chamber) && chamber.Item is { },
                Is.True, "Precondition: a round in the chamber.");
            var count = new GetAmmoCountEvent();
            SEntMan.EventBus.RaiseLocalEvent(gun, ref count);
            Assert.That(count.Count, Is.GreaterThan(1), "Precondition: rounds in the magazine.");
            var spent = chamber!.Item!.Value;
            SEntMan.GetComponent<CartridgeAmmoComponent>(spent).Spent = true;

            Assert.That(guns.GetAmmo(gun), Is.EqualTo(count.Count - 1), "The spent case counted as a round.");
            Assert.That(guns.IsEmpty(gun), Is.True, "A spent chamber needs racking before the gun fires.");
            Assert.That(weapons.TryReady(mob), Is.True);
            var bolt = SEntMan.GetComponent<ChamberMagazineAmmoProviderComponent>(gun);
            Assert.That(chamber.Item, Is.Not.Null.And.Not.EqualTo(spent), $"The spent case was not racked out of {SEntMan.ToPrettyString(gun)} (bolt {bolt.BoltClosed}, can rack {bolt.CanRack}).");
            Assert.That(SEntMan.GetComponent<CartridgeAmmoComponent>(chamber.Item!.Value).Spent, Is.False);
            Assert.That(guns.IsEmpty(gun), Is.False);
        });
    }

    /// <summary>Reloads from a pocket, or switches to a loaded sidearm or empty hands when no ammunition remains.</summary>
    [TestCase(true, false)]
    [TestCase(false, false)]
    [TestCase(false, true)]
    public async Task CrewReloadsOrSwitches(bool spare, bool marine)
    {
        var deck = await CreateDeck(new Vector2(6, 0), 5, gravity: true);
        await Server.WaitAssertion(() =>
        {
            var crew = Server.System<WGCrewSystem>().SpawnCrewman(marine ? WGCrewRoles.Marine : WGCrewRoles.Deckhand,
                new EntityCoordinates(deck, new Vector2(2.5f)), "reload")!.Value;
            SEntMan.GetComponent<HTNComponent>(crew).Enabled = false;
            var weapons = Server.System<Content.Server._WG.Numob.MobInventorySystem>();
            var slots = Server.System<ItemSlotsSystem>();
            var inventory = Server.System<InventorySystem>();
            Assert.That(weapons.TryDraw(crew), Is.True);
            var original = SEntMan.GetComponent<MobInventoryComponent>(crew).Drawn!.Value;
            if (slots.TryEject(original, "gun_magazine", null, out var magazine))
                SEntMan.DeleteEntity(magazine.Value);
            if (slots.TryEject(original, "gun_chamber", null, out var cartridge))
                SEntMan.DeleteEntity(cartridge.Value);
            Assert.That(Server.System<MobInventorySystem>().GetAmmo(original), Is.Zero);
            if (!spare)
            {
                // Every spare goes, the webbing's with it; a marine keeps his sidearm.
                foreach (var name in new[] { "back", "belt", "pocket2" })
                {
                    if (inventory.TryGetSlotEntity(crew, name, out var item) && !SEntMan.HasComponent<GunComponent>(item))
                        SEntMan.DeleteEntity(item.Value);
                }
            }
            var loaded = NumobReload(crew);
            var drawn = SEntMan.GetComponent<MobInventoryComponent>(crew).Drawn;
            if (spare)
            {
                Assert.That(loaded, Is.True);
                Assert.That(drawn, Is.EqualTo(original));
                Assert.That(Server.System<MobInventorySystem>().GetAmmo(original), Is.GreaterThan(0));
            }
            else if (marine)
            {
                Assert.That(drawn, Is.Not.Null.And.Not.EqualTo(original));
                Assert.That(Server.System<MobInventorySystem>().GetAmmo(drawn!.Value), Is.GreaterThan(0));
            }
            else
                Assert.That(drawn, Is.Null);
        });
    }

    /// <summary>A wielded rifle with a spent magazine in it reloads from a pocket and stays wielded; the spent magazine is put away.</summary>
    [Test]
    public async Task WieldedRifleReloadsFromAPocket()
    {
        var deck = await CreateDeck(new Vector2(6, 0), 5, gravity: true);
        await Server.WaitAssertion(() =>
        {
            var posts = new List<WGCrewSetupPost> { new() { Position = new Vector2(2.5f), Loadout = "WGCrewPirateRifle" } };
            var mission = new WGCrewMission { Profile = "WGCrewProfilePirate", Group = "wielded", Skill = WGCrewSkill.Regular };
            Assert.That(Server.System<WGCrewSetupSystem>().TrySpawn(deck, posts, mission, false, out var spawned), Is.True);
            var crew = spawned[0];
            SEntMan.GetComponent<HTNComponent>(crew).Enabled = false;
            var weapons = Server.System<Content.Server._WG.Numob.MobInventorySystem>();
            var slots = Server.System<ItemSlotsSystem>();
            var inventory = Server.System<InventorySystem>();

            Assert.That(weapons.TryDraw(crew), Is.True);
            var rifle = SEntMan.GetComponent<MobInventoryComponent>(crew).Drawn!.Value;
            Assert.That(SEntMan.GetComponent<WieldableComponent>(rifle).Wielded, Is.True, "Precondition: the rifle is wielded.");
            Assert.That(slots.TryGetSlot(rifle, "gun_magazine", out var slot) && slot.Item is { }, Is.True);
            // The ship kit reserves the first pocket for air. Put the loaded magazine in the other pocket.
            inventory.TryUnequip(crew, "pocket2", silent: true, force: true);
            Assert.That(slots.TryEject(rifle, "gun_magazine", null, out var loaded), Is.True);
            Assert.That(inventory.TryEquip(crew, loaded!.Value, "pocket2", silent: true, force: true), Is.True);
            var spent = SEntMan.SpawnAtPosition("Magazine68x52mmCaselessEmpty", new EntityCoordinates(deck, new Vector2(2.5f)));
            Assert.That(slots.TryInsert(rifle, slot!, spent, null), Is.True);
            if (slots.TryEject(rifle, "gun_chamber", null, out var round))
                SEntMan.DeleteEntity(round.Value);
            Assert.That(Server.System<MobInventorySystem>().GetAmmo(rifle), Is.Zero);
            Assert.That(inventory.TryGetSlotEntity(crew, "pocket2", out var spare) && Server.System<MobInventorySystem>().GetAmmo(spare.Value) > 0, Is.True,
                "Precondition: a loaded spare in the second pocket.");

            Assert.That(NumobReload(crew), Is.True);
            Assert.That(slot!.Item, Is.EqualTo(spare));
            Assert.That(Server.System<MobInventorySystem>().GetAmmo(rifle), Is.GreaterThan(0));
            Assert.That(SEntMan.GetComponent<MobInventoryComponent>(crew).Drawn, Is.EqualTo(rifle));
            Assert.That(SEntMan.GetComponent<WieldableComponent>(rifle).Wielded, Is.True, "The rifle stays wielded.");
            Assert.That(Server.System<SharedContainerSystem>().IsEntityInContainer(spent), Is.True,
                "The spent magazine is put away, not dropped.");
            Assert.That(Server.System<SharedHandsSystem>().IsHolding(crew, spent), Is.False);
        });
    }

    /// <summary>With his pocket empty a marine reloads from the webbing on his belt, and the spent magazine is put away.</summary>
    [Test]
    public async Task CrewReloadFromWebbing()
    {
        var deck = await CreateDeck(new Vector2(6, 0), 5, gravity: true);
        await Server.WaitAssertion(() =>
        {
            var crew = Server.System<WGCrewSystem>().SpawnCrewman(WGCrewRoles.Marine,
                new EntityCoordinates(deck, new Vector2(2.5f)), "webbing")!.Value;
            SEntMan.GetComponent<HTNComponent>(crew).Enabled = false;
            var weapons = Server.System<Content.Server._WG.Numob.MobInventorySystem>();
            var slots = Server.System<ItemSlotsSystem>();
            var inventory = Server.System<InventorySystem>();

            Assert.That(inventory.TryGetSlotEntity(crew, "belt", out var rig), Is.True, "Precondition: he wears webbing.");
            var stowed = SEntMan.GetComponent<StorageComponent>(rig!.Value).Container;

            Assert.That(weapons.TryDraw(crew), Is.True);
            var rifle = SEntMan.GetComponent<MobInventoryComponent>(crew).Drawn!.Value;
            Assert.That(SEntMan.GetComponent<WieldableComponent>(rifle).Wielded, Is.True, "Precondition: the rifle is wielded.");
            Assert.That(slots.TryGetSlot(rifle, "gun_magazine", out var slot) && slot.Item is { }, Is.True);
            SEntMan.DeleteEntity(slot!.Item!.Value);
            var spent = SEntMan.SpawnAtPosition("Magazine68x52mmCaselessEmpty", new EntityCoordinates(deck, new Vector2(2.5f)));
            Assert.That(slots.TryInsert(rifle, slot, spent, null), Is.True);
            if (slots.TryEject(rifle, "gun_chamber", null, out var round))
                SEntMan.DeleteEntity(round.Value);
            // The ship kit moved the spare from the first pocket to the bag.
            if (inventory.TryGetSlotEntity(crew, "back", out var bag))
                SEntMan.DeleteEntity(bag.Value);
            Assert.That(Server.System<MobInventorySystem>().GetAmmo(rifle), Is.Zero);
            int Loaded() => stowed.ContainedEntities.Count(item => Server.System<MobInventorySystem>().GetAmmo(item) > 0 && slots.CanInsert(rifle, item, crew, slot, swap: true));
            var before = Loaded();
            Assert.That(before, Is.GreaterThan(1), "Precondition: rifle magazines in the webbing.");

            Assert.That(NumobReload(crew), Is.True);
            Assert.That(Server.System<MobInventorySystem>().GetAmmo(rifle), Is.GreaterThan(0));
            Assert.That(SEntMan.GetComponent<MobInventoryComponent>(crew).Drawn, Is.EqualTo(rifle));
            Assert.That(SEntMan.GetComponent<WieldableComponent>(rifle).Wielded, Is.True, "The rifle stays wielded.");
            Assert.That(Loaded(), Is.EqualTo(before - 1), "One magazine left the webbing.");
            Assert.That(Server.System<SharedContainerSystem>().IsEntityInContainer(spent), Is.True,
                "The spent magazine is put away, not dropped.");
        });
    }
}
