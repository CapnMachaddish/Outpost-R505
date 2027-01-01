#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.AdBeacon;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._Mono.Economy;
using Content.Shared._Mono.Economy.Components;
using Content.Shared._WG.AdBeacon;
using Content.Shared.Construction.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Players;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Content.Shared.Stacks;
using Robust.Server.Physics;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.AdBeacon;

/// <summary>Who a ship's advert plays to, when, and what the beacon pays.</summary>
[TestFixture]
[TestOf(typeof(WGAdBeaconSystem))]
public sealed partial class WGAdBeaconTest : GameTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGAdBeaconTestMachine
  components:
  - type: Transform
    anchored: true
  - type: ApcPowerReceiver
    needsPower: false
    powered: true
  - type: Appearance
  - type: WGAdBeacon
  - type: CreditReceiver
    cashSlot:
      whitelist:
        components:
        - Cash
  - type: ItemSlots
  - type: ContainerContainer
    containers:
      cash_slot: !type:ContainerSlot
";

    private const string Text = "Burgers! 500 thay each";
    private const int Price = 500;
    private const int Cash = 10000;

    // Longer than the system's two seconds between checks.
    private const float OneCheck = 2.5f;
    private const float Cooldown = 12f;

    private static readonly Vector2 Near = new(300f, 0f);
    private static readonly Vector2 OnTheEdge = new(560f, 0f);
    private static readonly Vector2 Far = new(900f, 0f);

    private readonly RecordingChannel _ships = new();

    private TestMapData _map = default!;
    private EntityUid _ship;
    private EntityUid _beacon;
    private EntityUid _target;
    private EntityUid _helm;
    private EntityUid _body;

    private WGAdBeaconSystem Ads => SEntMan.System<WGAdBeaconSystem>();

    [TearDown]
    public async Task RestoreChannel()
    {
        await Server.WaitPost(() => Ads.ShipChannel = SEntMan.System<WGHelmBroadcastSystem>());
    }

    [Test]
    public async Task PlaysOncePerVisitAndNotInsideTheCooldown()
    {
        await SetupPilotedShip(Near);
        await RunSeconds(OneCheck);
        await AssertPlays(1, "a ship in range did not get the advert.");
        await AssertCash(Cash - Price);

        await MoveTarget(Far);
        await RunSeconds(OneCheck);
        await MoveTarget(Near);
        await RunSeconds(OneCheck);
        await AssertPlays(1, "a ship that returned inside the cooldown got the advert again.");

        await RunSeconds(Cooldown);
        await AssertPlays(1, "a visit that began inside the cooldown was not used up.");

        await MoveTarget(Far);
        await RunSeconds(OneCheck);
        await MoveTarget(Near);
        await RunSeconds(OneCheck);
        await AssertPlays(2, "a new visit after the cooldown did not play.");
        await AssertCash(Cash - 2 * Price);
    }

    [Test]
    public async Task TheEdgeOfTheRangeIsNotLeaving()
    {
        await SetupPilotedShip(OnTheEdge);
        await RunSeconds(OneCheck);
        await AssertPlays(0, "a ship that never came inside the range got the advert.");

        await MoveTarget(Near);
        await RunSeconds(OneCheck);
        await MoveTarget(OnTheEdge);
        await RunSeconds(Cooldown);
        await MoveTarget(Near);
        await RunSeconds(OneCheck);
        await AssertPlays(1, "a ship less than a quarter beyond the range counted as having left.");
    }

    [Test]
    public async Task ARebuiltBeaconKeepsTheShipsCooldowns()
    {
        await SetupPilotedShip(Near);
        await RunSeconds(OneCheck);
        await AssertPlays(1, "a ship in range did not get the advert.");

        await Server.WaitPost(() => SEntMan.DeleteEntity(_beacon));
        await MoveTarget(Far);
        await RunSeconds(OneCheck);
        await Server.WaitPost(() => _beacon = SpawnBeacon(_ship));
        await MoveTarget(Near);
        await RunSeconds(OneCheck);
        await AssertPlays(1, "replacing the beacon reset the ship's cooldown.");
        await AssertCash(Cash);
    }

    [Test]
    public async Task AShipThatStaysGetsOneAdvert()
    {
        await SetupPilotedShip(Near);
        await RunSeconds(OneCheck);
        await AssertPlays(1, "a ship in range did not get the advert.");

        await RunSeconds(Cooldown + OneCheck);
        await AssertPlays(1, "a ship that stayed past the cooldown got the advert again.");
    }

    [Test]
    public async Task AShipWithBlockAdsOnIsNotCharged()
    {
        await SetupPilotedShip(Near);
        await Server.WaitPost(() => SwitchShipBlockAds(true));
        await RunSeconds(OneCheck);
        await AssertPlays(0, "a ship with Block Ads on got the advert.");
        await AssertCash(Cash);

        await Server.WaitPost(() => SwitchShipBlockAds(false));
        await RunSeconds(OneCheck);
        await AssertPlays(1, "the advert did not play once the ship's Block Ads was off.");
    }

    [Test]
    public async Task ACloakedShipIsNotCharged()
    {
        await SetupPilotedShip(Near);
        await Server.WaitPost(() => SEntMan.System<SharedShuttleSystem>().AddIFFFlag(_target, IFFFlags.Hide));
        await RunSeconds(OneCheck);
        await AssertPlays(0, "a cloaked ship got the advert.");
        await AssertCash(Cash);

        await Server.WaitPost(() => SEntMan.System<SharedShuttleSystem>().RemoveIFFFlag(_target, IFFFlags.Hide));
        await RunSeconds(OneCheck);
        await AssertPlays(1, "the advert did not play once the ship uncloaked, so the test proves nothing.");
    }

    [Test]
    public async Task AnUnreachableShipIsNotCharged()
    {
        _ships.Reachable = false;
        await SetupPilotedShip(Near);
        await RunSeconds(OneCheck);
        await AssertPlays(0, "an advert was delivered through a channel that refused it.");
        await AssertCash(Cash);

        _ships.Reachable = true;
        await RunSeconds(OneCheck);
        await AssertPlays(1, "the advert did not wait for the ship to become reachable.");
        await AssertCash(Cash - Price);
    }

    [Test]
    public async Task ABeaconPausedByGridStasisStillPlays()
    {
        _ships.Reachable = false;
        await SetupPilotedShip(Near);
        await RunSeconds(OneCheck);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<ApcPowerReceiverComponent>(_beacon).Powered, "Precondition: the beacon has power.");
            SEntMan.System<MetaDataSystem>().SetEntityPaused(_beacon, true);
        });

        _ships.Reachable = true;
        await RunSeconds(OneCheck);
        await AssertPlays(1, "a ship in range of a paused beacon did not get the advert.");
        await AssertCash(Cash - Price);
    }

    [Test]
    public async Task WaitsForAPilot()
    {
        await SetupPilotedShip(Near);
        await Server.WaitPost(() => SEntMan.System<ShuttleConsoleSystem>().RemovePilot(_body));
        await RunSeconds(OneCheck);
        await AssertPlays(0, "a ship nobody flies got the advert.");
        await AssertCash(Cash);

        await Server.WaitPost(TakeHelm);
        await RunSeconds(OneCheck);
        await AssertPlays(1, "the advert did not play once somebody took the helm.");
    }

    [Test]
    public async Task ARecipientGetsOneAdvertPerGap()
    {
        const float gap = 8f;
        await SetupPilotedShip(Far);
        await OverrideCVar(Side.Server, WGAdBeaconCVars.RecipientGap, gap);
        await Server.WaitPost(() =>
        {
            var rival = SpawnShip(new Vector2(0f, 300f));
            SpawnBeacon(rival);
        });
        await MoveTarget(Near);
        await RunSeconds(OneCheck);
        await AssertPlays(1, "a second beacon's advert did not wait for the gap.");

        await RunSeconds(gap);
        await AssertPlays(2, "the second beacon's advert never played after the gap.");
        Assert.That(_ships.Delivered[0].Advert.Ship, Is.Not.EqualTo(_ships.Delivered[1].Advert.Ship),
            "the same ship's advert played twice.");
    }

    [Test]
    public async Task StopsWithoutEnoughCashAndResumesWhenItIsAdded()
    {
        await SetupPilotedShip(Near, Price - 1);
        await RunSeconds(OneCheck);
        await AssertPlays(0, "an advert played that the cash couldn't cover.");
        await AssertCash(Price - 1);
        await AssertScreen(WGAdBeaconScreen.OutOfFunds);

        await Server.WaitPost(() =>
        {
            var slots = SEntMan.System<ItemSlotsSystem>();
            var slot = SEntMan.GetComponent<CreditReceiverComponent>(_beacon).CashSlotName;
            Assert.That(slots.TryEject(_beacon, slot, null, out var old));
            SEntMan.DeleteEntity(old);
            InsertCash(_beacon, Cash);
        });
        await RunSeconds(OneCheck);
        await AssertPlays(1, "play did not resume once cash was added.");
        await AssertCash(Cash - Price);
    }

    [Test]
    public async Task EveryShipCostsTheSame([Values(300f, 1000f)] float distance)
    {
        await SetupPilotedShip(new Vector2(distance, 0f));
        await Server.WaitPost(() => SEntMan.GetComponent<WGAdBeaconComponent>(_beacon).ShipRange = 2000f);
        await RunSeconds(OneCheck);
        await AssertPlays(1, "a ship in range did not get the advert.");
        await AssertCash(Cash - Price);
    }

    [Test]
    public async Task TheClientSeesACappedDeposit([Values(0, Cash)] int alreadyInside)
    {
        const int deposit = 1000000;
        await SetupPilotedShip(Far, Price);
        var limit = WGAdBeaconCVars.MaxCash.DefaultValue;
        await Server.WaitAssertion(() =>
        {
            var hands = SEntMan.System<SharedHandsSystem>();
            SEntMan.System<SharedTransformSystem>().SetCoordinates(_beacon, SEntMan.GetComponent<TransformComponent>(_body).Coordinates);
            var slot = SEntMan.GetComponent<CreditReceiverComponent>(_beacon).CashSlotName;
            Assert.That(SEntMan.System<ItemSlotsSystem>().TryEject(_beacon, slot, null, out var old));
            SEntMan.DeleteEntity(old);
            if (alreadyInside > 0)
                InsertCash(_beacon, alreadyInside);

            var cash = SEntMan.SpawnAttachedTo("SpaceCash1000", SEntMan.GetComponent<TransformComponent>(_body).Coordinates);
            SEntMan.System<SharedStackSystem>().SetCount(cash, deposit);
            Assert.That(hands.TryPickupAnyHand(_body, cash, checkActionBlocker: false));
            SEntMan.System<SharedInteractionSystem>().InteractUsing(_body, cash, _beacon,
                SEntMan.GetComponent<TransformComponent>(_beacon).Coordinates, checkCanInteract: false, checkCanUse: false);
        });
        await RunTicksSync(10);

        await AssertCash(limit);
        await Client.WaitAssertion(() =>
        {
            var beacon = CEntMan.GetEntity(SEntMan.GetNetEntity(_beacon));
            var receiver = CEntMan.System<SharedCreditReceiverSystem>().GetCashBalance(beacon);
            Assert.That(CEntMan.System<WGAdBeaconCashSystem>().GetCash(beacon), Is.EqualTo(limit),
                $"the window shows the wrong cash. The receiver says {receiver}.");
        });
    }

    [Test]
    public async Task ABeaconStaysOnAfterItsLastThalerAndResumesWhenCashIsAdded()
    {
        await SetupPilotedShip(Near, Price);
        await RunSeconds(OneCheck);
        await AssertPlays(1, "an advert the cash exactly covered did not play.");
        await AssertCash(0);
        await RunSeconds(OneCheck);
        await Server.WaitAssertion(() => Assert.That(SEntMan.GetComponent<WGAdBeaconComponent>(_beacon).Enabled,
            "an empty beacon switched off."));
        await AssertScreen(WGAdBeaconScreen.OutOfFunds);

        await MoveTarget(Far);
        await RunSeconds(Cooldown + OneCheck);
        await MoveTarget(Near);
        await RunSeconds(OneCheck);
        await AssertPlays(1, "an empty beacon sent an advert.");

        await Server.WaitPost(() => InsertCash(_beacon, Cash));
        await RunSeconds(OneCheck);
        await AssertPlays(2, "the beacon did not resume once cash was added.");
    }

    [Test]
    public async Task ALooseBeaconIsOffAndLetsItsReplacementOn()
    {
        await SetupPilotedShip(Far);
        await Server.WaitAssertion(() =>
        {
            var old = (_beacon, SEntMan.GetComponent<WGAdBeaconComponent>(_beacon));
            SEntMan.System<SharedTransformSystem>().Unanchor(_beacon);
            Assert.That(old.Item2.Enabled, Is.False, "a beacon stayed on when it came loose.");
            Assert.That(Ads.TrySetEnabled(old, true), Is.False, "a loose beacon was switched on.");

            // Spawning it asserts that it switches on.
            SpawnBeacon(_ship);
        });
    }

    [Test]
    public async Task AWeldedOnSectionKeepsItsBeaconOnlyIfTheHullHasNone([Values] bool hullHasBeacon)
    {
        await SetupAdvertiser(Cash);
        var hull = EntityUid.Invalid;
        await Server.WaitPost(() =>
        {
            hull = SpawnShip(new Vector2(20f, 0f));
            if (hullHasBeacon)
                SpawnBeacon(hull);

            SEntMan.System<GridFixtureSystem>().Merge(hull, _ship, new Vector2i(3, 0), Angle.Zero);
        });
        await RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            var xform = SEntMan.GetComponent<TransformComponent>(_beacon);
            Assert.That(xform.GridUid, Is.EqualTo(hull), "the beacon did not come with its section.");
            Assert.That(xform.Anchored, Is.EqualTo(!hullHasBeacon));
            Assert.That(SEntMan.GetComponent<WGAdBeaconComponent>(_beacon).Enabled, Is.EqualTo(!hullHasBeacon));
        });
    }

    [Test]
    public async Task OnlyAStationHoldsASecondAnchoredBeacon([Values] bool station)
    {
        await SetupAdvertiser(Cash);
        await Server.WaitAssertion(() =>
        {
            if (station)
                MakeStation();

            var transform = SEntMan.System<SharedTransformSystem>();
            var second = SEntMan.SpawnAttachedTo("WGAdBeaconTestMachine", new EntityCoordinates(_ship, new Vector2(2.5f, 2.5f)));
            Assert.That(IsAnchored(second), Is.EqualTo(station), "unpacked beside another beacon.");
            Assert.That(IsAnchored(_beacon), "the first beacon came loose.");

            var wrench = new AnchorAttemptEvent(second, second);
            SEntMan.EventBus.RaiseLocalEvent(second, wrench);
            Assert.That(wrench.Cancelled, Is.EqualTo(!station), "wrenched down beside another beacon.");
            if (station)
                return;

            transform.AnchorEntity(second);
            Assert.That(IsAnchored(second), Is.False, "a wrench that had already started got past the limit.");

            transform.Unanchor(_beacon);
            transform.AnchorEntity(second);
            Assert.That(IsAnchored(second), "the ship refused a beacon after its only one was loose.");
        });

        bool IsAnchored(EntityUid uid)
        {
            return SEntMan.GetComponent<TransformComponent>(uid).Anchored;
        }
    }

    [Test]
    public async Task TheAdvertisingShipIsNotCharged()
    {
        await SetupPilotedShip(Far);
        await AttachNewBody(new EntityCoordinates(_ship, new Vector2(1.5f, 1.5f)));
        await Server.WaitPost(() =>
        {
            _helm = SpawnHelm(_ship);
            TakeHelm();
        });
        await RunSeconds(OneCheck);
        await AssertPlays(0, "a ship got its own advert.");
        await AssertCash(Cash);
    }

    private async Task SetupPilotedShip(Vector2 position, int cash = Cash)
    {
        await SetupAdvertiser(cash);
        await Server.WaitPost(() =>
        {
            _target = SpawnShip(position);
            _helm = SpawnHelm(_target);
        });
        await AttachNewBody(new EntityCoordinates(_target, new Vector2(1.5f, 1.5f)));
        await Server.WaitPost(() =>
        {
            TakeHelm();
            Ads.ShipChannel = _ships;
        });
    }

    private async Task SetupAdvertiser(int cash)
    {
        Assert.That(ServerSession, Is.Not.Null, "This test needs a connected pair.");
        await OverrideCVar(Side.Server, WGAdBeaconCVars.Cooldown, Cooldown);
        await OverrideCVar(Side.Server, WGAdBeaconCVars.RecipientGap, 0f);
        _map = await WolfmedGameTest.CreateTestMap(Pair);
        await Server.WaitPost(() =>
        {
            _ship = SpawnShip(Vector2.Zero);
            _beacon = SpawnBeacon(_ship, cash);
        });
    }

    private EntityUid SpawnShip(Vector2 position)
    {
        var maps = SEntMan.System<SharedMapSystem>();
        var grid = maps.CreateGridEntity(_map.MapId);
        var tiles = new List<(Vector2i, Tile)>();
        for (var x = 0; x < 3; x++)
        {
            for (var y = 0; y < 3; y++)
            {
                tiles.Add((new Vector2i(x, y), new Tile(1)));
            }
        }

        maps.SetTiles(grid, grid.Comp, tiles);
        SEntMan.System<SharedTransformSystem>().SetWorldPosition(grid, position);
        return grid;
    }

    private EntityUid SpawnHelm(EntityUid ship)
    {
        var helm = SEntMan.SpawnAttachedTo("ComputerShuttle", new EntityCoordinates(ship, new Vector2(1.5f, 0.5f)));
        var power = SEntMan.GetComponent<ApcPowerReceiverComponent>(helm);
        power.NeedsPower = false;
        power.Powered = true;
        return helm;
    }

    private EntityUid SpawnBeacon(EntityUid ship, int cash = Cash)
    {
        var beacon = SEntMan.SpawnAttachedTo("WGAdBeaconTestMachine", new EntityCoordinates(ship, new Vector2(0.5f, 0.5f)));
        var comp = SEntMan.GetComponent<WGAdBeaconComponent>(beacon);
        comp.Text = Text;
        InsertCash(beacon, cash);
        Assert.That(Ads.TrySetEnabled((beacon, comp), true));
        return beacon;
    }

    private void InsertCash(EntityUid beacon, int amount)
    {
        var cash = SEntMan.SpawnAttachedTo("SpaceCash1000", SEntMan.GetComponent<TransformComponent>(beacon).Coordinates);
        SEntMan.System<SharedStackSystem>().SetCount(cash, amount);
        var slot = SEntMan.GetComponent<CreditReceiverComponent>(beacon).CashSlotName;
        Assert.That(SEntMan.System<ItemSlotsSystem>().TryInsert(beacon, slot, cash, null), "the cash did not go in.");
    }

    private async Task AttachNewBody(EntityCoordinates coordinates, string prototype = "MobHuman")
    {
        await Server.WaitPost(() =>
        {
            var minds = SEntMan.System<SharedMindSystem>();
            minds.WipeMind(ServerSession!.ContentData()?.Mind);
            _body = SEntMan.SpawnAttachedTo(prototype, coordinates);
            minds.TransferTo(minds.CreateMind(ServerSession!.UserId).Owner, _body);
        });
        await RunTicksSync(5);
        Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(_body), "the player did not attach to the body.");
    }

    private void TakeHelm()
    {
        SEntMan.EnsureComponent<PilotComponent>(_body);
        SEntMan.System<ShuttleConsoleSystem>()
            .AddPilot(_helm, _body, SEntMan.GetComponent<ShuttleConsoleComponent>(_helm));
    }

    private async Task MoveTarget(Vector2 position)
    {
        await Server.WaitPost(() => SEntMan.System<SharedTransformSystem>().SetWorldPosition(_target, position));
    }

    private async Task AssertPlays(int expected, string message)
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(_ships.Delivered, Has.Count.EqualTo(expected), message);
        });
    }

    private async Task AssertCash(int expected)
    {
        await Server.WaitAssertion(() => Assert.That(SEntMan.System<SharedCreditReceiverSystem>().GetCashBalance(_beacon),
            Is.EqualTo(expected), "the beacon paid the wrong amount."));
    }

    private sealed class RecordingChannel : IWGAdChannel
    {
        public readonly List<(WGAdvert Advert, EntityUid Ship)> Delivered = new();
        public bool Reachable = true;

        public bool Reaches(EntityUid ship)
        {
            return Reachable;
        }

        public void Deliver(WGAdvert advert, EntityUid ship)
        {
            Delivered.Add((advert, ship));
        }
    }
}
