#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.Numob;
using Content.Server.Damage.Systems;
using Content.Server.NPC.HTN;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Damage;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Stacks;
using Content.Shared.Whitelist;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.NpcCrew;

public sealed partial class WGCrewTest
{
    /// <summary>A wounded Reaver uses real gauze off the deck before the free treatment fallback.</summary>
    [TestCase(BodyPartType.Torso)]
    [TestCase(BodyPartType.Arm)]
    public async Task ReaverUsesLooseGauze(BodyPartType site)
    {
        await AddAtmosphere();
        var deck = await CreateDeck(new Vector2(60, 40), 11, gravity: true);
        EntityUid crew = default, gauze = default, part = default;
        var count = 0;
        await Server.WaitAssertion(() =>
        {
            FillCrewTestAir(deck);
            crew = Server.System<WGCrewSystem>().SpawnCrewman(WGCrewRoles.Deckhand,
                new EntityCoordinates(deck, new Vector2(2.5f)), "reavers", "WGCrewPirateHand",
                "WGMobCrewBodyHuman", profile: "WGCrewProfilePirate")!.Value;
            SEntMan.GetComponent<HTNComponent>(crew).SleepPlayerCheckRangeOverride = 1000f;
            SEntMan.GetComponent<HTNComponent>(crew).Enabled = false;
            gauze = SEntMan.SpawnAtPosition("Gauze", new EntityCoordinates(deck, new Vector2(5.5f, 2.5f)));
            count = SEntMan.GetComponent<StackComponent>(gauze).Count;
            part = Server.System<SharedBodySystem>().GetBodyChildrenOfType(crew, site).First().Id;
        });
        // Let the deck's navigation mesh settle before the injury.
        await RunTicks(Ticks(1));
        await Server.WaitAssertion(() =>
        {
            // Inventory the supplies before the injury, when the crewman cannot yet use any of them.
            var carried = new List<EntityUid>();
            var medicine = new EntityWhitelist { Components = new[] { "Healing" } };
            Server.System<MobItemUseSystem>().GetCarried((crew, SEntMan.GetComponent<MobItemUseComponent>(crew)),
                new MobItemQuery(medicine, MobItemSources.Carried, CheckUse: false), carried);
            foreach (var item in carried)
                SEntMan.DeleteEntity(item);
            SEntMan.GetComponent<HTNComponent>(crew).Enabled = true;
            var wound = new DamageSpecifier { DamageDict = { ["Slash"] = 12 } };
            Assert.That(Server.System<WoundDamageRoutingSystem>().TryApplyPartDamage(crew, part, wound,
                ignoreResistances: true), Is.True);
            Assert.That(Server.System<WoundBleedingSystem>().GetPartRate(part), Is.GreaterThan(0f));
        });

        await WaitUntil(() => SEntMan.GetComponent<StackComponent>(gauze).Count < count
            && Server.System<WoundBleedingSystem>().GetPartRate(part) == 0f, Ticks(14),
            () => $"Gauze {count} -> {SEntMan.GetComponent<StackComponent>(gauze).Count}, bleed rate {Server.System<WoundBleedingSystem>().GetPartRate(part)}. {Describe(crew)}");
    }

    /// <summary>A crewman with nothing in hand or slot to fight with picks up a loaded gun lying near.</summary>
    [Test]
    public async Task UnarmedCrewPickUpLoadedGun()
    {
        await AddAtmosphere();
        var deck = await CreateDeck(new Vector2(60, 60), 11, gravity: true);
        // Let pathfinding finish building the deck before the first search for a loose gun.
        await RunTicks(Ticks(2));
        EntityUid crew = default, loose = default;
        await Server.WaitAssertion(() =>
        {
            FillCrewTestAir(deck);
            crew = DisarmedDeckhand(deck, "pickup");
            loose = SEntMan.SpawnAtPosition("WeaponPistolMk58", new EntityCoordinates(deck, new Vector2(3.5f, 2.5f)));
            PointOut(crew, SpawnGodmodeHostile(deck, new Vector2(7.5f, 2.5f)));
        });

        var hands = Server.System<SharedHandsSystem>();
        await WaitUntil(() => hands.IsHolding(crew, loose, out _), 600, () => Describe(crew));
    }

    /// <summary>A crewman whose gun is empty, with no spare on him, reloads it from a magazine lying near.</summary>
    [Test]
    public async Task CrewReloadFromAmmoOnTheFloor()
    {
        var deck = await CreateDeck(new Vector2(60, 80), 11, gravity: true);
        // He leaves a magazine alone for two minutes once he finds no path to it, so the deck's navmesh comes first.
        await RunTicks(Ticks(1));
        EntityUid crew = default, gun = default;
        await Server.WaitAssertion(() =>
        {
            crew = DisarmedDeckhand(deck, "floorammo");
            gun = SEntMan.SpawnAtPosition("WeaponPistolMk58", new EntityCoordinates(deck, new Vector2(2.5f)));
            var slots = Server.System<ItemSlotsSystem>();
            Assert.That(slots.TryEject(gun, "gun_magazine", null, out var magazine), Is.True, "Precondition: the pistol has a magazine");
            if (slots.TryEject(gun, "gun_chamber", null, out var round))
                SEntMan.DeleteEntity(round.Value);
            Server.System<SharedTransformSystem>().SetCoordinates(magazine!.Value, new EntityCoordinates(deck, new Vector2(3.5f, 2.5f)));
            Assert.That(Server.System<SharedHandsSystem>().TryPickupAnyHand(crew, gun), Is.True);
            Assert.That(Server.System<MobInventorySystem>().GetAmmo(gun), Is.Zero, "Precondition: the pistol is empty");
            PointOut(crew, SpawnGodmodeHostile(deck, new Vector2(7.5f, 2.5f)));
        });

        var inventory = Server.System<MobInventorySystem>();
        await WaitUntil(() => inventory.GetAmmo(gun) > 0, 600, () => Describe(crew));
    }

    /// <summary>A godmoded, wakeful deckhand with his weapons and spare ammunition taken off him.</summary>
    private EntityUid DisarmedDeckhand(EntityUid deck, string group)
    {
        var crew = Server.System<WGCrewSystem>().SpawnCrewman(WGCrewRoles.Deckhand,
            new EntityCoordinates(deck, new Vector2(2.5f)), group)!.Value;
        var inventory = Server.System<InventorySystem>();
        // Leave the connected tank in the first pocket.
        foreach (var name in new[] { "back", "belt", "pocket2" })
        {
            if (inventory.TryGetSlotEntity(crew, name, out var item))
                SEntMan.DeleteEntity(item.Value);
        }

        Server.System<GodmodeSystem>().EnableGodmode(crew);
        // The deck is past the 32 tiles from the test player inside which NPCs stay awake.
        SEntMan.GetComponent<HTNComponent>(crew).SleepPlayerCheckRangeOverride = 1000f;
        Assert.That(Server.System<Content.Server._WG.Numob.MobInventorySystem>().HasWeapon(crew), Is.False, "Precondition: the deckhand has nothing to fight with");
        return crew;
    }

    private EntityUid SpawnGodmodeHostile(EntityUid deck, Vector2 position)
    {
        var hostile = SEntMan.SpawnAtPosition(Hostile, new EntityCoordinates(deck, position));
        Server.System<GodmodeSystem>().EnableGodmode(hostile);
        return hostile;
    }

    /// <summary>
    /// Tells a crewman of a hostile, for a test of what he does about one. An idle crewman strolls and turns at random, and
    /// one standing still behind his back can go unnoticed for longer than such a test runs.
    /// </summary>
    private void PointOut(EntityUid crew, EntityUid hostile)
    {
        Server.System<MobSensesSystem>().Report(crew, hostile);
    }
}
