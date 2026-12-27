#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client.Inventory;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Atmos.Components;
using Content.Server.Cargo.Systems;
using Content.Server.Light.EntitySystems;
using Content.Server.Temperature.Components;
using Content.Server.VendingMachines;
using Content.Shared.Armor;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.Clothing;
using Content.Shared.Explosion.Components;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Light.Components;
using Content.Shared.Preferences.Loadouts;
using Robust.Client.GameObjects;
using Robust.Client.ResourceManagement;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations;

namespace Content.IntegrationTests.Tests._WG.Clothing;

/// <summary>
/// The maid hardsuit: the basic hardsuit in other art. It protects and costs the same, is offered wherever that one is
/// and at the EVA vendors, and its helmet goes up and lights.
/// </summary>
[TestFixture]
public sealed class MaidHardsuitTest : InteractionTest
{
    private const string Suit = "WGClothingOuterHardsuitMaid";
    private const string Helmet = "WGClothingHeadHelmetHardsuitMaid";
    private const string BasicSuit = "ClothingOuterHardsuitBasic";
    private const string BasicHelmet = "ClothingHeadHelmetHardsuitBasic";

    private static readonly ProtoId<LoadoutPrototype> Loadout = "WGLoadoutClothingOuterHardsuitMaid";
    private static readonly ProtoId<LoadoutPrototype> BasicLoadout = "ContractorClothingOuterHardsuitBasic";

    [Test]
    public async Task ProtectsLikeTheBasicHardsuitTest()
    {
        await Server.WaitAssertion(() =>
        {
            var coords = SEntMan.GetCoordinates(TargetCoords);
            Assert.Multiple(() =>
            {
                foreach (var (maidId, basicId) in new[] { (Suit, BasicSuit), (Helmet, BasicHelmet) })
                {
                    var maid = SEntMan.SpawnAttachedTo(maidId, coords);
                    var basic = SEntMan.SpawnAttachedTo(basicId, coords);
                    T Maid<T>() where T : IComponent => SEntMan.GetComponent<T>(maid);
                    T Basic<T>() where T : IComponent => SEntMan.GetComponent<T>(basic);

                    Assert.That(Maid<ArmorComponent>().Modifiers.Coefficients,
                        Is.EquivalentTo(Basic<ArmorComponent>().Modifiers.Coefficients), $"{maidId} armours unlike {basicId}.");
                    Assert.That(Maid<PressureProtectionComponent>().LowPressureMultiplier,
                        Is.EqualTo(Basic<PressureProtectionComponent>().LowPressureMultiplier), $"{maidId} holds pressure unlike {basicId}.");
                    Assert.That(Maid<TemperatureProtectionComponent>().CoolingCoefficient,
                        Is.EqualTo(Basic<TemperatureProtectionComponent>().CoolingCoefficient), $"{maidId} insulates unlike {basicId}.");

                    if (maidId != Suit)
                        continue;

                    Assert.That(Maid<ExplosionResistanceComponent>().DamageCoefficient,
                        Is.EqualTo(Basic<ExplosionResistanceComponent>().DamageCoefficient));
                    Assert.That(Maid<ClothingSpeedModifierComponent>().SprintModifier,
                        Is.EqualTo(Basic<ClothingSpeedModifierComponent>().SprintModifier));
                }
            });
        });
    }

    [Test]
    public async Task OfferedBesideTheBasicHardsuitTest()
    {
        await Server.WaitAssertion(() =>
        {
            var offering = ProtoMan.EnumeratePrototypes<LoadoutGroupPrototype>().Where(g => g.Loadouts.Contains(BasicLoadout)).ToList();
            Assert.That(offering, Is.Not.Empty, "No loadout group offers the basic hardsuit.");

            var maid = ProtoMan.Index(Loadout);
            var basic = ProtoMan.Index(BasicLoadout);
            Assert.Multiple(() =>
            {
                foreach (var group in offering)
                    Assert.That(group.Loadouts.Count(l => l == Loadout), Is.EqualTo(1), $"{group.ID} does not offer the maid hardsuit once.");

                Assert.That(maid.Equipment["outerClothing"], Is.EqualTo(new EntProtoId(Suit)));
                Assert.That(maid.Price, Is.EqualTo(basic.Price), "The loadout price is not the basic hardsuit's.");
                Assert.That(maid.Effects, Has.Count.EqualTo(basic.Effects.Count), "The loadout gate is not the basic hardsuit's.");
            });
        });
    }

    /// <summary>The EVA vendors sell it at the basic hardsuit's price, for more than a cargo pallet pays for it.</summary>
    [Test]
    public async Task EvaVendorsSellItAtALossToResellersTest()
    {
        var vending = Server.System<VendingMachineSystem>();
        var pricing = Server.System<PricingSystem>();

        await Server.WaitAssertion(() =>
        {
            var coords = SEntMan.GetCoordinates(TargetCoords);
            Assert.Multiple(() =>
            {
                foreach (var machine in new[] { "VendingMachineAstroVend", "VendingMachineAstroVendPOI" })
                {
                    var vendor = SEntMan.SpawnAttachedTo(machine, coords);
                    Assert.That(vending.GetAvailableInventory(vendor).Any(e => e.ID == Suit && e.Amount > 0), $"{machine} does not sell the maid hardsuit.");
                }

                var cost = pricing.GetEstimatedVendPrice(ProtoMan.Index<EntityPrototype>(Suit));
                Assert.That(cost, Is.GreaterThan(0), "The suit has no vending price.");
                Assert.That(cost, Is.EqualTo(pricing.GetEstimatedVendPrice(ProtoMan.Index<EntityPrototype>(BasicSuit))));

                var resale = pricing.GetPrice(SEntMan.SpawnAttachedTo(Suit, coords));
                Assert.That(resale, Is.LessThan(cost), "The suit sells for more than a vendor asks.");
            });
        });
    }

    /// <summary>The suit, its helmet and the helmet's lamp are drawn on the wearer from this suit's own sprites.</summary>
    [Test]
    public async Task HelmetGoesUpAndLightsTest()
    {
        var target = await SpawnTarget("MobHuman");
        var wearer = ToServer(target);
        EntityUid suit = default;

        await Server.WaitAssertion(() =>
        {
            suit = SEntMan.SpawnAttachedTo(Suit, SEntMan.GetCoordinates(TargetCoords));
            Assert.That(Server.System<InventorySystem>().TryEquip(wearer, suit, "outerClothing", force: true), "The suit does not go on.");
            SEntMan.EventBus.RaiseLocalEvent(suit, new ToggleClothingEvent { Performer = wearer });
        });
        await RunTicks(10);

        EntityUid helmet = default;
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<InventorySystem>().TryGetSlotEntity(wearer, "head", out var worn), "The helmet did not go up.");
            helmet = worn!.Value;
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(helmet).EntityPrototype?.ID, Is.EqualTo(Helmet));
        });
        await AssertWorn(target, "outerClothing", "equipped-OUTERCLOTHING");
        await AssertWorn(target, "head", "off-equipped-HELMET");

        await Server.WaitPost(() =>
            Server.System<HandheldLightSystem>().ToggleStatus(wearer, (helmet, SEntMan.GetComponent<HandheldLightComponent>(helmet))));
        await RunTicks(10);
        await AssertWorn(target, "head", "on-equipped-HELMET");
    }

    /// <summary>Nothing else opens these sprites in a test, so a wrong state name would only show on a player's screen.</summary>
    [Test]
    public async Task EverySpriteStateExistsTest()
    {
        await Client.WaitAssertion(() =>
        {
            var cache = Client.ResolveDependency<IResourceCache>();
            var suit = CEntMan.Spawn(Suit);
            var suitSprite = CEntMan.GetComponent<SpriteComponent>(suit).BaseRSI?.Path.ToString();
            var heldSprite = CEntMan.GetComponent<ItemComponent>(suit).RsiPath;
            CEntMan.DeleteEntity(suit);

            Assert.Multiple(() =>
            {
                Assert.That(suitSprite, Does.Contain("maid_hardsuit.rsi"));
                foreach (var (path, state) in new[]
                         {
                             ("_WG/Clothing/OuterClothing/maid_hardsuit.rsi", "icon"),
                             ("_WG/Clothing/Head/maid_hardsuit.rsi", "icon"),
                             (heldSprite ?? "none", "inhand-left"),
                             (heldSprite ?? "none", "inhand-right"),
                         })
                {
                    Assert.That(cache.TryGetResource<RSIResource>(SpriteSpecifierSerializer.TextureRoot / path, out var rsi), $"{path} does not load.");
                    Assert.That(rsi!.RSI.TryGetState(state, out _), $"{path} has no state {state}.");
                }
            });
        });
    }

    private async Task AssertWorn(NetEntity target, string slot, string state)
    {
        await Client.WaitAssertion(() =>
        {
            var uid = ToClient(target);
            var sprite = CEntMan.GetComponent<SpriteComponent>(uid);
            var sprites = CEntMan.System<SpriteSystem>();
            Assert.That(CEntMan.GetComponent<InventorySlotsComponent>(uid).VisualLayerKeys.TryGetValue(slot, out var keys), $"Nothing is drawn in {slot}.");

            var states = new List<string?>();
            foreach (var key in keys!)
            {
                if (!sprites.LayerMapTryGet((uid, sprite), key, out var index, false))
                    continue;

                Assert.That(sprites.LayerGetEffectiveRsi((uid, sprite), index)?.Path.ToString(), Does.Contain("maid_hardsuit.rsi"));
                states.Add(sprites.LayerGetRsiState((uid, sprite), index).Name);
            }

            Assert.That(states, Is.EqualTo(new[] { state }), $"{slot} is drawn wrong.");
        });
    }
}
