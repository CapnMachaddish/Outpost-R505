#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Shared._WG.Gags;
using Content.Shared.Clothing.Components;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.VendingMachines;
using NUnit.Framework;
using Robust.Client.ResourceManagement;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Moyo;

/// <summary>
/// The art project's Abyss outfits: the ClothesMate sells each one, each has a name, and the cloak carries its hood,
/// which follows the cloak's colour, as the recolourable abyssal hardsuit's helmet follows the suit's. Every recolourable Moyo item's colour layers load, in four facings where worn,
/// with the default colour of their slot.
/// </summary>
[TestFixture]
public sealed class MoyoOutfitsTest : WolfmedGameTest
{
    private const string Cloak = "WGClothingNeckAbyssHoodedCloak";
    private const string Hood = "WGClothingHeadHatHoodAbyssCloak";
    private const string HardsuitRecolour = "WGClothingOuterHardsuitAbyssRecolour";
    private const string HelmetRecolour = "WGClothingHeadHelmetHardsuitAbyssRecolour";
    private static readonly ProtoId<VendingMachineInventoryPrototype> ClothesMate = "ClothesMateInventory";

    /// <summary>Outfit and the slot it is worn in.</summary>
    private static readonly (string Id, SlotFlags Slot)[] Outfits =
    {
        ("WGClothingUniformAbyssBasic", SlotFlags.INNERCLOTHING),
        ("WGClothingUniformAbyssCommoner", SlotFlags.INNERCLOTHING),
        ("WGClothingUniformAbyssCartel", SlotFlags.INNERCLOTHING),
        ("WGClothingUniformAbyssSailor", SlotFlags.INNERCLOTHING),
        ("WGClothingOuterAbyssCartelOvercoat", SlotFlags.OUTERCLOTHING),
        (Cloak, SlotFlags.NECK),
        (Hood, SlotFlags.HEAD),
    };

    /// <summary>Every recolourable Moyo item, and the clothing slot its worn layers are drawn for.</summary>
    private static readonly (string Id, string Slot)[] Recolourable =
    {
        ("WGClothingUniformAbyssSuit", "jumpsuit"),
        ("WGClothingUniformAbyssBasic", "jumpsuit"),
        ("WGClothingUniformAbyssCommoner", "jumpsuit"),
        ("WGClothingUniformAbyssCartel", "jumpsuit"),
        ("WGClothingUniformAbyssSailor", "jumpsuit"),
        ("WGClothingUniformMoyoColdSuit", "jumpsuit"),
        ("WGClothingHandsAbyssGloves", "gloves"),
        ("WGClothingShoesAbyssThighhighs", "shoes"),
        ("WGClothingOuterAbyssFormal", "outerClothing"),
        ("WGClothingOuterArmorAbyssScout", "outerClothing"),
        ("WGClothingOuterAbyssCartelOvercoat", "outerClothing"),
        ("WGClothingOuterHardsuitAbyssRecolour", "outerClothing"),
        ("WGClothingHeadHelmetHardsuitAbyssRecolour", "head"),
        (Cloak, "neck"),
        (Hood, "head"),
        ("WGClothingNeckMoyoCoolingField", "neck"),
        ("WGClothingNeckMoyoWarmingField", "neck"),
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
                foreach (var (id, slot) in Outfits)
                {
                    var outfit = prototypes.Index<EntityPrototype>(id);
                    Assert.That(outfit.Name, Is.Not.Empty, $"{id} has no name.");
                    Assert.That(outfit.Description, Is.Not.Empty, $"{id} has no description.");
                    Assert.That(outfit.TryComp<ClothingComponent>(out var clothing, factory) && clothing.Slots == slot,
                        $"{id} is not worn in {slot}.");

                    // The hood comes with the cloak, so it is not sold on its own.
                    if (id != Hood)
                        Assert.That(stock.ContainsKey(id), $"The ClothesMate does not sell {id}.");
                }
            });
        });
    }

    /// <summary>
    /// Nothing server-side opens a texture, so a missing state only shows on a client, as a blank item. Each item's
    /// icon and worn layers are in its RSI, worn ones in four facings, and each layer's colour is its slot's default.
    /// </summary>
    [Test]
    public async Task RecolourableSpritesLoadTest()
    {
        var client = Pair.Client;
        await client.WaitAssertion(() =>
        {
            var prototypes = client.ResolveDependency<IPrototypeManager>();
            var factory = client.ResolveDependency<IComponentFactory>();
            var resources = client.ResolveDependency<IResourceCache>();

            Assert.Multiple(() =>
            {
                foreach (var (id, slot) in Recolourable)
                {
                    var item = prototypes.Index<EntityPrototype>(id);
                    if (!item.TryComp<ClothingComponent>(out var clothing, factory) || clothing.RsiPath == null ||
                        !item.TryComp<WGGagsComponent>(out var gags, factory))
                    {
                        Assert.Fail($"{id} names no clothing sprite, or isn't recolourable.");
                        continue;
                    }

                    var path = SpriteSpecifierSerializer.TextureRoot / new ResPath(clothing.RsiPath);
                    if (!resources.TryGetResource<RSIResource>(path, out var resource))
                    {
                        Assert.Fail($"{id}: no RSI at {path}.");
                        continue;
                    }

                    Assert.That(resource.RSI.TryGetState("icon-1-c1", out _), $"{id}: no icon-1-c1 in {path}.");
                    var visuals = clothing.ClothingVisuals;
                    if (!visuals.TryGetValue(slot, out var layers) || layers.Count == 0)
                    {
                        Assert.Fail($"{id} lists no worn layers for {slot}.");
                        continue;
                    }

                    foreach (var layer in layers)
                    {
                        Assert.That(resource.RSI.TryGetState(layer.State!, out var state) && state.RsiDirections == RsiDirectionType.Dir4,
                            $"{id}: no four-facing {layer.State} in {path}.");
                        var colour = WGGagsColors.SlotOf(layer.State) is { } n && n < gags.Colors.Count ? gags.Colors[n] : (Color?) null;
                        Assert.That(colour, Is.Not.Null, $"{id}: {layer.State} takes no colour the item has.");
                        Assert.That(layer.Color?.ToHexNoAlpha(), Is.EqualTo(colour?.ToHexNoAlpha()),
                            $"{id}: {layer.State} isn't drawn in its slot's default colour.");
                    }
                }
            });
        });
    }

    /// <summary>Recoloured, the cloak hands its material colour to its hood; left as it is, the hood keeps its own.</summary>
    [Test]
    public async Task HoodFollowsTheCloakTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var gags = server.System<SharedWGGagsSystem>();
        EntityUid cloak = default;
        await server.WaitPost(() => cloak = SEntMan.SpawnAttachedTo(Cloak, map.GridCoords));
        await Pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var hood = server.System<ToggleableClothingSystem>().GetAttachedClothingsList(cloak)![0];
            var own = gags.DefaultColors(new EntProtoId(Hood))![0].ToHexNoAlpha();
            string HoodColour() => SEntMan.GetComponent<WGGagsComponent>(hood).Colors[0].ToHexNoAlpha();

            Assert.That(HoodColour(), Is.EqualTo(own), "A new cloak's hood doesn't wear its own colour.");
            gags.SetColors(cloak, new List<Color> { Color.FromHex("#335522") });
            Assert.That(HoodColour(), Is.EqualTo("#335522"), "The hood didn't follow the cloak.");
            gags.SetColors(cloak, gags.DefaultColors(new EntProtoId(Cloak))!);
            Assert.That(HoodColour(), Is.EqualTo(own), "The hood kept the cloak's colour after a reset.");
        });
    }

    /// <summary>
    /// The recolourable copy: untouched, its helmet keeps its own colours; recoloured, the helmet's shell follows the
    /// suit's trim and its lights the suit's lights, and only those. The suit the EVA vendor sells isn't recolourable.
    /// </summary>
    [Test]
    public async Task RecolourableSuitColoursItsHelmetTest()
    {
        await Pair.Server.WaitIdleAsync();
        var map = await CreateTestMap();
        var gags = Pair.Server.System<SharedWGGagsSystem>();
        EntityUid suit = default;
        await Pair.Server.WaitPost(() => suit = SEntMan.SpawnAttachedTo(HardsuitRecolour, map.GridCoords));
        await Pair.RunTicksSync(5);

        await Pair.Server.WaitAssertion(() =>
        {
            var helmet = Pair.Server.System<ToggleableClothingSystem>().GetAttachedClothingsList(suit)!
                .Single(p => SEntMan.GetComponent<MetaDataComponent>(p).EntityPrototype?.ID == HelmetRecolour);
            List<string> HelmetColours() => SEntMan.GetComponent<WGGagsComponent>(helmet).Colors.Select(c => c.ToHexNoAlpha()).ToList();
            var own = gags.DefaultColors(new EntProtoId(HelmetRecolour))!.Select(c => c.ToHexNoAlpha()).ToList();
            var suitOwn = gags.DefaultColors(new EntProtoId(HardsuitRecolour))!;

            Assert.That(HelmetColours(), Is.EqualTo(own), "A new suit's helmet doesn't wear its own colours.");

            gags.SetColors(suit, new List<Color> { suitOwn[0], Color.FromHex("#aa2200"), Color.FromHex("#00ff66") });
            Assert.That(HelmetColours(), Is.EqualTo(new List<string> { "#AA2200", "#00FF66" }), "The helmet didn't follow the suit's trim and lights.");

            gags.SetColors(suit, new List<Color> { Color.FromHex("#123456"), suitOwn[1], suitOwn[2] });
            Assert.That(HelmetColours(), Is.EqualTo(own), "The helmet took a colour the suit didn't change.");

            Assert.That(Pair.Server.ResolveDependency<IPrototypeManager>().Index<EntityPrototype>("WGClothingOuterHardsuitAbyss").Components.ContainsKey("WGGags"),
                Is.False, "The EVA vendor's suit became recolourable.");
            Assert.That(Pair.Server.ResolveDependency<IPrototypeManager>().Index<LoadoutPrototype>("WGLoadoutMoyoAbyssHardsuit").Equipment["outerClothing"],
                Is.EqualTo(new EntProtoId(HardsuitRecolour)), "The loadout doesn't give the recolourable suit.");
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
            human = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            cloak = SEntMan.SpawnAttachedTo(Cloak, map.GridCoords);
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
