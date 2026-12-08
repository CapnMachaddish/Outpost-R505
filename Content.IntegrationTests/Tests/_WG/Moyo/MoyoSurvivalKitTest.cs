#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server.Station.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Moyo;

/// <summary>
/// A Moyo was in neither breather list, so it spawned with no survival box at all (playtest of 2026-11-30). Every job
/// that hands out a box hands a Moyo the abyssal survival kit, packed full; a prisoner, who gets a bare tank, gets
/// water; and nobody else is offered either.
/// </summary>
[TestFixture]
public sealed class MoyoSurvivalKitTest : WolfmedGameTest
{
    private const string Kit = "WGBoxSurvivalMoyo";
    private const string Water = "DrinkWaterBottleFull";

    private static readonly string[] KitContents =
    {
        Water, Water, "WGDeepBluePack1", "WGFoodMoyoPlasmaRation", "EmergencyMedipen", "SignalFlareGreen",
        "WeaponFlareGun", "CrowbarPocket", "HandHeldMassScanner",
    };

    /// <summary>The plain Survival group, and the hidden contractor group that fills itself from fallbacks.</summary>
    [Test]
    [TestCase("Passenger")]
    [TestCase("Contractor")]
    public async Task MoyoIsIssuedTheKitTest(string job)
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var spawning = server.System<StationSpawningSystem>();

        EntityUid moyo = default, human = default;
        await server.WaitPost(() =>
        {
            moyo = spawning.SpawnPlayerMob(map.GridCoords, job, HumanoidCharacterProfile.RandomWithSpecies("WGMoyo"), station: null);
            human = spawning.SpawnPlayerMob(map.GridCoords, job, HumanoidCharacterProfile.RandomWithSpecies("Human"), station: null);
        });
        await Pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var kits = Carried(moyo).Where(item => Prototype(item) == Kit).ToList();
            Assert.That(kits, Has.Count.EqualTo(1), $"A Moyo {job} carries {kits.Count} abyssal survival kits.");

            var contents = SEntMan.GetComponent<StorageComponent>(kits[0]).Container.ContainedEntities.Select(Prototype);
            Assert.That(contents, Is.EquivalentTo(KitContents), "The kit is not packed as it should be.");

            Assert.That(Carried(human).Select(Prototype), Has.None.EqualTo(Kit), $"A human {job} was issued the abyssal survival kit.");
        });
    }

    [Test]
    public async Task PrisonerMoyoIsIssuedWaterTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var spawning = server.System<StationSpawningSystem>();
        var hands = server.System<SharedHandsSystem>();
        var inventory = server.System<InventorySystem>();

        EntityUid moyo = default, human = default;
        await server.WaitPost(() =>
        {
            moyo = spawning.SpawnPlayerMob(map.GridCoords, "Prisoner", HumanoidCharacterProfile.RandomWithSpecies("WGMoyo"), station: null);
            human = spawning.SpawnPlayerMob(map.GridCoords, "Prisoner", HumanoidCharacterProfile.RandomWithSpecies("Human"), station: null);
        });
        await Pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(inventory.TryGetSlotEntity(moyo, "pocket2", out var pocketed) && Prototype(pocketed!.Value) == Water,
                "A Moyo prisoner has no water in the pocket the tank would go in.");
            Assert.That(hands.EnumerateHeld(moyo).Select(Prototype), Has.Some.EqualTo(Water),
                "A Moyo prisoner holds no second bottle of water.");
            Assert.That(Carried(moyo).Select(Prototype), Has.None.EqualTo(Kit), "A Moyo prisoner was issued the whole kit.");
            Assert.That(Carried(human).Select(Prototype), Has.None.EqualTo(Water), "A human prisoner was issued a Moyo's water.");
        });
    }

    /// <summary>
    /// A Deep-Blue pack went in no first aid kit (playtest of 2026-12-03): the kits took the server-only Healing
    /// component. They take the shared WolfmedKitItem now, which the pack inherits as a healing item.
    /// </summary>
    [Test]
    [TestCase("Medkit")]
    [TestCase("MedkitCombat")]
    public async Task DeepBluePackGoesInTheMedkitTest(string kit)
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var storage = server.System<SharedStorageSystem>();

        await server.WaitAssertion(() =>
        {
            var medkit = SEntMan.SpawnEntity(kit, map.GridCoords);
            var pack = SEntMan.SpawnEntity("WGDeepBluePack1", map.GridCoords);
            Assert.That(storage.CanInsert(medkit, pack, out var reason), $"A Deep-Blue pack does not go in a {kit}: {reason}");
        });

        // The client decides for itself before it asks the server, and it has none of the server-only components.
        var client = Pair.Client;
        await client.WaitAssertion(() =>
        {
            var entities = client.EntMan;
            var medkit = entities.SpawnEntity(kit, MapCoordinates.Nullspace);
            var pack = entities.SpawnEntity("WGDeepBluePack1", MapCoordinates.Nullspace);
            Assert.That(entities.System<SharedStorageSystem>().CanInsert(medkit, pack, out var reason),
                $"A client refuses a Deep-Blue pack in a {kit}: {reason}");
            entities.DeleteEntity(medkit);
            entities.DeleteEntity(pack);
        });
    }

    private string? Prototype(EntityUid uid) => SEntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID;

    /// <summary>Everything the body wears, holds or has stowed in what it wears, one level down.</summary>
    private List<EntityUid> Carried(EntityUid body)
    {
        var found = new List<EntityUid>();
        var inventory = SEntMan.System<InventorySystem>();
        if (inventory.TryGetContainerSlotEnumerator(body, out var slots))
        {
            while (slots.NextItem(out var item))
            {
                found.Add(item);
                if (SEntMan.TryGetComponent(item, out StorageComponent? storage))
                    found.AddRange(storage.Container.ContainedEntities);
            }
        }

        found.AddRange(SEntMan.System<SharedHandsSystem>().EnumerateHeld(body));
        return found;
    }
}
