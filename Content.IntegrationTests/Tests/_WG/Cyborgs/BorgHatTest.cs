#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server.Station.Systems;
using Content.Shared.Armor;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Content.Shared.Storage;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Cyborgs;

/// <summary>A cyborg spawns in the hat its loadout picked, and the list holds free, looks-only hats of the shared list.</summary>
[TestFixture]
public sealed class BorgHatTest
{
    private static readonly ProtoId<LoadoutGroupPrototype> Hats = "WGBorgHat";
    private static readonly ProtoId<LoadoutGroupPrototype> SharedHats = "ContractorHead";
    private const string Pick = "ContractorClothingHeadHatRedsoft";
    private const string PickedHat = "ClothingHeadHatRedsoft";
    private const string Smuggled = "MercenaryClothingHeadHelmetMercenary";

    [TestCase(Pick, PickedHat)]
    [TestCase(Smuggled, null)]
    [TestCase(null, null)]
    public async Task ChassisWearsThePickedHat(string? pick, string? expected)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var loadout = new RoleLoadout("JobBorg");
            if (pick != null)
                loadout.SelectedLoadouts[Hats] = new List<Loadout> { new() { Prototype = pick } };

            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithLoadout(loadout);
            var borg = entMan.System<StationSpawningSystem>().SpawnPlayerMob(map.GridCoords, new ProtoId<JobPrototype>("Borg"), profile, null);
            entMan.System<InventorySystem>().TryGetSlotEntity(borg, "head", out var hat);
            Assert.That(hat is { } worn ? entMan.GetComponent<MetaDataComponent>(worn).EntityPrototype?.ID : null, Is.EqualTo(expected));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HatsAreFreeAndLooksOnly()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ProtoMan;
        var factory = server.EntMan.ComponentFactory;

        await server.WaitAssertion(() =>
        {
            var shared = proto.Index(SharedHats).Loadouts;
            Assert.Multiple(() =>
            {
                foreach (var id in proto.Index(Hats).Loadouts)
                {
                    var loadout = proto.Index(id);
                    Assert.That(shared, Does.Contain(id), $"{id} is not in the shared hat list.");
                    Assert.That(loadout.Price, Is.Zero, $"{id} has a price, which a cyborg's loadout never charges.");
                    Assert.That(loadout.Equipment.Keys, Is.EquivalentTo(new[] { "head" }), $"{id} equips more than a hat.");

                    var hat = proto.Index<EntityPrototype>(loadout.Equipment.Values.Single());
                    Assert.That(hat.HasComp<ArmorComponent>(factory), Is.False, $"{id} is armoured.");
                    Assert.That(hat.HasComp<StorageComponent>(factory), Is.False, $"{id} holds items.");
                }
            });
        });

        await pair.CleanReturnAsync();
    }
}
