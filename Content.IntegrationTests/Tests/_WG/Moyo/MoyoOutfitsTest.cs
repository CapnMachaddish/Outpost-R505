#nullable enable
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Shared.Clothing.Components;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.VendingMachines;
using NUnit.Framework;
using Robust.Client.ResourceManagement;
using Robust.Shared.GameObjects;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Moyo;

/// <summary>
/// The art project's Abyss outfits: the ClothesMate sells each one, each has a name, an icon and four worn facings
/// for its slot, and the cloak carries its hood.
/// </summary>
[TestFixture]
public sealed class MoyoOutfitsTest : WolfmedGameTest
{
    private const string Cloak = "WGClothingNeckAbyssHoodedCloak";
    private const string Hood = "WGClothingHeadHatHoodAbyssCloak";
    private static readonly ProtoId<VendingMachineInventoryPrototype> ClothesMate = "ClothesMateInventory";

    /// <summary>Outfit, the slot it is worn in and the worn state that slot draws.</summary>
    private static readonly (string Id, SlotFlags Slot, string Worn)[] Outfits =
    {
        ("WGClothingUniformAbyssBasic", SlotFlags.INNERCLOTHING, "equipped-INNERCLOTHING"),
        ("WGClothingUniformAbyssCommoner", SlotFlags.INNERCLOTHING, "equipped-INNERCLOTHING"),
        ("WGClothingUniformAbyssCartel", SlotFlags.INNERCLOTHING, "equipped-INNERCLOTHING"),
        ("WGClothingUniformAbyssSailor", SlotFlags.INNERCLOTHING, "equipped-INNERCLOTHING"),
        ("WGClothingOuterAbyssCartelOvercoat", SlotFlags.OUTERCLOTHING, "equipped-OUTERCLOTHING"),
        (Cloak, SlotFlags.NECK, "equipped-NECK"),
        (Hood, SlotFlags.HEAD, "equipped-HELMET"),
    };

    [Test]
    public async Task ClothesMateSellsTheOutfitsTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();

        await server.WaitAssertion(() =>
        {
            var prototypes = server.ResolveDependency<IPrototypeManager>();
            var factory = server.ResolveDependency<IComponentFactory>();
            var stock = prototypes.Index(ClothesMate).StartingInventory;

            Assert.Multiple(() =>
            {
                foreach (var (id, slot, _) in Outfits)
                {
                    var outfit = prototypes.Index<EntityPrototype>(id);
                    Assert.That(outfit.Name, Is.Not.Empty, $"{id} has no name.");
                    Assert.That(outfit.Description, Is.Not.Empty, $"{id} has no description.");
                    Assert.That(outfit.TryGetComponent<ClothingComponent>(out var clothing, factory) && clothing.Slots == slot,
                        $"{id} is not worn in {slot}.");

                    // The hood comes with the cloak, so it is not sold on its own.
                    if (id != Hood)
                        Assert.That(stock.ContainsKey(id), $"The ClothesMate does not sell {id}.");
                }
            });
        });
    }

    /// <summary>Nothing server-side opens a texture, so a missing state only shows on a client, as a blank item.</summary>
    [Test]
    public async Task OutfitSpritesLoadTest()
    {
        var client = Pair.Client;
        await client.WaitAssertion(() =>
        {
            var prototypes = client.ResolveDependency<IPrototypeManager>();
            var factory = client.ResolveDependency<IComponentFactory>();
            var resources = client.ResolveDependency<IResourceCache>();

            Assert.Multiple(() =>
            {
                foreach (var (id, _, worn) in Outfits)
                {
                    var outfit = prototypes.Index<EntityPrototype>(id);
                    if (!outfit.TryGetComponent<ClothingComponent>(out var clothing, factory) || clothing.RsiPath == null)
                    {
                        Assert.Fail($"{id} names no clothing sprite.");
                        continue;
                    }

                    var path = SpriteSpecifierSerializer.TextureRoot / new ResPath(clothing.RsiPath);
                    if (!resources.TryGetResource<RSIResource>(path, out var resource))
                    {
                        Assert.Fail($"{id}: no RSI at {path}.");
                        continue;
                    }

                    Assert.That(resource.RSI.TryGetState("icon", out _), $"{id}: no icon in {path}.");
                    Assert.That(resource.RSI.TryGetState(worn, out var state) && state.RsiDirections == RsiDirectionType.Dir4,
                        $"{id}: no four-facing {worn} in {path}.");
                }
            });
        });
    }

    [Test]
    public async Task CloakCarriesItsHoodTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var inventory = server.System<InventorySystem>();
        var toggles = server.System<ToggleableClothingSystem>();

        EntityUid human = default;
        EntityUid cloak = default;
        await server.WaitAssertion(() =>
        {
            human = SEntMan.SpawnEntity("MobHuman", map.GridCoords);
            cloak = SEntMan.SpawnEntity(Cloak, map.GridCoords);
            Assert.That(inventory.TryEquip(human, cloak, "neck", force: true), "The cloak does not go on the neck.");
        });
        await Pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var attached = toggles.GetAttachedClothingsList(cloak);
            Assert.That(attached, Has.Count.EqualTo(1), "The cloak carries no hood.");
            Assert.That(inventory.TryGetSlotEntity(human, "head", out _), Is.False, "The hood went up on its own.");

            SEntMan.EventBus.RaiseLocalEvent(cloak, new ToggleClothingEvent { Performer = human });
            Assert.That(inventory.TryGetSlotEntity(human, "head", out var worn) && worn == attached![0],
                "Toggling the cloak did not put its hood up.");
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(attached![0]).EntityPrototype?.ID, Is.EqualTo(Hood));
        });
    }
}
