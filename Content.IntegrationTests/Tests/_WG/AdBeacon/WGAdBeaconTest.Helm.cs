#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.AdBeacon;
using Content.Client._WG.Cockpit;
using Content.Client._WG.Hailing;
using Content.Client.Shuttles.UI;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._WG.AdBeacon;
using Content.Server._WG.Hailing;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._WG.AdBeacon;
using Content.Shared._WG.Hailing;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Player;
using WGHelmBroadcastSystem = Content.Server._WG.AdBeacon.WGHelmBroadcastSystem;

namespace Content.IntegrationTests.Tests._WG.AdBeacon;

/// <summary>What an advert does at the helm it is delivered to.</summary>
public sealed partial class WGAdBeaconTest
{
    private HailingSystem Hailing => SEntMan.System<HailingSystem>();

    [Test]
    public async Task ABroadcastLeavesTheHelmFreeToBeHailed()
    {
        await SetupFlownHelm(showShip: true);
        await RunSeconds(OneCheck);
        await AssertCash(Cash - Price);

        await Server.WaitAssertion(() =>
        {
            var broadcast = Broadcasts().Single();
            Assert.That(broadcast.Text, Is.EqualTo(Text));
            Assert.That(broadcast.Ship?.Entity, Is.EqualTo(SEntMan.GetNetEntity(_ship)));
            Assert.That(Hailing.GetState(_helm), Is.Null, "a broadcast made the helm busy.");
            Assert.That(Hailing.HasFreeConsole(_target), "a broadcast left the ship with no console to ring.");
        });
        await AssertKeyReads("hail-key-broadcast");

        await HailTheHelm();
        await Server.WaitAssertion(() => Assert.That(Hailing.GetState(_helm), Is.EqualTo(HailState.Ringing),
            "a hail did not ring while a broadcast was on show."));
        await AssertKeyReads("hail-key-incoming");
        await Client.WaitAssertion(() =>
        {
            var strip = new HailStrip();
            strip.SetConsole(ClientHelm());
            Assert.That(Find<Label>(strip, "HailStripStatus").Text, Does.Not.Contain(Text),
                "the strip showed the broadcast over a ringing hail.");
            Assert.That(Find<Button>(strip, "HailStripPrimary").Text, Is.EqualTo(Loc.GetString("hail-strip-answer")));
        });
    }

    [Test]
    public async Task ABroadcastDuringACallGoesOnlyToTheList()
    {
        await SetupPilotedShip(Near);
        await HailTheHelm();
        await UseHelmChannel(showShip: true);
        await RunSeconds(OneCheck);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Hailing.GetState(_helm), Is.EqualTo(HailState.Ringing), "the hail stopped, so the test proves nothing.");
            Assert.That(Broadcasts(), Has.Count.EqualTo(1), "the broadcast did not reach the list.");
            Hailing.Answer(_helm, _body, false);
            Assert.That(Hailing.GetState(_helm), Is.Null);
        });
        await AssertKeyReads("hail-console-button");
    }

    [Test]
    public async Task AnAdvertAfterACallIsReadFromTheList([Values] bool fromCockpit)
    {
        const float endedNotice = 7f;
        await SetupPilotedShip(Near);
        await Server.WaitPost(() =>
        {
            // The ship's one advert has to wait until the call is over.
            Ads.ShipChannel = null;
            SEntMan.System<SharedUserInterfaceSystem>().OpenUi(_helm, ShuttleConsoleUiKey.Key, _body);
        });
        await RunTicksSync(10);

        HailKey key = default!;
        DefaultWindow cockpit = default!;
        await Client.WaitPost(() =>
        {
            var console = OpenWindow<ShuttleConsoleWindow>();
            key = Find<HailKey>(console, "HailButton");

            // The strip joins the row beside the first caption it finds, as in the cockpit.
            var body = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical };
            body.AddChild(new Label { Text = "Communications" });
            var housing = new BoxContainer();
            housing.AddChild(body);
            cockpit = new DefaultWindow { MinSize = new Vector2(400f, 200f) };
            cockpit.AddChild(housing);
            cockpit.OpenCentered();
            console.WgHailJoinComms(housing, new WGCockpitLease());
        });

        await HailTheHelm();
        await RunTicksSync(20);
        await Click(key);
        await RunTicksSync(5);
        await Server.WaitPost(() => Hailing.Answer(_helm, _body, false));
        await RunSeconds(endedNotice);
        await Client.WaitAssertion(() =>
        {
            var window = OpenWindow<HailWindow>();
            Assert.That(window.FindControl<BoxContainer>("CallBox").Visible, "the call log was gone, so the test proves nothing.");
            window.Close();
        });

        await UseHelmChannel(showShip: true);
        await RunSeconds(OneCheck);
        await RunTicksSync(20);
        Button read = default!;
        await Client.WaitAssertion(() =>
        {
            read = Find<Button>(cockpit, "HailStripPrimary");
            Assert.That(read.Text, Is.EqualTo(Loc.GetString("hail-strip-read")));
            Assert.That(key.Text, Is.EqualTo(Loc.GetString("hail-key-broadcast")));
        });

        await Click(fromCockpit ? read : key);
        await Client.WaitAssertion(() =>
        {
            var window = OpenWindow<HailWindow>();
            Assert.That(window.FindControl<BoxContainer>("ContactsBox").Visible, "the old call log hid the advert.");
            Assert.That(window.FindControl<BoxContainer>("CallBox").Visible, Is.False);
            cockpit.Close();
        });
        await Server.WaitPost(() => SEntMan.System<SharedUserInterfaceSystem>().CloseUi(_helm, ShuttleConsoleUiKey.Key, _body));
        await RunTicksSync(5);
    }

    [Test]
    public async Task AnEmptyHelmWaitsForAPilot()
    {
        await SetupFlownHelm(showShip: true);
        await Server.WaitPost(() =>
            SEntMan.System<ShuttleConsoleSystem>().RemovePilot(_body));
        await RunSeconds(OneCheck);
        await Server.WaitAssertion(() => Assert.That(Broadcasts(), Is.Empty, "a helm nobody flies got a broadcast."));
        await AssertCash(Cash);

        await Server.WaitPost(TakeHelm);
        await RunSeconds(OneCheck);
        await Server.WaitAssertion(() => Assert.That(Broadcasts(), Has.Count.EqualTo(1),
            "the broadcast did not arrive once somebody took the helm."));
        await AssertCash(Cash - Price);
    }

    [Test]
    public async Task EveryFlownHelmOnAShipSharesOneCharge()
    {
        await SetupFlownHelm(showShip: true);
        var copilot = (await Server.AddDummySessions(1)).Single();
        EntityUid second = default;
        await Server.WaitAssertion(() =>
        {
            second = SpawnHelm(_target);
            var body = SEntMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(_target, new Vector2(2.5f, 1.5f)));
            Assert.That(Server.PlayerMan.SetAttachedEntity(copilot, body));
            SEntMan.EnsureComponent<PilotComponent>(body);
            SEntMan.System<ShuttleConsoleSystem>().AddPilot(second, body, SEntMan.GetComponent<ShuttleConsoleComponent>(second));
        });
        await RunSeconds(OneCheck);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Broadcasts(), Has.Count.EqualTo(1));
            Assert.That(SEntMan.TryGetComponent(second, out WGHelmBroadcastsComponent? comp), "the second flown helm got nothing.");
            Assert.That(comp!.Broadcasts, Has.Count.EqualTo(1));
        });
        await AssertCash(Cash - Price);
    }

    [Test]
    public async Task AHelmWithoutPowerIsNotCharged()
    {
        await SetupFlownHelm(showShip: true);
        await Server.WaitPost(() => SEntMan.GetComponent<ApcPowerReceiverComponent>(_helm).Powered = false);
        await Server.WaitAssertion(() =>
        {
            var channel = SEntMan.System<WGHelmBroadcastSystem>();
            Assert.That(channel.Reaches(_target), Is.False, "a dead helm counted as able to show an advert.");

            SEntMan.GetComponent<ApcPowerReceiverComponent>(_helm).Powered = true;
            Assert.That(channel.Reaches(_target), "the helm was refused with power, so the test proves nothing.");
        });
    }

    [Test]
    [TestCase(false, IFFFlags.None)]
    [TestCase(true, IFFFlags.HideLabel)]
    [TestCase(true, IFFFlags.Hide)]
    public async Task AnUnnamedAdvertSendsNoShip(bool showShip, IFFFlags flags)
    {
        await SetupFlownHelm(showShip, flags);
        await RunSeconds(OneCheck);
        await RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            var broadcast = CEntMan.GetComponent<WGHelmBroadcastsComponent>(ClientHelm()).Broadcasts.Single();
            Assert.That(broadcast.Ship, Is.Null, "the client was sent the ship behind an unnamed advert.");
            Assert.That(broadcast.Sender, Is.EqualTo(Loc.GetString("wg-ad-broadcast-anonymous")));

            var entry = List().FindControl<BoxContainer>("Entries").Children.Single();
            Assert.That(Find<Button>(entry, "HailButton").Visible, Is.False, "an unnamed advert could be hailed.");
            Assert.That(Find<Button>(entry, "DismissButton").Visible);
        });
    }

    [Test]
    public async Task ABroadcastIsHeadedWithTheShipAndItsPosition()
    {
        await SetupFlownHelm(showShip: true);
        await Server.WaitPost(() =>
            SEntMan.System<SharedTransformSystem>().SetWorldPosition(_ship, new Vector2(10f, -5f)));
        await RunSeconds(OneCheck);
        await RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            var sender = CEntMan.GetComponent<WGHelmBroadcastsComponent>(ClientHelm()).Broadcasts.Single().Sender;
            var entry = List().FindControl<BoxContainer>("Entries").Children.Single();
            Assert.That(Find<RichTextLabel>(entry, "SenderLabel").GetFormattedMessage()!.ToString(), Is.EqualTo(sender));
            Assert.That(Find<Label>(entry, "PositionLabel").Text, Is.EqualTo("(10, -5)"));
        });
    }

    [Test]
    public async Task MarkupInAnAdvertIsPlainText()
    {
        const string markup = "[color=red]Burgers[/color]";
        await SetupFlownHelm(showShip: true);
        await Server.WaitPost(() => SEntMan.GetComponent<WGAdBeaconComponent>(_beacon).Text = markup);
        await RunSeconds(OneCheck);
        await RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            var entry = List().FindControl<BoxContainer>("Entries").Children.Single();
            Assert.That(Find<RichTextLabel>(entry, "AdvertLabel").GetFormattedMessage()!.ToString(), Is.EqualTo(markup),
                "the list read an advert's markup.");
        });
    }

    [Test]
    public async Task BlockAdsHidesBroadcastsAlreadyReceived()
    {
        await SetupFlownHelm(showShip: true);
        await RunSeconds(OneCheck);
        await AssertKeyReads("hail-key-broadcast");
        await Client.WaitAssertion(() =>
            Assert.That(List().FindControl<BoxContainer>("Entries").ChildCount, Is.EqualTo(1)));

        await Server.WaitPost(() => SwitchShipBlockAds(true));
        await AssertKeyReads("hail-console-button");
        await Client.WaitAssertion(() =>
        {
            Assert.That(List().FindControl<BoxContainer>("Entries").ChildCount, Is.Zero);
            Assert.That(List().FindControl<CheckBox>("BlockAdsBox").Pressed);
        });
    }

    [Test]
    public async Task AHelmKeepsFiveBroadcastsAndDismissesOne()
    {
        await SetupFlownHelm(showShip: true);
        await Server.WaitAssertion(() =>
        {
            var channel = SEntMan.System<WGHelmBroadcastSystem>();
            for (var i = 0; i < WGHelmBroadcastsComponent.MaxBroadcasts + 1; i++)
            {
                var ship = SpawnShip(new Vector2(0f, 100f * (i + 1)));
                channel.Deliver(new WGAdvert(ship, _beacon, $"Advert {i}", true), _target);
            }

            Assert.That(Broadcasts().Select(b => b.Text),
                Is.EqualTo(new[] { "Advert 1", "Advert 2", "Advert 3", "Advert 4", "Advert 5" }));

            var dismiss = new WGBroadcastDismissMessage(Broadcasts()[1].Id)
            {
                Actor = _body,
                UiKey = ShuttleConsoleUiKey.Key,
                Entity = SEntMan.GetNetEntity(_helm),
            };
            SEntMan.EventBus.RaiseLocalEvent(_helm, (object) dismiss);

            Assert.That(Broadcasts().Select(b => b.Text),
                Is.EqualTo(new[] { "Advert 1", "Advert 3", "Advert 4", "Advert 5" }));
        });
    }

    [Test]
    public async Task AShipsNewAdvertReplacesItsLastOne([Values] bool showShip)
    {
        await SetupFlownHelm(showShip);
        await Server.WaitAssertion(() =>
        {
            var channel = SEntMan.System<WGHelmBroadcastSystem>();
            var rival = SpawnShip(new Vector2(0f, 300f));
            channel.Deliver(new WGAdvert(_ship, _beacon, "First", showShip), _target);
            var first = Broadcasts().Single().Id;
            channel.Deliver(new WGAdvert(rival, _beacon, "Rival", showShip), _target);
            channel.Deliver(new WGAdvert(_ship, _beacon, "Second", showShip), _target);

            Assert.That(Broadcasts().Select(b => b.Text), Is.EqualTo(new[] { "Rival", "Second" }));
            Assert.That(Broadcasts()[^1].Id, Is.Not.EqualTo(first), "a new advert has to count as new to flash again.");
        });
    }

    [Test]
    public async Task OnlyAShipInHailingRangeCanBeHailedFromTheList()
    {
        await SetupFlownHelm(showShip: true);
        await RunSeconds(OneCheck);
        await RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            var list = List();
            var hail = Find<Button>(list.FindControl<BoxContainer>("Entries").Children.Single(), "HailButton");
            var target = new HailTarget { Ship = SEntMan.GetNetEntity(_ship), Name = "Advertiser", Distance = 300f };

            Assert.That(hail.Disabled, "a ship the console can't reach could be hailed.");
            list.UpdateTargets(new List<HailTarget> { target });
            Assert.That(hail.Disabled, Is.False, "a ship in range could not be hailed.");
            target.Busy = true;
            list.UpdateTargets(new List<HailTarget> { target });
            Assert.That(hail.Disabled, "a busy ship could be hailed.");
            list.UpdateTargets(new List<HailTarget>());
            Assert.That(hail.Disabled, "a ship that left range could still be hailed.");
        });
    }

    [Test]
    public async Task AShipsBlockAdsSwitchesOffAfterTwoHours()
    {
        await SetupFlownHelm(showShip: true);
        await Server.WaitAssertion(() =>
        {
            SwitchShipBlockAds(true);
            var block = SEntMan.GetComponent<WGShipBlockAdsComponent>(_target);
            Assert.That(block.Until - SGameTiming.CurTime, Is.EqualTo(TimeSpan.FromHours(2)));
            Assert.That(SEntMan.HasComponent<WGShipBlockAdsComponent>(_ship), Is.False, "another ship was switched too.");
        });
        await RunSeconds(OneCheck);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Broadcasts(), Is.Empty, "a ship with Block Ads on got a broadcast.");
            SEntMan.GetComponent<WGShipBlockAdsComponent>(_target).Until = SGameTiming.CurTime;
        });
        await RunSeconds(OneCheck);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WGShipBlockAdsComponent>(_target), Is.False, "Block Ads stayed on past its two hours.");
            Assert.That(Broadcasts(), Has.Count.EqualTo(1), "the waiting broadcast did not arrive.");
        });
    }

    [Test]
    public async Task ABlockAdsClickShowsAtOnceAndWaitsForTheServer([Values] bool confirmed)
    {
        await SetupFlownHelm(showShip: true);
        await RunSeconds(OneCheck);
        WGBroadcastList list = default!;
        CheckBox box = default!;
        DefaultWindow window = default!;
        var requests = new List<bool>();
        await Client.WaitPost(() =>
        {
            list = List();
            list.BlockAdsRequested += requests.Add;
            box = list.FindControl<CheckBox>("BlockAdsBox");
            window = new DefaultWindow { MinSize = new Vector2(400f, 300f) };
            window.AddChild(list);
            window.OpenCentered();
        });
        await RunTicksSync(5);
        await AssertBlocked(false, "the list started out blocked, so the test proves nothing.");

        await Click(box);
        Assert.That(requests, Is.EqualTo(new[] { true }));
        await AssertBlocked(true, "the click was undone before the server answered.");

        if (confirmed)
            await Server.WaitPost(() => SwitchShipBlockAds(true));
        await RunTicksSync(5);
        await Task.Delay(WGBroadcastList.ConfirmTime + TimeSpan.FromSeconds(0.1));
        await AssertBlocked(confirmed, "the switch did not settle on the server's answer.");
        await Client.WaitPost(() => window.Close());

        async Task AssertBlocked(bool blocked, string message)
        {
            await Client.WaitAssertion(() =>
            {
                // Refreshes the list as its poll does.
                list.SetConsole(ClientHelm());
                Assert.That(box.Pressed, Is.EqualTo(blocked), message);
                Assert.That(list.FindControl<BoxContainer>("Entries").ChildCount, Is.EqualTo(blocked ? 0 : 1), message);
            });
        }
    }

    private void SwitchShipBlockAds(bool blocked)
    {
        var message = new WGShipBlockAdsMessage(blocked)
        {
            Actor = _body,
            UiKey = ShuttleConsoleUiKey.Key,
            Entity = SEntMan.GetNetEntity(_helm),
        };
        SEntMan.EventBus.RaiseLocalEvent(_helm, (object) message);
    }

    private async Task SetupFlownHelm(bool showShip, IFFFlags flags = IFFFlags.None)
    {
        await SetupPilotedShip(Near);
        await UseHelmChannel(showShip, flags);
    }

    private async Task UseHelmChannel(bool showShip, IFFFlags flags = IFFFlags.None)
    {
        await Server.WaitPost(() =>
        {
            SEntMan.GetComponent<WGAdBeaconComponent>(_beacon).ShowShip = showShip;
            if (flags != IFFFlags.None)
                SEntMan.System<SharedShuttleSystem>().AddIFFFlag(_ship, flags);

            Ads.ShipChannel = SEntMan.System<WGHelmBroadcastSystem>();
        });
    }

    private async Task HailTheHelm()
    {
        await Server.WaitAssertion(() =>
        {
            var caller = SpawnHelm(_ship);
            var npc = SEntMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(_ship, new Vector2(2.5f, 2.5f)));
            Assert.That(Hailing.TryHailAutomated(caller, npc, _target), "the hail never started.");
        });
    }

    private List<WGHelmBroadcast> Broadcasts()
    {
        return SEntMan.TryGetComponent(_helm, out WGHelmBroadcastsComponent? comp) ? comp.Broadcasts : new();
    }

    private EntityUid ClientHelm()
    {
        return CEntMan.GetEntity(SEntMan.GetNetEntity(_helm));
    }

    private T OpenWindow<T>() where T : Control
    {
        return Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.OfType<T>().Single();
    }

    private WGBroadcastList List()
    {
        var list = new WGBroadcastList();
        list.SetConsole(ClientHelm());
        return list;
    }

    private async Task AssertKeyReads(string caption)
    {
        await RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            // The console's XAML gives the key its idle caption.
            var key = new HailKey { Text = Loc.GetString("hail-console-button") };
            key.SetConsole(ClientHelm());
            Assert.That(key.Text, Is.EqualTo(Loc.GetString(caption)));
        });
    }

    private async Task Click(Control control)
    {
        foreach (var state in new[] { BoundKeyState.Down, BoundKeyState.Up })
        {
            var position = new ScreenCoordinates(control.GlobalPixelPosition + control.PixelSize / 2, control.Window?.Id ?? default);
            var click = new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, state, position, true, control.Size / 2, control.PixelSize / 2);
            await Client.DoGuiEvent(control, click);
            await RunTicksSync(1);
        }
    }

    private static T Find<T>(Control root, string name) where T : Control
    {
        return Descendants(root).OfType<T>().Single(control => control.Name == name);
    }

    private static IEnumerable<Control> Descendants(Control root)
    {
        return root.Children.SelectMany(child => Descendants(child).Prepend(child));
    }
}
