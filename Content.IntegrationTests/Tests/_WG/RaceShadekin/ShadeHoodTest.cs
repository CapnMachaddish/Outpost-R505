#nullable enable
using System.Threading.Tasks;
using Content.Client.Overlays;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.RaceShadekin;
using Content.Shared._Starlight.Shadekin;
using Content.Shared._WG.RaceShadekin.ShadeHood;
using Content.Shared.Clothing.Components;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.NightVision;
using Content.Shared.Overlays;
using Content.Shared.VendingMachines;
using NUnit.Framework;
using Robust.Client.Graphics;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceShadekin;

/// <summary>A shade hood takes two seconds to pull up, weakens the light by two steps and costs a Shadekin its night vision.</summary>
[TestFixture]
[TestOf(typeof(WGShadeHoodSystem))]
public sealed class ShadeHoodTest : WolfmedGameTest
{
    /// <summary>One test puts the player in the body, which another test shouldn't find.</summary>
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private const string Cloak = "WGClothingNeckShadeHood";
    private static readonly ProtoId<VendingMachineInventoryPrototype> ClothesMate = "ClothesMateInventory";

    private EntityUid _body;
    private EntityUid _cloak;

    private bool HoodUp => SEntMan.System<WGShadekinShadeSystem>().EyesCovered(_body);

    private void Toggle() => SEntMan.EventBus.RaiseLocalEvent(_cloak, new ToggleClothingEvent { Performer = _body });

    private async Task Dress()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            _body = SEntMan.SpawnAttachedTo("MobShadekin", map.GridCoords);
            _cloak = SEntMan.SpawnAttachedTo(Cloak, map.GridCoords);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(_body, _cloak, "neck", force: true), Is.True);
        });
        await RunSeconds(2);
    }

    [Test]
    public async Task GoesUpSlowlyAndCoversTheEyes()
    {
        await Dress();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<NightVisionComponent>(_body).Enabled, Is.True, "a cloak with the hood down covers the eyes");
            Toggle();
            Assert.That(HoodUp, Is.False, "the hood went up at once");
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() => Assert.That(HoodUp, Is.False, "the hood went up too soon"));
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(HoodUp, Is.True, "the hood never went up");
            Assert.That(SEntMan.GetComponent<ShadekinComponent>(_body).CurrentState, Is.EqualTo(ShadekinState.Dark));
            Assert.That(SEntMan.GetComponent<NightVisionComponent>(_body).Enabled, Is.False, "it sees through the hood");
            Toggle();
            Assert.That(HoodUp, Is.False, "pushing it back takes time");
        });
        await RunSeconds(2);
        await Server.WaitAssertion(() => Assert.That(SEntMan.GetComponent<NightVisionComponent>(_body).Enabled, Is.True));
    }

    /// <summary>Someone else pulls the hood down. Their wait must not leave the wearer one toggle for free.</summary>
    [Test]
    public async Task AnothersHandsDontSaveTheWait()
    {
        await Dress();
        await Server.WaitAssertion(Toggle);
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(HoodUp, Is.True);
            var other = SEntMan.SpawnAttachedTo("MobHuman", SEntMan.GetComponent<TransformComponent>(_body).Coordinates);
            var pull = new DoAfterArgs(SEntMan, other, 1f, new ToggleClothingDoAfterEvent(), _cloak, _body);
            Assert.That(SEntMan.System<SharedDoAfterSystem>().TryStartDoAfter(pull), Is.True);
        });
        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(HoodUp, Is.False, "Precondition: the hood was pulled down.");
            Toggle();
            Assert.That(HoodUp, Is.False, "the hood went straight back up");
        });
        await RunSeconds(3);
        await Server.WaitAssertion(() => Assert.That(HoodUp, Is.True));
    }

    /// <summary>A wait to pull the hood down that ends after the wearer lowered it doesn't put it up.</summary>
    [Test]
    public async Task AWaitFromBeforeItCameDownIsWasted()
    {
        await Dress();
        await Server.WaitAssertion(Toggle);
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            var other = SEntMan.SpawnAttachedTo("MobHuman", SEntMan.GetComponent<TransformComponent>(_body).Coordinates);
            var pull = new DoAfterArgs(SEntMan, other, 2f, new ToggleClothingDoAfterEvent(), _cloak, _body);
            Assert.That(SEntMan.System<SharedDoAfterSystem>().TryStartDoAfter(pull), Is.True);
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Toggle();
            Assert.That(HoodUp, Is.False);
        });
        await RunSeconds(2);
        await Server.WaitAssertion(() => Assert.That(HoodUp, Is.False, "the old wait put the hood up"));
    }

    /// <summary>Handed to someone else during the wait, the cloak doesn't throw its hood up on them.</summary>
    [Test]
    public async Task TheWaitStaysWithItsWearer()
    {
        await Dress();
        EntityUid other = default;
        await Server.WaitAssertion(() =>
        {
            other = SEntMan.SpawnAttachedTo("MobShadekin", SEntMan.GetComponent<TransformComponent>(_body).Coordinates);
            Toggle();
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            var inventory = SEntMan.System<InventorySystem>();
            Assert.That(inventory.TryUnequip(_body, "neck", force: true), Is.True);
            Assert.That(inventory.TryEquip(other, _cloak, "neck", force: true), Is.True);
        });
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<WGShadekinShadeSystem>().EyesCovered(other), Is.False, "the hood went up on someone else"));
    }

    /// <summary>What a Shadekin with the goggles on sees: nothing under the hood, and the goggles again after it.</summary>
    [Test]
    public async Task GogglesDontWorkUnderTheHood()
    {
        await Dress();
        EntityUid goggles = default;
        await Server.WaitAssertion(() =>
        {
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, _body);
            goggles = SEntMan.SpawnAttachedTo("ClothingEyesNightVisionGoggles", SEntMan.GetComponent<TransformComponent>(_body).Coordinates);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(_body, goggles, "eyes", force: true), Is.True);
            SEntMan.System<SharedNightVisionSystem>().SetEnabled(goggles, true, _body);
        });
        await RunSeconds(1);
        var overlays = Client.ResolveDependency<IOverlayManager>();
        await Client.WaitAssertion(() => Assert.That(overlays.HasOverlay<NightVisionOverlay>(), Is.True));

        await Server.WaitAssertion(Toggle);
        await RunSeconds(4);
        await Server.WaitAssertion(() =>
        {
            Assert.That(HoodUp, Is.True);
            Assert.That(SEntMan.GetComponent<NightVisionComponent>(goggles).Enabled, Is.True, "Precondition: the goggles are still on.");
        });
        await Client.WaitAssertion(() => Assert.That(overlays.HasOverlay<NightVisionOverlay>(), Is.False, "the goggles see through the hood"));

        await Server.WaitAssertion(Toggle);
        await RunSeconds(1);
        await Client.WaitAssertion(() => Assert.That(overlays.HasOverlay<NightVisionOverlay>(), Is.True, "the goggles didn't come back"));
    }

    [Test]
    public async Task TakesTwoStepsOffTheLight()
    {
        await Dress();
        await Server.WaitAssertion(Toggle);
        await RunSeconds(4);
        await Server.WaitAssertion(() =>
        {
            Assert.That(HoodUp, Is.True);
            var shade = SEntMan.System<WGShadekinShadeSystem>();
            Assert.Multiple(() =>
            {
                Assert.That(shade.Felt(_body, ShadekinState.Extreme), Is.EqualTo(ShadekinState.Annoying));
                Assert.That(shade.Felt(_body, ShadekinState.High), Is.EqualTo(ShadekinState.Low));
                Assert.That(shade.Felt(_body, ShadekinState.Annoying), Is.EqualTo(ShadekinState.Low));
                Assert.That(shade.Felt(_body, ShadekinState.Low), Is.EqualTo(ShadekinState.Low), "a lit room heals under the hood");
                Assert.That(shade.Felt(_body, ShadekinState.Dark), Is.EqualTo(ShadekinState.Dark));
            });

            var umbrella = SEntMan.SpawnAttachedTo("FlashlightUmbrella", SEntMan.GetComponent<TransformComponent>(_body).Coordinates);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(_body, umbrella), Is.True);
            Assert.That(shade.Felt(_body, ShadekinState.Extreme), Is.EqualTo(ShadekinState.Annoying), "an umbrella adds to the hood");
        });
    }

    /// <summary>A sunhat worn or an umbrella held takes one step off, both together no more, and leaves the eyes free.</summary>
    [Test]
    public async Task SunhatsAndUmbrellasShadeToo()
    {
        await Dress();
        await Server.WaitAssertion(() =>
        {
            var shade = SEntMan.System<WGShadekinShadeSystem>();
            var hands = SEntMan.System<SharedHandsSystem>();
            var inventory = SEntMan.System<InventorySystem>();
            var spot = SEntMan.GetComponent<TransformComponent>(_body).Coordinates;
            var hat = SEntMan.SpawnAttachedTo("ClothingHeadHatStrawHat", spot);
            var umbrella = SEntMan.SpawnAttachedTo("FlashlightUmbrella", spot);

            Assert.That(shade.Felt(_body, ShadekinState.High), Is.EqualTo(ShadekinState.High), "Precondition: something shades it already.");
            Assert.That(hands.TryPickupAnyHand(_body, hat), Is.True);
            Assert.That(shade.Felt(_body, ShadekinState.High), Is.EqualTo(ShadekinState.High), "a hat in the hand shades it");
            Assert.That(inventory.TryEquip(_body, hat, "head", force: true), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(shade.Felt(_body, ShadekinState.High), Is.EqualTo(ShadekinState.Annoying));
                Assert.That(shade.Felt(_body, ShadekinState.Low), Is.EqualTo(ShadekinState.Low), "a lit room heals under the hat");
                Assert.That(shade.EyesCovered(_body), Is.False);
            });

            Assert.That(hands.TryPickupAnyHand(_body, umbrella), Is.True);
            Assert.That(shade.Felt(_body, ShadekinState.High), Is.EqualTo(ShadekinState.Annoying), "a hat and an umbrella take two steps");
            Assert.That(inventory.TryUnequip(_body, "head", force: true), Is.True);
            Assert.That(shade.Felt(_body, ShadekinState.High), Is.EqualTo(ShadekinState.Annoying), "the umbrella does nothing");
            Assert.That(hands.TryDrop(_body, umbrella, checkActionBlocker: false), Is.True);
            Assert.That(shade.Felt(_body, ShadekinState.High), Is.EqualTo(ShadekinState.High));
        });
    }

    /// <summary>Everything on the list exists, and every hat on it can be worn on the head.</summary>
    [Test]
    public async Task EveryListedHatIsAHat()
    {
        await Server.WaitAssertion(() =>
        {
            var list = new WGSunShadeComponent();
            Assert.That(list.Hats, Is.Not.Empty);
            Assert.Multiple(() =>
            {
                foreach (var hat in list.Hats)
                {
                    Assert.That(SProtoMan.TryIndex(hat, out var proto), Is.True, $"{hat} doesn't exist.");
                    if (proto != null && proto.TryComp<ClothingComponent>(out var clothing, SEntMan.ComponentFactory))
                        Assert.That(clothing.Slots.HasFlag(SlotFlags.HEAD), Is.True, $"{hat} isn't worn on the head.");
                    else
                        Assert.Fail($"{hat} isn't clothing.");
                }

                foreach (var item in list.Held)
                {
                    Assert.That(SProtoMan.HasIndex(item), Is.True, $"{item} doesn't exist.");
                }
            });
        });
    }

    [Test]
    public async Task TheClothesMateSellsIt()
    {
        await Server.WaitAssertion(() => Assert.That(SProtoMan.Index(ClothesMate).StartingInventory.ContainsKey(Cloak), Is.True));
    }
}
