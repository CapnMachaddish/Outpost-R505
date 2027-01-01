using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.TidyMagnet;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.AdminObserver;
using Content.IntegrationTests.Tests._WG.Drydock;
using Content.Server._NF.Shipyard.Systems;
using Content.Server._WG.Shipyard;
using Content.Server._WG.TidyMagnet;
using Content.Server.Administration.Managers;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.TidyMagnet;
using Content.Shared.Access.Components;
using Content.Shared.Damage;
using Content.Shared.Emag.Components;
using Content.Shared.Emag.Systems;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Verbs;
using Robust.Client.UserInterface;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._WG.TidyMagnet;

/// <summary>Tests who may set up a station's tidy magnet: staff at work and nobody else.</summary>
[TestFixture]
public sealed class TidyMagnetStaffTest
{
    private static readonly Vector2 GridPos = new(300f, 0f);

    /// <summary>A 12 by 12 floor with a magnet of the given kind at 5, 5.</summary>
    private static async Task<(EntityUid Grid, Entity<WGTidyMagnetComponent> Magnet)> SetUp(TestPair pair, MapId map,
        string proto = "WGTidyMagnet")
    {
        EntityUid grid = default, magnet = default;
        await pair.Server.WaitPost(() =>
        {
            grid = DrydockTest.CreateShip(pair, map, GridPos);
            DrydockTest.SetFloor(pair, grid, 12);
            magnet = DrydockTest.SpawnAnchored(pair, grid, proto, new Vector2i(5, 5));
        });
        await pair.RunTicksSync(5);
        return (grid, (magnet, pair.Server.EntMan.GetComponent<WGTidyMagnetComponent>(magnet)));
    }

    /// <summary>Takes the admin's rights away or gives them back, as they do by deadminning.</summary>
    private static async Task SetAtWork(TestPair pair, ICommonSession session, bool atWork)
    {
        var admins = pair.Server.ResolveDependency<IAdminManager>();
        await pair.Server.WaitPost(() =>
        {
            if (atWork)
                admins.ReAdmin(session);
            else
                admins.DeAdmin(session);
        });
        await pair.RunTicksSync(5);
    }

    private static void Send(TestPair pair, EntityUid magnet, BoundUserInterfaceMessage message, EntityUid user)
    {
        DrydockTest.RaiseUiMessage(pair, magnet, WGTidyMagnetUiKey.Key, message, user);
    }

    /// <summary>Tries every way there is to open or change a magnet, and checks that all or none of them work.</summary>
    private static void TryEverything(TestPair pair, EntityUid grid, Entity<WGTidyMagnetComponent> magnet, EntityUid user, bool allowed)
    {
        var em = pair.Server.EntMan;
        var ui = pair.Server.System<UserInterfaceSystem>();
        var interaction = pair.Server.System<SharedInteractionSystem>();
        magnet.Comp.Settings.PileLimit = 200;
        magnet.Comp.Target = null;
        magnet.Comp.TargetTile = new Vector2i(1, 1);
        var rack = DrydockTest.SpawnAnchored(pair, grid, "Rack", new Vector2i(6, 4));
        magnet.Comp.OverflowUnit = rack;

        ui.CloseUis(magnet.Owner);
        interaction.InteractionActivate(user, magnet);
        Assert.That(ui.IsUiOpen(magnet.Owner, WGTidyMagnetUiKey.Key, user), Is.EqualTo(allowed), "Opening the window.");
        ui.CloseUis(magnet.Owner);
        ui.OpenUi(magnet.Owner, WGTidyMagnetUiKey.Key, user);
        Assert.That(ui.IsUiOpen(magnet.Owner, WGTidyMagnetUiKey.Key, user), Is.EqualTo(allowed), "A window opened some other way.");

        var attempt = new BoundUserInterfaceMessageAttempt(user, magnet, WGTidyMagnetUiKey.Key, new OpenBoundInterfaceMessage());
        em.EventBus.RaiseLocalEvent(magnet, ref attempt);
        Assert.That(attempt.Cancelled, Is.EqualTo(!allowed), "A client's own request to open the window.");

        Send(pair, magnet, new WGTidyMagnetSettingsMessage(new WGTidyMagnetSettings { PileLimit = 7 }), user);
        Assert.That(magnet.Comp.Settings.PileLimit, Is.EqualTo(allowed ? 7 : 200), "Changing the settings.");
        Send(pair, magnet, new WGTidyMagnetClearTargetMessage(true), user);
        Assert.That(magnet.Comp.OverflowUnit, Is.EqualTo(allowed ? null : (EntityUid?) rack), "Clearing the overflow.");
        Send(pair, magnet, new WGTidyMagnetClearTargetMessage(false), user);
        Assert.That(magnet.Comp.TargetTile, Is.EqualTo(allowed ? null : (Vector2i?) new Vector2i(1, 1)), "Clearing the target.");

        var tool = em.SpawnAttachedTo("Multitool", new EntityCoordinates(grid, 5.5f, 4.5f));
        em.EventBus.RaiseLocalEvent(magnet, new InteractUsingEvent(user, tool, magnet, em.GetComponent<TransformComponent>(magnet).Coordinates));
        Assert.That(em.HasComponent<WGTidyMagnetLinkComponent>(tool), Is.EqualTo(allowed), "Starting a link.");

        // As if somebody else had started it.
        var link = em.EnsureComponent<WGTidyMagnetLinkComponent>(tool);
        link.Magnet = magnet;
        link.Expires = TimeSpan.MaxValue;
        em.EventBus.RaiseLocalEvent(tool,
            new BeforeRangedInteractEvent(user, tool, rack, em.GetComponent<TransformComponent>(rack).Coordinates, true));
        Assert.That(magnet.Comp.Target, Is.EqualTo(allowed ? (EntityUid?) rack : null), "Finishing a link.");
        em.DeleteEntity(tool);
        em.DeleteEntity(rack);
    }

    [Test]
    public async Task OnlyStaffAtWorkCanChangeAStationMagnet()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        var session = await AdminKitFixture.Admin(pair);
        var (grid, magnet) = await SetUp(pair, map.MapId);
        var ghost = await AdminKitFixture.Enter(pair, session, new EntityCoordinates(grid, 5.5f, 4.5f));
        await pair.Server.WaitAssertion(() => TryEverything(pair, grid, magnet, ghost, true));

        // The same ghost off duty still carries every access there is.
        await SetAtWork(pair, session, false);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<AccessReaderComponent>(magnet), Is.False);
            TryEverything(pair, grid, magnet, ghost, false);

            // Neither an open access list, nor an emag, nor being an AI changes that.
            em.EnsureComponent<AccessReaderComponent>(magnet);
            em.EnsureComponent<EmaggedComponent>(magnet).EmagType = EmagType.Interaction | EmagType.Access;
            em.EnsureComponent<StationAiHeldComponent>(ghost);
            TryEverything(pair, grid, magnet, ghost, false);
        });

        // A body of flesh, off duty and at work.
        var body = await AdminKitFixture.Living(pair, new EntityCoordinates(grid, 5.5f, 4.5f));
        await pair.Server.WaitAssertion(() => TryEverything(pair, grid, magnet, body, false));
        await SetAtWork(pair, session, true);
        await pair.Server.WaitAssertion(() => TryEverything(pair, grid, magnet, body, true));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StaffPickPlacesInTheWorld()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        var session = await AdminKitFixture.Admin(pair);
        var (grid, magnet) = await SetUp(pair, map.MapId);
        EntityUid other = default, rack = default, unit = default, wall = default, farRack = default;
        await pair.Server.WaitPost(() =>
        {
            other = DrydockTest.CreateShip(pair, map.MapId, GridPos + new Vector2(40f, 0f));
            DrydockTest.SetFloor(pair, other, 3);
            rack = DrydockTest.SpawnAnchored(pair, grid, "Rack", new Vector2i(9, 9));
            unit = DrydockTest.SpawnAnchored(pair, grid, "DisposalUnit", new Vector2i(1, 1));
            wall = DrydockTest.SpawnAnchored(pair, grid, "WallSolid", new Vector2i(9, 1));
            farRack = DrydockTest.SpawnAnchored(pair, other, "Rack", new Vector2i(1, 1));
        });
        var ghost = await AdminKitFixture.Enter(pair, session, new EntityCoordinates(grid, 11.5f, 11.5f));

        void Pick(bool overflow, EntityUid? target, EntityCoordinates spot)
        {
            Send(pair, magnet, new WGTidyMagnetPickMessage(overflow, em.GetNetEntity(target), em.GetNetCoordinates(spot)), ghost);
        }

        await pair.Server.WaitAssertion(() =>
        {
            var comp = magnet.Comp;
            Pick(false, rack, new EntityCoordinates(grid, 9.5f, 9.5f));
            Pick(true, unit, new EntityCoordinates(grid, 1.5f, 1.5f));
            Assert.That(comp.Target, Is.EqualTo(rack));
            Assert.That(comp.OverflowUnit, Is.EqualTo(unit));

            // The wrong kind, the wrong grid, a wall and something out of range leave both as they were.
            Pick(false, unit, new EntityCoordinates(grid, 1.5f, 1.5f));
            Pick(true, rack, new EntityCoordinates(grid, 9.5f, 9.5f));
            Pick(true, null, new EntityCoordinates(grid, 1.5f, 1.5f));
            Pick(false, wall, new EntityCoordinates(grid, 9.5f, 1.5f));
            Pick(false, null, new EntityCoordinates(grid, 9.5f, 1.5f));
            Pick(false, farRack, new EntityCoordinates(other, 1.5f, 1.5f));
            Pick(false, farRack, new EntityCoordinates(grid, 9.5f, 9.5f));
            Pick(false, null, new EntityCoordinates(other, 1.5f, 1.5f));
            Pick(false, null, EntityCoordinates.Invalid);
            comp.TargetRange = 3f;
            Pick(false, null, new EntityCoordinates(grid, 11.5f, 11.5f));
            Assert.That(comp.Target, Is.EqualTo(rack));
            Assert.That(comp.OverflowUnit, Is.EqualTo(unit));
            comp.TargetRange = 16f;
        });

        await SetAtWork(pair, session, false);
        await pair.Server.WaitAssertion(() =>
        {
            Pick(false, null, new EntityCoordinates(grid, 3.5f, 3.5f));
            Assert.That(magnet.Comp.Target, Is.EqualTo(rack), "Somebody who isn't staff moved the drop-off.");
        });
        await SetAtWork(pair, session, true);
        await pair.Server.WaitAssertion(() =>
        {
            Pick(false, null, new EntityCoordinates(grid, 3.5f, 3.5f));
            Assert.That(magnet.Comp.TargetTile, Is.EqualTo(new Vector2i(3, 3)));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StaffPlaceAndRemoveAMagnetInARound()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var em = pair.Server.EntMan;
        var system = pair.Server.System<WGTidyMagnetSystem>();
        var verbs = pair.Server.System<SharedVerbSystem>();
        var ui = pair.Server.System<UserInterfaceSystem>();
        var map = await pair.CreateTestMap();
        var session = await AdminKitFixture.Admin(pair);
        EntityUid grid = default, wall = default, item = default;
        await pair.Server.WaitPost(() =>
        {
            grid = DrydockTest.CreateShip(pair, map.MapId, GridPos);
            DrydockTest.SetFloor(pair, grid, 12);
            wall = DrydockTest.SpawnAnchored(pair, grid, "WallSolid", new Vector2i(5, 5));
        });
        var ghost = await AdminKitFixture.Enter(pair, session, new EntityCoordinates(grid, 8.5f, 5.5f));

        bool Offers(EntityUid target, string text)
        {
            return verbs.GetLocalVerbs(target, ghost, typeof(Verb), true).Any(verb => verb.Text == Loc.GetString(text));
        }

        EntityUid magnet = default;
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(Offers(wall, "wg-tidy-magnet-verb-place"), Is.True);
            Assert.That(system.Place(ghost, ghost), Is.Null, "There is no wall beside the ghost.");
            magnet = system.Place(ghost, wall)!.Value;

            var xform = em.GetComponent<TransformComponent>(magnet);
            var comp = em.GetComponent<WGTidyMagnetComponent>(magnet);
            Assert.That(xform.Anchored, Is.True);
            Assert.That(xform.LocalRotation.GetCardinalDir(), Is.EqualTo(Direction.East), "It faces the side the admin is on.");
            Assert.That(comp.StaffOnly && comp.PlacedThisRound, Is.True);
            Assert.That(ui.IsUiOpen(magnet, WGTidyMagnetUiKey.Key, ghost), Is.True);
            Assert.That(Offers(magnet, "wg-tidy-magnet-verb-remove"), Is.True);

            comp.Settings.LyingSeconds = 1;
            comp.Settings.Wait = 0.25f;
            comp.Settings.Reach = 6f;
            comp.ScanInterval = TimeSpan.FromSeconds(0.5);
            Send(pair, magnet, new WGTidyMagnetPickMessage(false, null, em.GetNetCoordinates(new EntityCoordinates(grid, 7.5f, 8.5f))), ghost);
            item = em.SpawnAttachedTo("Wrench", new EntityCoordinates(grid, 6.5f, 2.5f));
        });

        // The client hears of the magnet and of its open window at once.
        await pair.RunTicksSync(15);
        await pair.Client.WaitAssertion(() =>
        {
            var windows = pair.Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.OfType<WGTidyMagnetWindow>();
            Assert.That(windows.Count(), Is.EqualTo(1), "The window should open, and only once.");
        });

        await PoolManager.WaitUntil(pair.Server, () => TileOf(pair, item) == new Vector2i(7, 8), 1800);
        await SetAtWork(pair, session, false);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(Offers(wall, "wg-tidy-magnet-verb-place"), Is.False);
            Assert.That(Offers(magnet, "wg-tidy-magnet-verb-remove"), Is.False);
            Assert.That(system.Place(ghost, wall), Is.Null);
            Assert.That(system.Remove(ghost, magnet), Is.False);
        });
        await SetAtWork(pair, session, true);
        await pair.Server.WaitAssertion(() => Assert.That(system.Remove(ghost, magnet), Is.True));
        await pair.RunTicksSync(5);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(em.EntityExists(magnet), Is.False);
            Assert.That(TileOf(pair, item), Is.EqualTo(new Vector2i(7, 8)), "The pile moved.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ASoldShipLeavesAStationMagnetBehind()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var em = pair.Server.EntMan;
        var shipyard = pair.Server.System<ShipyardSystem>();
        var map = await pair.CreateTestMap();
        var (grid, station) = await SetUp(pair, map.MapId);
        Task<string> copy = default;

        // The copy both ways: in one go, and over ticks as a sale does it.
        string data = null;
        await pair.Server.WaitAssertion(() =>
        {
            DrydockTest.SpawnAnchored(pair, grid, "WGHullTidyMagnet", new Vector2i(2, 2));
            Assert.That(shipyard.TrySaveShip(grid, out data), Is.True);
            Assert.That(em.Deleted(station), Is.True);

            DrydockTest.SpawnAnchored(pair, grid, "WGTidyMagnet", new Vector2i(5, 5));
            copy = pair.Server.System<WGHullRetireSystem>().RetireWithCopy(grid, new());
        });
        await PoolManager.WaitUntil(pair.Server, () => em.Deleted(grid) && copy.IsCompleted, 1800);

        await pair.Server.WaitAssertion(() =>
        {
            foreach (var saved in new[] { data, copy.GetAwaiter().GetResult() })
            {
                Assert.That(saved, Is.Not.Null);
                Assert.That(shipyard.TryAddSavedShip(saved, out var ship), Is.True);
                var magnets = new List<string>();
                var query = em.AllEntityQueryEnumerator<WGTidyMagnetComponent, TransformComponent, MetaDataComponent>();
                while (query.MoveNext(out _, out var xform, out var meta))
                {
                    if (xform.GridUid == ship)
                        magnets.Add(meta.EntityPrototype?.ID);
                }

                Assert.That(magnets, Is.EqualTo(new[] { "WGHullTidyMagnet" }));
                em.DeleteEntity(ship!.Value);
            }
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LosingItsWallOrFloorDoesNotHandItOver()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var em = pair.Server.EntMan;
        var maps = pair.Server.System<SharedMapSystem>();
        var map = await pair.CreateTestMap();
        var (grid, magnet) = await SetUp(pair, map.MapId);
        EntityUid wall = default;
        await pair.Server.WaitPost(() => wall = DrydockTest.SpawnAnchored(pair, grid, "WallSolid", new Vector2i(5, 5)));
        await pair.Server.WaitPost(() => em.DeleteEntity(wall));
        await pair.RunTicksSync(5);
        await pair.Server.WaitAssertion(() =>
        {
            var xform = em.GetComponent<TransformComponent>(magnet);
            Assert.That(xform.Anchored && xform.ParentUid == grid, Is.True, "Without its wall it should stay on the floor.");
            maps.SetTile(grid, em.GetComponent<MapGridComponent>(grid), new Vector2i(5, 5), Tile.Empty);
        });
        await pair.RunTicksSync(5);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(em.EntityExists(magnet), Is.True);
            Assert.That(em.GetComponent<TransformComponent>(magnet).ParentUid, Is.Not.EqualTo(grid));
            Assert.That(em.HasComponent<PhysicsComponent>(magnet), Is.False, "It could be pushed or pulled about.");
            Assert.That(em.HasComponent<PullableComponent>(magnet), Is.False);
            Assert.That(em.HasComponent<ItemComponent>(magnet), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TellsADeadCableFromNone()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var em = pair.Server.EntMan;
        var system = pair.Server.System<WGTidyMagnetSystem>();
        var map = await pair.CreateTestMap();
        var (grid, magnet) = await SetUp(pair, map.MapId);
        EntityUid apc = default;
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(system.WiringOf(magnet), Is.EqualTo(WGTidyMagnetSystem.Wiring.None));
            DrydockTest.SpawnAnchored(pair, grid, "CableApcExtension", new Vector2i(6, 5));
            apc = DrydockTest.SpawnAnchored(pair, grid, "APCBasic", new Vector2i(6, 5));
            em.GetComponent<ApcComponent>(apc).MainBreakerEnabled = false;
        });
        await pair.RunTicksSync(10);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(system.WiringOf(magnet), Is.EqualTo(WGTidyMagnetSystem.Wiring.Dead));
            em.GetComponent<ApcComponent>(apc).MainBreakerEnabled = true;
            Assert.That(system.WiringOf(magnet), Is.EqualTo(WGTidyMagnetSystem.Wiring.Live));
            pair.Server.System<BatterySystem>().SetCharge(apc, 0f);
            Assert.That(system.WiringOf(magnet), Is.EqualTo(WGTidyMagnetSystem.Wiring.Dead), "An empty APC with nothing coming in.");
        });
        await pair.CleanReturnAsync();
    }

    private static Vector2i TileOf(TestPair pair, EntityUid uid)
    {
        return pair.Server.EntMan.GetComponent<TransformComponent>(uid).LocalPosition.Floored();
    }

    [Test]
    public async Task CrewStillSetUpAShipsMagnet()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var map = await pair.CreateTestMap();
        var session = await AdminKitFixture.Admin(pair);
        var (grid, magnet) = await SetUp(pair, map.MapId, "WGHullTidyMagnet");
        var body = await AdminKitFixture.Living(pair, new EntityCoordinates(grid, 5.5f, 4.5f));
        await SetAtWork(pair, session, false);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(magnet.Comp.StaffOnly, Is.False);
            Send(pair, magnet, new WGTidyMagnetSettingsMessage(new WGTidyMagnetSettings { PileLimit = 7 }), body);
            Assert.That(magnet.Comp.Settings.PileLimit, Is.EqualTo(7));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NothingBreaksOrLoosensAStationMagnet()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        var (_, magnet) = await SetUp(pair, map.MapId);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<DamageableComponent>(magnet), Is.False);
            foreach (var name in new[] { "Anchorable", "Construction", "Machine", "Item", "Pullable", "RCDDeconstructable", "WiresPanel",
                         "StationAiWhitelist", "ShipRepairable", "Destructible" })
            {
                var type = pair.Server.ResolveDependency<IComponentFactory>().GetRegistration(name).Type;
                Assert.That(em.HasComponent(magnet, type), Is.False, $"{name} would give players a way to it.");
            }
        });
        await pair.CleanReturnAsync();
    }
}
