#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Client._WG.AdBeacon;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Drydock;
using Content.Server._NF.Shipyard.Systems;
using Content.Server._WG.AdBeacon;
using Content.Server._WG.ShipAccess;
using Content.Server._WG.Shipyard;
using Content.Shared._Mono.Economy;
using Content.Shared._Mono.Economy.Components;
using Content.Shared._WG.AdBeacon;
using Content.Shared._WG.ShipAccess;
using Content.Shared.Cargo.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Lathe;
using Content.Shared.Research.Prototypes;
using Content.Shared.Stacks;
using Content.Shared.VendingMachines;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.AdBeacon;

/// <summary>That anyone aboard can use an ad beacon, what its window accepts, and what survives a ship being copied or sold.</summary>
[TestFixture]
[TestOf(typeof(WGAdBeaconSystem))]
public sealed class WGAdBeaconMachineTest
{
    private const string Beacon = "WGAdBeacon";
    private const string Flatpack = "WGAdBeaconFlatpack";
    private const string Board = "WGAdBeaconMachineCircuitboard";
    private const int Cash = 1000;

    private static readonly WGAdBeaconSettings Advert = new("Burgers! 500 thay each", 800, true);

    [Test]
    public async Task ABoarderRewritesTheAdvertAndTakesTheCash()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var entMan = pair.Server.EntMan;

        await pair.Server.WaitAssertion(() =>
        {
            var ship = map.Grid.Owner;
            entMan.System<WGShipAccessServerSystem>().SetLocked((ship, entMan.EnsureComponent<WGShipAccessComponent>(ship)), true);
            var beacon = SpawnBeacon(entMan, map);
            var boarder = SpawnPerson(entMan, map);
            var credit = entMan.System<SharedCreditReceiverSystem>();

            Send(entMan, beacon, boarder, new WGAdBeaconSaveMessage(Advert));
            AssertAdvert(beacon.Comp);

            UseCash(entMan, map, boarder, beacon);
            Assert.That(credit.GetCashBalance(beacon), Is.EqualTo(Cash), "using cash on the beacon did not put it in.");

            Send(entMan, beacon, boarder, new WGAdBeaconSwitchMessage(true));
            Assert.That(beacon.Comp.Enabled, "a boarder could not switch the beacon on.");
            Send(entMan, beacon, boarder, new WGAdBeaconSwitchMessage(false));
            Assert.That(beacon.Comp.Enabled, Is.False, "a boarder could not switch the beacon off.");

            Send(entMan, beacon, boarder, new ItemSlotButtonPressedEvent("cash_slot", tryInsert: false));
            Assert.That(credit.GetCashBalance(beacon), Is.Zero, "a boarder could not take the cash.");
            Assert.That(HeldCash(entMan, boarder), Is.EqualTo(Cash));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DepositsAddUpToTheLimitAndTheRestStaysInHand()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var entMan = pair.Server.EntMan;
        var credit = entMan.System<SharedCreditReceiverSystem>();
        var limit = WGAdBeaconCVars.MaxCash.DefaultValue;
        EntityUid beacon = default;
        EntityUid person = default;

        await pair.Server.WaitPost(() =>
        {
            beacon = SpawnBeacon(entMan, map);
            person = SpawnPerson(entMan, map);
        });

        await Deposit(Cash);
        await Deposit(Cash);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(credit.GetCashBalance(beacon), Is.EqualTo(2 * Cash), "a second deposit was not added to the first.");
            Assert.That(HeldCash(entMan, person), Is.Zero, "a deposit was swapped for the cash inside.");
        });

        await Deposit(limit);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(credit.GetCashBalance(beacon), Is.EqualTo(limit));
            Assert.That(HeldCash(entMan, person), Is.EqualTo(2 * Cash), "the cash over the limit was not left in hand.");

            Send(entMan, beacon, person, new ItemSlotButtonPressedEvent("cash_slot", tryInsert: false));
            Assert.That(HeldCash(entMan, person), Is.EqualTo(limit + 2 * Cash), "cash was lost or made.");
        });

        await pair.CleanReturnAsync();

        // Spent cash leaves the hand at the end of the tick.
        async Task Deposit(int amount)
        {
            await pair.Server.WaitPost(() => UseCash(entMan, map, person, beacon, amount));
            await pair.RunTicksSync(2);
        }
    }

    [Test]
    public async Task CounterfeitsAreRefused([Values(0, Cash)] int alreadyInside)
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var entMan = pair.Server.EntMan;

        await pair.Server.WaitAssertion(() =>
        {
            var beacon = SpawnBeacon(entMan, map);
            var person = SpawnPerson(entMan, map);
            if (alreadyInside > 0)
                UseCash(entMan, map, person, beacon, alreadyInside);

            var fake = entMan.SpawnAttachedTo("SpaceCashCounterfeit", map.GridCoords);
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(person, fake, checkActionBlocker: false));
            entMan.EventBus.RaiseLocalEvent(beacon, new InteractUsingEvent(person, fake, beacon, map.GridCoords));

            Assert.That(entMan.System<SharedHandsSystem>().IsHolding(person, fake), "the beacon took a counterfeit.");
            Assert.That(entMan.System<SharedCreditReceiverSystem>().GetCashBalance(beacon), Is.EqualTo(alreadyInside),
                "a counterfeit pushed out the cash inside.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ABeaconNeedsCashToBeSwitchedOnButNotToStayOn()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var entMan = pair.Server.EntMan;
        Entity<WGAdBeaconComponent> beacon = default;
        EntityUid person = default;

        await pair.Server.WaitAssertion(() =>
        {
            beacon = SpawnBeacon(entMan, map);
            person = SpawnPerson(entMan, map);
            Send(entMan, beacon, person, new WGAdBeaconSaveMessage(Advert));
            Send(entMan, beacon, person, new WGAdBeaconSwitchMessage(true));
            Assert.That(beacon.Comp.Enabled, Is.False, "an empty beacon was switched on.");

            UseCash(entMan, map, person, beacon);
            Send(entMan, beacon, person, new WGAdBeaconSwitchMessage(true));
            Assert.That(beacon.Comp.Enabled, "a beacon with cash was refused.");
            Send(entMan, beacon, person, new ItemSlotButtonPressedEvent("cash_slot", tryInsert: false));
        });
        await pair.RunSeconds(2.5f);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(beacon.Comp!.Enabled, "a beacon switched off after its cash was withdrawn.");
            Send(entMan, beacon, person, new WGAdBeaconSwitchMessage(false));
            Assert.That(beacon.Comp.Enabled, Is.False, "an empty beacon could not be switched off.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheServerCleansWhatTheWindowSends()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var entMan = pair.Server.EntMan;

        await pair.Server.WaitAssertion(() =>
        {
            var beacon = SpawnBeacon(entMan, map);
            var person = SpawnPerson(entMan, map);

            var text = " Two\nlines " + new string('x', 500);
            Send(entMan, beacon, person, new WGAdBeaconSaveMessage(new WGAdBeaconSettings(text, int.MaxValue, false)));
            Assert.Multiple(() =>
            {
                Assert.That(beacon.Comp.Text, Does.StartWith("Two lines x"));
                Assert.That(beacon.Comp.Text, Has.Length.EqualTo(WGAdBeaconCVars.MaxTextLength.DefaultValue));
                Assert.That(beacon.Comp.ShipRange, Is.EqualTo(WGAdBeaconCVars.ShipRangeMax.DefaultValue));
            });

            Send(entMan, beacon, person, new WGAdBeaconSaveMessage(Advert with { ShipRange = 1 }));
            Assert.That(beacon.Comp.ShipRange, Is.EqualTo(WGAdBeaconCVars.ShipRange.DefaultValue));

            UseCash(entMan, map, person, beacon);
            Send(entMan, beacon, person, new WGAdBeaconSwitchMessage(true));
            Assert.That(beacon.Comp.Enabled);
            Send(entMan, beacon, person, new WGAdBeaconSaveMessage(Advert with { Text = "  " }));
            Assert.That(beacon.Comp.Enabled, Is.False, "a beacon stayed on without an advert.");
            Send(entMan, beacon, person, new WGAdBeaconSwitchMessage(true));
            Assert.That(beacon.Comp.Enabled, Is.False, "a beacon was switched on without an advert.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ACopiedShipKeepsItsSettingsAndCash()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var map = await pair.CreateTestMap();
        var entMan = pair.Server.EntMan;

        await pair.Server.WaitAssertion(() =>
        {
            var ship = SpawnShipWithAdvert(pair, map);
            var shipyard = entMan.System<ShipyardSystem>();
            Assert.That(shipyard.TrySaveShip(ship, out var data), "The ship should copy.");
            entMan.DeleteEntity(ship);
            Assert.That(shipyard.TryAddSavedShip(data!, out var loaded), "The copy should load.");
            entMan.System<UsedShipReinitSystem>().ReinitLoadedShip(loaded!.Value);

            var beacon = FindBeacon(entMan, loaded.Value);
            AssertAdvert(beacon.Comp);
            Assert.That(beacon.Comp.Enabled, "the beacon came back switched off.");
            AssertCashCanBeSpentAndTaken(entMan, beacon);
            entMan.DeleteEntity(loaded.Value);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AResoldShipLosesItsAdvert()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var map = await pair.CreateTestMap();
        var entMan = pair.Server.EntMan;
        var market = entMan.System<UsedShipMarketSystem>();
        UsedShipListing? listing = null;

        await pair.Server.WaitAssertion(() =>
        {
            var ship = SpawnShipWithAdvert(pair, map);
            var station = entMan.SpawnAttachedTo(null, map.GridCoords);
            entMan.AddComponent<UsedShipMarketComponent>(station);
            var known = market.Listings.Count;

            var sold = new ShipSoldEvent(ship, map.Grid.Owner, station, 1000);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref sold);
            Assert.That(market.Listings, Has.Count.EqualTo(known + 1), "Precondition: the sale put the ship on the lot.");
            listing = market.Listings[^1];
        });

        for (var i = 0; i < 600 && !listing!.Ready && !listing.WriteFailed; i++)
            await pair.RunTicksSync(1);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(listing!.Ready, "The copy should be written.");
            Assert.That(entMan.System<ShipyardSystem>().TryAddSavedShip(listing.Data, out var loaded), "The copy should load.");
            entMan.System<UsedShipReinitSystem>().ReinitLoadedShip(loaded!.Value);

            var beacon = FindBeacon(entMan, loaded.Value);
            Assert.That(beacon.Comp.Text, Is.Empty, "the buyer got the seller's advert.");
            Assert.That(beacon.Comp.Enabled, Is.False, "the buyer got a beacon that was on.");
            AssertCashCanBeSpentAndTaken(entMan, beacon);
            market.RemoveListing(listing);
            entMan.DeleteEntity(loaded.Value);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheWindowShowsThePriceAndKeepsUnsavedEdits()
    {
        await using var pair = await PoolManager.GetServerClient();

        await pair.Client.WaitAssertion(() =>
        {
            var window = new WGAdBeaconWindow();
            var saved = new List<WGAdBeaconSettings>();
            var switched = new List<bool>();
            window.OnSave += saved.Add;
            window.OnSwitch += switched.Add;

            var text = window.FindControl<TextEdit>("TextInput");
            var defaults = new WGAdBeaconSettings("Burgers! 500 thay each", 500, false);
            window.UpdateState(new WGAdBeaconState(defaults, false, WGAdBeaconStatus.Off));
            Assert.That(Rope.Collapse(text.TextRope), Is.EqualTo(defaults.Text));
            Assert.That(window.FindControl<Label>("ShipPriceLabel").Text, Does.Contain("500"));

            window.FindControl<SpinBox>("ShipRangeInput").Value = 3000;

            window.UpdateState(new WGAdBeaconState(defaults, false, WGAdBeaconStatus.NoPower));
            Assert.That(window.FindControl<SpinBox>("ShipRangeInput").Value, Is.EqualTo(3000), "an update threw away an unsaved edit.");
            Assert.That(saved, Is.Empty);
            Assert.That(switched, Is.Empty);
            window.Orphan();
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AChangeMadeWhileASaveIsOnItsWayStays()
    {
        await using var pair = await PoolManager.GetServerClient();

        await pair.Client.WaitAssertion(() =>
        {
            var window = new WGAdBeaconWindow();
            var saved = new List<WGAdBeaconSettings>();
            window.OnSave += saved.Add;

            var range = window.FindControl<SpinBox>("ShipRangeInput");
            var save = window.FindControl<Button>("SaveButton");
            var before = new WGAdBeaconSettings("Burgers! 500 thay each", 500, false);
            window.UpdateState(new WGAdBeaconState(before, false, WGAdBeaconStatus.Off));

            range.Value = 3000;
            Press(save);
            Assert.That(saved, Is.EqualTo(new[] { before with { ShipRange = 3000 } }));

            // Changed back before the server answers, with an older state arriving first.
            range.Value = 500;
            window.UpdateState(new WGAdBeaconState(before, false, WGAdBeaconStatus.NoPower));
            window.UpdateState(new WGAdBeaconState(saved[0], false, WGAdBeaconStatus.Off, 1));
            Assert.That(range.Value, Is.EqualTo(500), "the answer to the save threw away a later change.");
            Assert.That(save.Disabled, Is.False, "the later change could not be saved.");

            // The server's own version shows once a save is answered, even if it is the old one.
            Press(save);
            window.UpdateState(new WGAdBeaconState(saved[0], false, WGAdBeaconStatus.Off, 2));
            Assert.That(range.Value, Is.EqualTo(3000), "the window kept settings the server did not take.");
            window.Orphan();
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    [TestCase(WGAdBeaconScreen.NoPower, null)]
    [TestCase(WGAdBeaconScreen.Off, "off-unshaded")]
    [TestCase(WGAdBeaconScreen.On, "on-unshaded")]
    [TestCase(WGAdBeaconScreen.Sending, "sending-unshaded")]
    [TestCase(WGAdBeaconScreen.OutOfFunds, "out-of-funds-unshaded")]
    public async Task TheSpriteShowsTheScreen(WGAdBeaconScreen screen, string? state)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var entMan = pair.Client.EntMan;

        await pair.Client.WaitAssertion(() =>
        {
            var beacon = entMan.Spawn(Beacon, MapCoordinates.Nullspace);
            var sprite = entMan.GetComponent<SpriteComponent>(beacon);
            var appearance = entMan.System<AppearanceSystem>();
            appearance.SetData(beacon, WGAdBeaconVisuals.Screen, screen);
            appearance.OnChangeData(beacon, sprite);

            var sprites = entMan.System<SpriteSystem>();
            Assert.That(sprites.LayerMapTryGet((beacon, sprite), WGAdBeaconVisualLayers.NoPower, out var noPower, false));
            Assert.That(sprites.LayerMapTryGet((beacon, sprite), WGAdBeaconVisualLayers.Screen, out var lit, false));
            Assert.That(sprite[noPower].Visible, Is.EqualTo(state == null));
            Assert.That(sprite[lit].Visible, Is.EqualTo(state != null));
            if (state != null)
                Assert.That(sprite[lit].RsiState.Name, Is.EqualTo(state));

            entMan.DeleteEntity(beacon);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheBoardIsPrintedAndTheFlatpackSold()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var protos = server.ProtoMan;
            var factory = server.EntMan.ComponentFactory;
            Assert.That(protos.Index<EntityPrototype>("CircuitImprinter").TryComp<LatheComponent>(out var lathe, factory));
            var printed = lathe!.StaticPacks.SelectMany(pack => protos.Index(pack).Recipes);
            Assert.That(printed.Select(recipe => protos.Index(recipe).Result?.Id), Does.Contain(Board));

            foreach (var vendor in new[] { "FlatpackVendInventory", "FlatpackVendPremiumInventory" })
            {
                var stock = protos.Index<VendingMachineInventoryPrototype>(vendor).StartingInventory;
                Assert.That(stock.Keys.Select(id => id.ToString()), Does.Contain(Flatpack), vendor);
            }

            Assert.That(protos.Index<EntityPrototype>(Flatpack).TryComp<StaticPriceComponent>(out var price, factory));
            Assert.That(price!.VendPrice, Is.EqualTo(2000));
        });

        await pair.CleanReturnAsync();
    }

    private static void Press(BaseButton button)
    {
        var args = new BaseButton.ButtonEventArgs(button,
            new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, BoundKeyState.Up, default, true, default, default));
        var field = typeof(BaseButton).GetField("OnPressed", BindingFlags.Instance | BindingFlags.NonPublic)!;
        ((Action<BaseButton.ButtonEventArgs>) field.GetValue(button)!).Invoke(args);
    }

    private static Entity<WGAdBeaconComponent> SpawnBeacon(IEntityManager entMan, TestMapData map)
    {
        var beacon = entMan.SpawnAttachedTo(Beacon, map.GridCoords);
        return (beacon, entMan.GetComponent<WGAdBeaconComponent>(beacon));
    }

    private static EntityUid SpawnPerson(IEntityManager entMan, TestMapData map)
    {
        return entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
    }

    private static EntityUid SpawnShipWithAdvert(TestPair pair, TestMapData map)
    {
        var entMan = pair.Server.EntMan;
        var ship = entMan.System<SharedMapSystem>().CreateGridEntity(map.MapId).Owner;
        DrydockTest.SetFloor(pair, ship, 3);
        entMan.System<SharedTransformSystem>().SetWorldPosition(ship, new Vector2(100f, 0f));

        var beacon = DrydockTest.SpawnAnchored(pair, ship, Beacon, new Vector2i(1, 1));
        var comp = entMan.GetComponent<WGAdBeaconComponent>(beacon);
        comp.Text = Advert.Text;
        comp.ShipRange = Advert.ShipRange;
        comp.ShowShip = Advert.ShowShip;
        var cash = entMan.SpawnAttachedTo("SpaceCash1000", new EntityCoordinates(ship, new Vector2(0.5f, 0.5f)));
        var slot = entMan.GetComponent<CreditReceiverComponent>(beacon).CashSlotName;
        Assert.That(entMan.System<ItemSlotsSystem>().TryInsert(beacon, slot, cash, null), "Precondition: the cash went in.");
        Assert.That(entMan.System<WGAdBeaconSystem>().TrySetEnabled((beacon, comp), true));
        return ship;
    }

    private static Entity<WGAdBeaconComponent> FindBeacon(IEntityManager entMan, EntityUid ship)
    {
        var aboard = entMan.GetComponent<TransformComponent>(ship).ChildEnumerator;
        while (aboard.MoveNext(out var child))
        {
            if (entMan.TryGetComponent<WGAdBeaconComponent>(child, out var beacon))
                return (child, beacon);
        }

        throw new AssertionException("The copy should carry its beacon.");
    }

    private static void AssertAdvert(WGAdBeaconComponent beacon)
    {
        Assert.Multiple(() =>
        {
            Assert.That(beacon.Text, Is.EqualTo(Advert.Text));
            Assert.That(beacon.ShipRange, Is.EqualTo(Advert.ShipRange));
            Assert.That(beacon.ShowShip, Is.EqualTo(Advert.ShowShip));
        });
    }

    private static void AssertCashCanBeSpentAndTaken(IEntityManager entMan, EntityUid beacon)
    {
        var credit = entMan.System<SharedCreditReceiverSystem>();
        Assert.That(credit.GetCashBalance(beacon), Is.EqualTo(Cash), "the cash didn't come back.");
        Assert.That(credit.TryCashPayment(beacon, 100, out _), "the cash couldn't pay for an advert.");
        Assert.That(credit.GetCashBalance(beacon), Is.EqualTo(Cash - 100));

        var slot = entMan.GetComponent<CreditReceiverComponent>(beacon).CashSlotName;
        Assert.That(entMan.System<ItemSlotsSystem>().TryEject(beacon, slot, null, out _), "the cash couldn't be taken out.");
        Assert.That(credit.GetCashBalance(beacon), Is.Zero);
    }

    private static void UseCash(IEntityManager entMan, TestMapData map, EntityUid user, EntityUid beacon, int amount = Cash)
    {
        var cash = entMan.SpawnAttachedTo("SpaceCash1000", map.GridCoords);
        entMan.System<SharedStackSystem>().SetCount(cash, amount);
        Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(user, cash), "Precondition: the cash is in hand.");
        entMan.System<SharedInteractionSystem>()
            .InteractUsing(user, cash, beacon, map.GridCoords, checkCanInteract: false, checkCanUse: false);
    }

    private static int HeldCash(IEntityManager entMan, EntityUid user)
    {
        var total = 0;
        foreach (var held in entMan.System<SharedHandsSystem>().EnumerateHeld(user))
        {
            if (entMan.HasComponent<CashComponent>(held))
                total += entMan.GetComponent<StackComponent>(held).Count;
        }

        return total;
    }

    private static void Send(IEntityManager entMan, EntityUid beacon, EntityUid actor, BoundUserInterfaceMessage message)
    {
        message.Actor = actor;
        message.UiKey = WGAdBeaconUiKey.Key;
        message.Entity = entMan.GetNetEntity(beacon);
        entMan.EventBus.RaiseLocalEvent(beacon, (object) message);
    }
}
