using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Drydock;
using Content.Server._WG.TidyMagnet;
using Content.Server.Gravity;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.AsteroidMining;
using Content.Shared._WG.TidyMagnet;
using Content.Shared.Conveyor;
using Content.Shared.Disposal.Components;
using Content.Shared.Gravity;
using Content.Shared.Paper;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.TidyMagnet;

/// <summary>Tests tidy magnets: what they take and leave, where they put it, and that a broken hold loses nothing.</summary>
[TestFixture]
public sealed class TidyMagnetTest
{
    private const string Clothes = "ClothingUniformJumpsuitColorGrey";
    private const string Trash = "TrashBananaPeel";

    [TestPrototypes]
    private const string Prototypes = @"
- type: wgTidyMagnetRules
  id: WGTidyMagnetTestRules
  rules:
  - action: Dispose
    whitelist:
      tags:
      - Trash
  - action: Leave
    kinds: Materials
  - action: Pile
- type: wgTidyMagnetRules
  id: WGTidyMagnetTestUnpricedRules
  unpricedOverflow: true
  rules:
  - action: Pile
";

    private static readonly Vector2 ShipPos = new(300f, 0f);

    /// <summary>The tile in front of a machine that nobody turned, for one standing at 5, 5.</summary>
    private static readonly Vector2i Front = new(5, 4);

    /// <summary>A floor with a powered station magnet at 5, 5 that waits a second instead of a minute.</summary>
    private static (EntityUid Grid, Entity<WGTidyMagnetComponent> Magnet) Station(TestPair pair, MapId map)
    {
        var grid = DrydockTest.CreateShip(pair, map, ShipPos);
        DrydockTest.SetFloor(pair, grid, 12);
        return (grid, Machine(pair, grid, "WGTidyMagnet"));
    }

    /// <summary>A 12 by 12 hull whose middle 4 by 4 tiles are walled in, with a powered ship magnet at 5, 5 inside.</summary>
    private static (EntityUid Grid, Entity<WGTidyMagnetComponent> Magnet) Ship(TestPair pair, MapId map)
    {
        var grid = DrydockTest.CreateShip(pair, map, ShipPos);
        DrydockTest.SetFloor(pair, grid, 12);
        for (var x = 3; x <= 8; x++)
        {
            for (var y = 3; y <= 8; y++)
            {
                if (x is 3 or 8 || y is 3 or 8)
                    DrydockTest.SpawnAnchored(pair, grid, "WallSolid", new Vector2i(x, y));
            }
        }

        var magnet = Machine(pair, grid, "WGHullTidyMagnet");
        magnet.Comp.Settings.Enabled = true;
        magnet.Comp.Settings.StillSeconds = 1;
        return (grid, magnet);
    }

    private static Entity<WGTidyMagnetComponent> Machine(TestPair pair, EntityUid grid, string proto, Vector2i? tile = null)
    {
        var em = pair.Server.EntMan;
        var uid = DrydockTest.SpawnAnchored(pair, grid, proto, tile ?? new Vector2i(5, 5));
        em.GetComponent<ApcPowerReceiverComponent>(uid).NeedsPower = false;
        var magnet = em.GetComponent<WGTidyMagnetComponent>(uid);
        magnet.Settings.LyingSeconds = 1;
        magnet.Settings.Wait = 0.25f;
        magnet.ScanInterval = TimeSpan.FromSeconds(0.5);
        return (uid, magnet);
    }

    private static EntityUid Drop(TestPair pair, EntityUid grid, string proto, float x, float y)
    {
        return pair.Server.EntMan.SpawnAttachedTo(proto, new EntityCoordinates(grid, x, y));
    }

    private static Vector2i TileOf(TestPair pair, EntityUid item)
    {
        return pair.Server.EntMan.GetComponent<TransformComponent>(item).LocalPosition.Floored();
    }

    private static bool IsAt(TestPair pair, EntityUid grid, EntityUid item, Vector2i tile)
    {
        var em = pair.Server.EntMan;
        return em.EntityExists(item) && em.GetComponent<TransformComponent>(item).ParentUid == grid && TileOf(pair, item) == tile;
    }

    /// <summary>Runs long enough for every item in these tests to be seen, waited for and moved.</summary>
    private static Task Settle(TestPair pair)
    {
        return pair.Server.WaitRunTicks(300);
    }

    [Test]
    public async Task BringsLooseItemsToTheTileInFront()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var map = await pair.CreateTestMap();
        EntityUid grid = default, item = default, far = default, tabled = default;
        Entity<WGTidyMagnetComponent> magnet = default;
        await pair.Server.WaitAssertion(() =>
        {
            (grid, magnet) = Station(pair, map.MapId);
            magnet.Comp.Settings.Reach = 4f;
            item = Drop(pair, grid, Clothes, 7.5f, 7.5f);
            far = Drop(pair, grid, Clothes, 11.5f, 11.5f);
            DrydockTest.SpawnAnchored(pair, grid, "Rack", new Vector2i(3, 6));
            tabled = Drop(pair, grid, Clothes, 3.5f, 6.5f);
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(IsAt(pair, grid, item, Front), Is.True, "An item on the floor should be brought to the target.");
            Assert.That(TileOf(pair, far), Is.EqualTo(new Vector2i(11, 11)), "An item out of reach should stay.");
            Assert.That(TileOf(pair, tabled), Is.EqualTo(new Vector2i(3, 6)), "An item on a rack should stay.");
            Assert.That(pair.Server.EntMan.HasComponent<WGOreMagnetPulledComponent>(item), Is.False,
                "A delivered item should no longer be held.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Report 3006: an item set down on a belt that was already running lay there asleep.</summary>
    [Test]
    public async Task ARunningBeltTakesWhatIsSetOnIt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid grid = default, item = default;
        await pair.Server.WaitAssertion(() =>
        {
            (grid, var magnet) = Station(pair, map.MapId);
            magnet.Comp.Settings.Reach = 4f;
            pair.Server.System<GravitySystem>().EnableGravity(grid, em.EnsureComponent<GravityComponent>(grid));

            // A belt running away from the magnet, starting on the tile it delivers to.
            for (var y = 1; y <= Front.Y; y++)
            {
                var belt = DrydockTest.SpawnAnchored(pair, grid, "ConveyorBelt", new Vector2i(Front.X, y));
                pair.Server.System<SharedPowerReceiverSystem>().SetNeedsPower(belt, false);
                var conveyor = em.GetComponent<ConveyorComponent>(belt);
                conveyor.Powered = true;
                conveyor.State = ConveyorState.Forward;
            }

            item = Drop(pair, grid, Clothes, 7.5f, 7.5f);
        });
        for (var tick = 0; tick < 600 && TileOf(pair, item).Y >= Front.Y; tick++)
            await pair.Server.WaitRunTicks(1);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(TileOf(pair, item).Y, Is.LessThan(Front.Y), "The belt left the item where the magnet put it.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LeavesWhatItMustNotTake()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        var kept = new List<(EntityUid Uid, Vector2i Tile, string Why)>();
        EntityUid grid = default, held = default, holder = default, paper = default;
        await pair.Server.WaitAssertion(() =>
        {
            (grid, var magnet) = Station(pair, map.MapId);
            magnet.Comp.Settings.Kinds = WGTidyKinds.All & ~WGTidyKinds.Papers;
            void Keep(string proto, int x, int y, string why)
            {
                kept.Add((Drop(pair, grid, proto, x + 0.5f, y + 0.5f), new Vector2i(x, y), why));
            }

            Keep("NukeDisk", 2, 2, "the nuclear disk");
            Keep("OrganHumanHeart", 8, 2, "an organ");
            Keep("LeftArmHuman", 8, 8, "a body part");
            Keep("PersonalAI", 2, 5, "something a ghost can take over");

            // Something protected inside something harmless protects both.
            var containers = pair.Server.System<SharedContainerSystem>();
            var bag = Drop(pair, grid, Clothes, 5.5f, 8.5f);
            var disk = em.SpawnAttachedTo("NukeDisk", em.GetComponent<TransformComponent>(bag).Coordinates);
            Assert.That(containers.Insert(disk, containers.EnsureContainer<Container>(bag, "test")), Is.True);
            kept.Add((bag, new Vector2i(5, 8), "clothes with the nuclear disk inside"));

            paper = Drop(pair, grid, "Paper", 8.5f, 5.5f);
            kept.Add((paper, new Vector2i(8, 5), "a kind it is set to leave"));
            // Trash as well as paper, and trash is on.
            Keep("PaperScrap", 3, 7, "something that is also a kind it is set to leave");

            holder = em.SpawnAttachedTo(null, new EntityCoordinates(grid, 6.5f, 7.5f));
            held = em.SpawnAttachedTo(Clothes, new EntityCoordinates(grid, 6.5f, 7.5f));
            Assert.That(containers.Insert(held, containers.EnsureContainer<Container>(holder, "held")), Is.True);
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() =>
        {
            foreach (var (uid, tile, why) in kept)
            {
                Assert.That(IsAt(pair, grid, uid, tile), Is.True, $"The magnet should leave {why}.");
            }

            Assert.That(em.GetComponent<TransformComponent>(held).ParentUid, Is.EqualTo(holder),
                "The magnet should not take an item out of whatever holds it.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Each kind holds what its label says, with the items whose components would mislead.</summary>
    [Test]
    public async Task KindsMatchTheirLabels()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        await pair.Server.WaitAssertion(() =>
        {
            var system = pair.Server.System<WGTidyMagnetSystem>();
            var expected = new Dictionary<string, WGTidyKinds>
            {
                { "Paper", WGTidyKinds.Papers },
                { "PaperScrap", WGTidyKinds.Papers | WGTidyKinds.Trash },
                { Clothes, WGTidyKinds.Clothing },
                { "ClothingBackpack", WGTidyKinds.Clothing },
                { "Cigarette", WGTidyKinds.Trash },
                { "WeaponPistolMk58", WGTidyKinds.Weapons },
                { "WeaponSubMachineGunDrozd", WGTidyKinds.Weapons },
                { "GrenadeFlashBang", WGTidyKinds.Weapons },
                { "EnergySword", WGTidyKinds.Weapons },
                { "CombatKnife", WGTidyKinds.Weapons },
                { "Crowbar", WGTidyKinds.Tools },
                { "Welder", WGTidyKinds.Tools },
                { "Hemostat", WGTidyKinds.Tools },
                { "FoodMeat", WGTidyKinds.Food },
                { "FoodBreadPlain", WGTidyKinds.Food },
                { "DrinkGinBottleFull", WGTidyKinds.Food },
                { "SheetSteel1", WGTidyKinds.Materials },
                { "CableApcStack1", WGTidyKinds.Materials },
                { "SpaceCash100", WGTidyKinds.Other },
                { "PassengerPDA", WGTidyKinds.Other },
                { "OxygenTank", WGTidyKinds.Other },
                { "Lighter", WGTidyKinds.Other },
            };
            Assert.Multiple(() =>
            {
                foreach (var (proto, kinds) in expected)
                {
                    var item = em.SpawnAtPosition(proto, map.GridCoords);
                    Assert.That(system.KindsOf(item), Is.EqualTo(kinds), $"{proto} is filed wrongly.");
                    em.DeleteEntity(item);
                }
            });
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SwitchingAKindOffStopsAnItemAlreadyHeld()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid grid = default, item = default;
        Entity<WGTidyMagnetComponent> magnet = default;
        await pair.Server.WaitAssertion(() =>
        {
            (grid, magnet) = Station(pair, map.MapId);
            magnet.Comp.PullTimeBase = 2f;
            item = Drop(pair, grid, "Paper", 7.5f, 7.5f);
        });
        await DrydockTest.RunUntil(pair, 300, 1, () => em.HasComponent<WGOreMagnetPulledComponent>(item));

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<WGOreMagnetPulledComponent>(item), Is.True, "The magnet should hold the paper first.");
            magnet.Comp.Settings.Kinds &= ~WGTidyKinds.Papers;
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(IsAt(pair, grid, item, new Vector2i(7, 7)), Is.True, "The paper should be let go where it lay.");
            Assert.That(em.HasComponent<WGOreMagnetPulledComponent>(item), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SomebodyBesideAnItemKeepsItThere()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var map = await pair.CreateTestMap();
        EntityUid grid = default, near = default, away = default, person = default;
        await pair.Server.WaitAssertion(() =>
        {
            (grid, _) = Station(pair, map.MapId);
            near = Drop(pair, grid, Clothes, 8.5f, 8.5f);
            away = Drop(pair, grid, Clothes, 2.5f, 3.5f);
            person = Drop(pair, grid, "MobHuman", 9.5f, 8.5f);
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(TileOf(pair, near), Is.EqualTo(new Vector2i(8, 8)), "An item beside a person should stay.");
            Assert.That(IsAt(pair, grid, away, Front), Is.True, "An item away from everybody should be taken.");
            pair.Server.EntMan.DeleteEntity(person);
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() => Assert.That(IsAt(pair, grid, near, Front), Is.True,
            "Once the person left and the time passed, the item should be taken."));
        await pair.CleanReturnAsync();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task WallsStopItUnlessItIsSetToWorkThroughThem(bool through)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var map = await pair.CreateTestMap();
        EntityUid grid = default, item = default;
        await pair.Server.WaitAssertion(() =>
        {
            (grid, var magnet) = Station(pair, map.MapId);
            magnet.Comp.Settings.ThroughWalls = through;
            for (var x = 0; x < 12; x++)
            {
                DrydockTest.SpawnAnchored(pair, grid, "WallSolid", new Vector2i(x, 2));
            }

            // The unit looks out over the tile in front of it, so a wall across that side hides what is past it.
            item = Drop(pair, grid, Clothes, 5.5f, 0.5f);
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() => Assert.That(IsAt(pair, grid, item, Front), Is.EqualTo(through)));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RectangleKeepsToItsSides()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var map = await pair.CreateTestMap();
        EntityUid grid = default, inside = default, outside = default;
        await pair.Server.WaitAssertion(() =>
        {
            (grid, var magnet) = Station(pair, map.MapId);
            var settings = magnet.Comp.Settings;
            settings.Rectangle = true;
            settings.ThroughWalls = true;
            (settings.West, settings.East, settings.South, settings.North) = (0, 4, 0, 1);
            inside = Drop(pair, grid, Clothes, 9.5f, 6.5f);
            outside = Drop(pair, grid, Clothes, 4.5f, 6.5f);
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(IsAt(pair, grid, inside, Front), Is.True, "An item in the rectangle should be taken.");
            Assert.That(TileOf(pair, outside), Is.EqualTo(new Vector2i(4, 6)), "An item beside the rectangle should stay.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StopsWhenTheTargetIsFullOrGone()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        var system = pair.Server.System<WGTidyMagnetSystem>();
        EntityUid grid = default, rack = default, item = default;
        Entity<WGTidyMagnetComponent> magnet = default;
        await pair.Server.WaitAssertion(() =>
        {
            (grid, magnet) = Station(pair, map.MapId);
            magnet.Comp.Settings.PileLimit = 1;
            magnet.Comp.Settings.Overflow = false;
            rack = DrydockTest.SpawnAnchored(pair, grid, "Rack", new Vector2i(5, 2));
            Drop(pair, grid, Clothes, 5.5f, 2.5f);
            item = Drop(pair, grid, Clothes, 7.5f, 7.5f);
            system.SetTarget(magnet, rack, null);
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(magnet.Comp.Status, Is.EqualTo(WGTidyMagnetStatus.TargetFull));
            Assert.That(TileOf(pair, item), Is.EqualTo(new Vector2i(7, 7)), "With the rack full, the item should stay.");
            magnet.Comp.Settings.PileLimit = 5;
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(IsAt(pair, grid, item, new Vector2i(5, 2)), Is.True, "With room again, the item should reach the rack.");
            em.DeleteEntity(rack);
            item = Drop(pair, grid, Clothes, 7.5f, 7.5f);
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(magnet.Comp.Status, Is.EqualTo(WGTidyMagnetStatus.TargetGone));
            Assert.That(TileOf(pair, item), Is.EqualTo(new Vector2i(7, 7)), "With the rack gone, the item should stay.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A trash bag takes flat paper only from a hand, so a magnet linked to one leaves it.</summary>
    [Test]
    public async Task TrashBagGetsTrashButNoFlatPaper()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid bag = default, paper = default, scrap = default;
        await pair.Server.WaitAssertion(() =>
        {
            var (grid, magnet) = Station(pair, map.MapId);
            bag = Drop(pair, grid, "TrashBag", 5.5f, 4.5f);
            magnet.Comp.Target = bag;
            paper = Drop(pair, grid, "Paper", 7.5f, 7.5f);
            scrap = Drop(pair, grid, "PaperScrap", 3.5f, 7.5f);
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<TransformComponent>(scrap).ParentUid, Is.EqualTo(bag), "Crumpled paper should go in the bag.");
            Assert.That(TileOf(pair, paper), Is.EqualTo(new Vector2i(7, 7)), "Flat paper should stay where it lay.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DisposalUnitGetsTrashButNoCardsOrFullBags()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid unit = default, trash = default, card = default, bag = default;
        await pair.Server.WaitAssertion(() =>
        {
            var (grid, magnet) = Station(pair, map.MapId);
            magnet.Comp.Settings.LaserTrash = false;
            unit = DrydockTest.SpawnAnchored(pair, grid, "DisposalUnit", new Vector2i(5, 2));
            // It would flush what it gets and take it out of sight.
            em.GetComponent<DisposalUnitComponent>(unit).AutomaticEngage = false;
            pair.Server.System<WGTidyMagnetSystem>().SetTarget(magnet, unit, null);
            trash = Drop(pair, grid, Trash, 7.5f, 7.5f);
            card = Drop(pair, grid, "PassengerIDCard", 3.5f, 7.5f);
            bag = Drop(pair, grid, Clothes, 8.5f, 4.5f);
            var containers = pair.Server.System<SharedContainerSystem>();
            var inside = em.SpawnAttachedTo(Trash, em.GetComponent<TransformComponent>(bag).Coordinates);
            Assert.That(containers.Insert(inside, containers.EnsureContainer<Container>(bag, "test")), Is.True);
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() =>
        {
            var container = em.GetComponent<DisposalUnitComponent>(unit).Container;
            Assert.That(container.Contains(trash), Is.True, "Trash should go into the disposal unit.");
            Assert.That(TileOf(pair, card), Is.EqualTo(new Vector2i(3, 7)), "An ID card should stay.");
            Assert.That(TileOf(pair, bag), Is.EqualTo(new Vector2i(8, 4)), "Something with something inside should stay.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PowerLossHalfwayLeavesTheItemWhereItLay()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid grid = default, item = default;
        Entity<WGTidyMagnetComponent> magnet = default;
        await pair.Server.WaitAssertion(() =>
        {
            (grid, magnet) = Station(pair, map.MapId);
            magnet.Comp.PullTimeBase = 5f;
            item = Drop(pair, grid, Clothes, 7.5f, 7.5f);
        });
        await DrydockTest.RunUntil(pair, 300, 1, () => em.HasComponent<WGOreMagnetPulledComponent>(item));

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<WGOreMagnetPulledComponent>(item), Is.True, "The magnet should hold the item first.");
            Assert.That(magnet.Comp.Status, Is.EqualTo(WGTidyMagnetStatus.Working));
            pair.Server.System<PowerReceiverSystem>().SetPowerDisabled(magnet, true);
        });
        await pair.Server.WaitRunTicks(60);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<WGOreMagnetPulledComponent>(item), Is.False, "Without power the magnet should let go.");
            Assert.That(IsAt(pair, grid, item, new Vector2i(7, 7)), Is.True, "The item should still lie where it was.");
            Assert.That(magnet.Comp.Status, Is.EqualTo(WGTidyMagnetStatus.NoPower));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ShipMagnetClearsOnlyTheOutside()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid grid = default, onHull = default, adrift = default, inside = default, far = default;
        EntityUid other = default, othersItem = default, beside = default;
        await pair.Server.WaitAssertion(() =>
        {
            (grid, _) = Ship(pair, map.MapId);
            onHull = Drop(pair, grid, Clothes, 1.5f, 1.5f);
            inside = Drop(pair, grid, Clothes, 6.5f, 6.5f);
            adrift = em.Spawn(Clothes, new MapCoordinates(ShipPos + new Vector2(-2f, 6f), map.MapId));
            far = em.Spawn(Clothes, new MapCoordinates(ShipPos + new Vector2(-9f, 6f), map.MapId));

            other = DrydockTest.CreateShip(pair, map.MapId, ShipPos + new Vector2(16f, 0f));
            DrydockTest.SetFloor(pair, other, 5);
            othersItem = Drop(pair, other, Clothes, 0.5f, 0.5f);
            beside = em.Spawn(Clothes, new MapCoordinates(ShipPos + new Vector2(14f, 2f), map.MapId));
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(IsAt(pair, grid, onHull, Front), Is.True, "An item on the hull should be collected.");
            Assert.That(IsAt(pair, grid, adrift, Front), Is.True, "An item adrift beside the hull should be collected.");
            Assert.That(TileOf(pair, inside), Is.EqualTo(new Vector2i(6, 6)), "An item inside the ship should stay.");
            Assert.That(em.GetComponent<TransformComponent>(far).ParentUid, Is.Not.EqualTo(grid), "An item out past the margin should stay.");
            Assert.That(em.GetComponent<TransformComponent>(othersItem).ParentUid, Is.EqualTo(other), "Another ship's item should stay.");
            Assert.That(em.GetComponent<TransformComponent>(beside).ParentUid, Is.Not.EqualTo(grid),
                "An item adrift beside another ship should stay.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ShipMagnetLeavesABreachedRoomAlone()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid grid = default, item = default;
        Entity<WGTidyMagnetComponent> magnet = default;
        await pair.Server.WaitAssertion(() => (grid, magnet) = Ship(pair, map.MapId));
        await pair.Server.WaitRunTicks(60);

        await pair.Server.WaitAssertion(() =>
        {
            var hull = em.GetComponent<WGHullTidyMagnetComponent>(magnet);
            Assert.That(hull.Inside, Does.Contain(new Vector2i(6, 6)), "The room should have been seen whole.");
            hull.OutsideAge = TimeSpan.Zero;
            hull.NextOutside = TimeSpan.Zero;
            var mapSystem = pair.Server.System<SharedMapSystem>();
            var gridComp = em.GetComponent<MapGridComponent>(grid);
            var walls = new List<EntityUid>();
            mapSystem.GetAnchoredEntities((grid, gridComp), new Vector2i(8, 6), walls);
            foreach (var wall in walls)
            {
                em.DeleteEntity(wall);
            }

            item = Drop(pair, grid, Clothes, 6.5f, 6.5f);
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() => Assert.That(TileOf(pair, item), Is.EqualTo(new Vector2i(6, 6)),
            "An item in a room that was breached should stay."));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ShipMagnetWaitsForPeopleOutsideAndForTheShipToStop()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid grid = default, item = default, person = default;
        Entity<WGTidyMagnetComponent> magnet = default;
        await pair.Server.WaitAssertion(() =>
        {
            (grid, magnet) = Ship(pair, map.MapId);
            item = Drop(pair, grid, Clothes, 1.5f, 1.5f);
            person = Drop(pair, grid, "MobHuman", 1.5f, 4.5f);
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(TileOf(pair, item), Is.EqualTo(new Vector2i(1, 1)), "An item near a person outside should stay.");
            em.DeleteEntity(person);
            pair.Server.System<SharedPhysicsSystem>().SetLinearVelocity(grid, new Vector2(20f, 0f));
        });
        await pair.Server.WaitRunTicks(30);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(magnet.Comp.Status, Is.EqualTo(WGTidyMagnetStatus.ShipMoving));
            pair.Server.System<SharedPhysicsSystem>().SetLinearVelocity(grid, Vector2.Zero);
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() => Assert.That(IsAt(pair, grid, item, Front), Is.True,
            "Once the person is gone and the ship stands still, the item should be collected."));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TwoMagnetsShareOneRackAndBothStopWhenItIsFull()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        var rackTile = new Vector2i(5, 2);
        var items = new List<EntityUid>();
        EntityUid grid = default;
        Entity<WGTidyMagnetComponent> first = default, second = default;
        await pair.Server.WaitAssertion(() =>
        {
            (grid, first) = Station(pair, map.MapId);
            second = Machine(pair, grid, "WGTidyMagnet", new Vector2i(6, 5));
            var rack = DrydockTest.SpawnAnchored(pair, grid, "Rack", rackTile);
            foreach (var magnet in new[] { first, second })
            {
                magnet.Comp.Settings.PileLimit = 3;
                magnet.Comp.Settings.Overflow = false;
                pair.Server.System<WGTidyMagnetSystem>().SetTarget(magnet, rack, null);
            }

            // Both areas hold all of these, so the two also compete for the same items.
            for (var i = 0; i < 5; i++)
            {
                items.Add(Drop(pair, grid, Clothes, 3.5f + i, 7.5f));
            }
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(items.Count(item => IsAt(pair, grid, item, rackTile)), Is.EqualTo(3), "The rack should be filled to its limit.");
            Assert.That(items.Count(item => IsAt(pair, grid, item, TileOf(pair, item)) && TileOf(pair, item).Y == 7), Is.EqualTo(2),
                "The items without room should stay where they lay.");
            Assert.That(items.Any(em.HasComponent<WGOreMagnetPulledComponent>), Is.False, "Neither magnet should still hold anything.");
            Assert.That(first.Comp.Status, Is.EqualTo(WGTidyMagnetStatus.TargetFull));
            Assert.That(second.Comp.Status, Is.EqualTo(WGTidyMagnetStatus.TargetFull));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A disposal unit at 5, 0 that keeps what it gets, so the tests can look into it.</summary>
    private static EntityUid Unit(TestPair pair, EntityUid grid)
    {
        var unit = DrydockTest.SpawnAnchored(pair, grid, "DisposalUnit", new Vector2i(5, 0));
        pair.Server.EntMan.GetComponent<DisposalUnitComponent>(unit).AutomaticEngage = false;
        return unit;
    }

    private static IReadOnlyList<EntityUid> Inside(TestPair pair, EntityUid unit)
    {
        return pair.Server.EntMan.GetComponent<DisposalUnitComponent>(unit).Container.ContainedEntities;
    }

    [Test]
    public async Task TwoHundredFitAndTheNextSendsTheCheapestAway()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var map = await pair.CreateTestMap();
        var system = pair.Server.System<WGTidyMagnetSystem>();
        var pile = new List<EntityUid>();
        EntityUid grid = default, unit = default, late = default;
        Entity<WGTidyMagnetComponent> magnet = default;
        await pair.Server.WaitAssertion(() =>
        {
            (grid, magnet) = Station(pair, map.MapId);
            Assert.That(magnet.Comp.Settings.PileLimit, Is.EqualTo(200));
            unit = Unit(pair, grid);
            for (var i = 0; i < 199; i++)
            {
                pile.Add(Drop(pair, grid, Clothes, Front.X + 0.5f, Front.Y + 0.5f));
            }

            pile.Add(Drop(pair, grid, "SheetSteel1", Front.X + 0.5f, Front.Y + 0.5f));
            Assert.That(system.Judge(magnet, pile[^1]).Price, Is.LessThan(system.Judge(magnet, pile[0]).Price),
                "This test needs a steel sheet to be worth less than clothes.");
        });
        await pair.Server.WaitRunTicks(600);

        var before = 0;
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(pile.All(item => IsAt(pair, grid, item, Front)), Is.True, "Two hundred items should fit.");
            before = system.Lookups;
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() =>
        {
            // Twenty scans at the most, of three lookups each. One for every item would be thousands.
            Assert.That(system.Lookups - before, Is.LessThan(70), "A full pile should not be looked up item by item.");
            late = Drop(pair, grid, Clothes, 8.5f, 7.5f);
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(IsAt(pair, grid, late, Front), Is.True, "The next item should still reach the pile.");
            Assert.That(Inside(pair, unit), Is.EquivalentTo(new[] { pile[^1] }), "Only the cheapest should go to disposal.");
            Assert.That(pile.Count(item => IsAt(pair, grid, item, Front)), Is.EqualTo(199));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FullPileOfKeptItemsReportsIt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var map = await pair.CreateTestMap();
        var kept = new List<EntityUid>();
        EntityUid grid = default, unit = default, item = default;
        Entity<WGTidyMagnetComponent> magnet = default;
        await pair.Server.WaitAssertion(() =>
        {
            (grid, magnet) = Station(pair, map.MapId);
            magnet.Comp.Settings.PileLimit = 4;
            unit = Unit(pair, grid);
            foreach (var proto in new[] { "PassengerIDCard", "PassengerPDA", "SpaceCash100", "NukeDisk" })
            {
                kept.Add(Drop(pair, grid, proto, Front.X + 0.5f, Front.Y + 0.5f));
            }

            item = Drop(pair, grid, Clothes, 7.5f, 7.5f);
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(Inside(pair, unit), Is.Empty, "None of these may go down a disposal unit.");
            Assert.That(kept.All(uid => IsAt(pair, grid, uid, Front)), Is.True);
            Assert.That(TileOf(pair, item), Is.EqualTo(new Vector2i(7, 7)));
            Assert.That(magnet.Comp.Status, Is.EqualTo(WGTidyMagnetStatus.PileKept));
            pair.Server.EntMan.DeleteEntity(unit);
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() => Assert.That(magnet.Comp.Status, Is.EqualTo(WGTidyMagnetStatus.NoDisposal)));
        await pair.CleanReturnAsync();
    }

    /// <summary>A price of 0 because nothing sets one is not a price of 0 on purpose.</summary>
    [Test]
    public async Task UnpricedItemsAreNotTheCheapest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var map = await pair.CreateTestMap();
        var system = pair.Server.System<WGTidyMagnetSystem>();
        EntityUid grid = default, unit = default, demag = default, clothes = default, shard = default, second = default, third = default;
        EntityUid blank = default, note = default;
        var first = new List<EntityUid>();
        Entity<WGTidyMagnetComponent> magnet = default;
        await pair.Server.WaitAssertion(() =>
        {
            (grid, magnet) = Station(pair, map.MapId);
            magnet.Comp.Settings.PileLimit = 5;
            unit = Unit(pair, grid);
            demag = Drop(pair, grid, "Demag", Front.X + 0.5f, Front.Y + 0.5f);
            clothes = Drop(pair, grid, Clothes, Front.X + 0.5f, Front.Y + 0.5f);
            shard = Drop(pair, grid, "ShardGlass", Front.X + 0.5f, Front.Y + 0.5f);
            Assert.That(system.Judge(magnet, demag).MayDispose, Is.False, "Nothing gives a demag a price.");
            Assert.That(system.Judge(magnet, shard), Is.EqualTo(new WGTidyVerdict(WGTidyAction.Pile, true, 0f)),
                "A shard's price is 0 on purpose.");

            // The rules name some unpriced things that are worth nothing.
            blank = Drop(pair, grid, "Paper", Front.X + 0.5f, Front.Y + 0.5f);
            note = Drop(pair, grid, "Paper", Front.X + 0.5f, Front.Y + 0.5f);
            pair.Server.System<PaperSystem>().SetContent((note, pair.Server.EntMan.GetComponent<PaperComponent>(note)), "Meet me at the bar");
            Assert.That(system.Judge(magnet, note).MayDispose, Is.False, "A written note should stay.");
            foreach (var proto in new[] { "Paper", "CardSc2OfClubsBlack", "FloorTileItemSteel", "Magazine45_ACPPistolEmpty" })
            {
                var item = Drop(pair, grid, proto, 0.5f, 11.5f);
                Assert.That(system.Judge(magnet, item), Is.EqualTo(new WGTidyVerdict(WGTidyAction.Pile, true, 0f)),
                    $"{proto} should count as worth nothing.");
                pair.Server.EntMan.DeleteEntity(item);
            }

            // Unpriced as well, so the pile ends up with nothing that may go.
            first.Add(Drop(pair, grid, "Demag", 7.5f, 7.5f));
            first.Add(Drop(pair, grid, "Demag", 6.5f, 7.5f));
        });
        await pair.Server.WaitRunTicks(600);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(Inside(pair, unit), Is.EquivalentTo(new[] { shard, blank }), "What is worth 0 should go first.");
            Assert.That(first.All(item => IsAt(pair, grid, item, Front)), Is.True);
            second = Drop(pair, grid, "Demag", 7.5f, 7.5f);
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(Inside(pair, unit), Is.EquivalentTo(new[] { shard, blank, clothes }), "Then the one with a price.");
            Assert.That(IsAt(pair, grid, second, Front), Is.True);
            third = Drop(pair, grid, "Demag", 7.5f, 7.5f);
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(Inside(pair, unit), Has.Count.EqualTo(3), "No other unpriced thing should go.");
            Assert.That(IsAt(pair, grid, note, Front), Is.True, "The written note should still be there.");
            Assert.That(TileOf(pair, third), Is.EqualTo(new Vector2i(7, 7)));
            Assert.That(magnet.Comp.Status, Is.EqualTo(WGTidyMagnetStatus.PileKept), "A pile of unpriced things is full for good.");

            magnet.Comp.Rules = "WGTidyMagnetTestUnpricedRules";
            Assert.That(system.Judge(magnet, demag).MayDispose, Is.True, "The rules can let unpriced things go.");
            Assert.That(system.Judge(magnet, demag).Price, Is.GreaterThan(system.Judge(magnet, clothes).Price), "They go last.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LaserDestroysRealTrashAndNothingElse()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        var gone = new List<EntityUid>();
        var spared = new List<(EntityUid Uid, string Why)>();
        EntityUid beside = default;
        await pair.Server.WaitAssertion(() =>
        {
            var (grid, _) = Station(pair, map.MapId);
            gone.Add(Drop(pair, grid, Trash, 2.5f, 5.5f));
            gone.Add(Drop(pair, grid, "DrinkColaCanEmpty", 3.5f, 7.5f));
            gone.Add(Drop(pair, grid, "CigaretteSpent", 5.5f, 8.5f));

            spared.Add((Drop(pair, grid, "DrinkColaCan", 4.5f, 7.5f), "a sealed can"));
            spared.Add((Drop(pair, grid, "Cigarette", 6.5f, 7.5f), "a cigarette nobody smoked"));
            spared.Add((Drop(pair, grid, "FoodPlate", 7.5f, 6.5f), "a plate"));
            spared.Add((Drop(pair, grid, "BoxCardboard", 7.5f, 5.5f), "a box"));

            var note = Drop(pair, grid, "PaperScrap", 7.5f, 4.5f);
            pair.Server.System<PaperSystem>().SetContent((note, em.GetComponent<PaperComponent>(note)), "Meet me at the bar");
            spared.Add((note, "a written note"));

            var containers = pair.Server.System<SharedContainerSystem>();
            var bag = Drop(pair, grid, Trash, 3.5f, 4.5f);
            var inside = em.SpawnAttachedTo(Trash, em.GetComponent<TransformComponent>(bag).Coordinates);
            Assert.That(containers.Insert(inside, containers.EnsureContainer<Container>(bag, "test")), Is.True);
            spared.Add((bag, "trash with something in it"));

            beside = Drop(pair, grid, Trash, 9.5f, 8.5f);
            Drop(pair, grid, "MobHuman", 10.5f, 9.5f);
        });
        await pair.Server.WaitRunTicks(600);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(gone.Where(em.EntityExists), Is.Empty, "Real trash should be destroyed.");
            foreach (var (uid, why) in spared)
            {
                Assert.That(em.EntityExists(uid), Is.True, $"The laser should spare {why}.");
            }

            Assert.That(em.EntityExists(beside), Is.True, "The laser should not fire beside a person.");
        });
        await pair.CleanReturnAsync();
    }

    [TestCase(false, -1)]
    [TestCase(true, 0)]
    public async Task LaserCanBeSwitchedOffInTheWindowAndByTheServer(bool window, int server)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var map = await pair.CreateTestMap();
        EntityUid grid = default, trash = default;
        await pair.Server.WaitPost(() =>
        {
            pair.Server.CfgMan.SetCVar(WGTidyMagnetCVars.Laser, server);
            (grid, var magnet) = Station(pair, map.MapId);
            magnet.Comp.Settings.LaserTrash = window;
            trash = Drop(pair, grid, Trash, 7.5f, 7.5f);
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() =>
        {
            pair.Server.CfgMan.SetCVar(WGTidyMagnetCVars.Laser, WGTidyMagnetCVars.Laser.DefaultValue);
            Assert.That(IsAt(pair, grid, trash, Front), Is.True, "Without the laser, trash should go on the pile.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ServerValuesStandInForTheWindow()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var map = await pair.CreateTestMap();
        EntityUid grid = default, item = default;
        Entity<WGTidyMagnetComponent> magnet = default;
        await pair.Server.WaitPost(() =>
        {
            pair.Server.CfgMan.SetCVar(WGTidyMagnetCVars.PileLimit, 1);
            pair.Server.CfgMan.SetCVar(WGTidyMagnetCVars.Overflow, 0);
            (grid, magnet) = Station(pair, map.MapId);
            Unit(pair, grid);
            Drop(pair, grid, Clothes, Front.X + 0.5f, Front.Y + 0.5f);
            item = Drop(pair, grid, Clothes, 7.5f, 7.5f);
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() =>
        {
            pair.Server.CfgMan.SetCVar(WGTidyMagnetCVars.PileLimit, WGTidyMagnetCVars.PileLimit.DefaultValue);
            pair.Server.CfgMan.SetCVar(WGTidyMagnetCVars.Overflow, WGTidyMagnetCVars.Overflow.DefaultValue);
            Assert.That(TileOf(pair, item), Is.EqualTo(new Vector2i(7, 7)), "The server's limit should hold.");
            Assert.That(magnet.Comp.Status, Is.EqualTo(WGTidyMagnetStatus.TargetFull));
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() => Assert.That(IsAt(pair, grid, item, Front), Is.True,
            "At their defaults, the server's values should leave the magnet to its own."));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RulesDecideWhatHappens()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var map = await pair.CreateTestMap();
        EntityUid grid = default, unit = default, trash = default, sheet = default, clothes = default;
        await pair.Server.WaitPost(() =>
        {
            (grid, var magnet) = Station(pair, map.MapId);
            magnet.Comp.Rules = "WGTidyMagnetTestRules";
            unit = Unit(pair, grid);
            trash = Drop(pair, grid, Trash, 7.5f, 7.5f);
            sheet = Drop(pair, grid, "SheetSteel1", 3.5f, 7.5f);
            clothes = Drop(pair, grid, Clothes, 8.5f, 5.5f);
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(Inside(pair, unit), Is.EquivalentTo(new[] { trash }), "Dispose should go straight to the unit.");
            Assert.That(TileOf(pair, sheet), Is.EqualTo(new Vector2i(3, 7)), "Leave should leave it.");
            Assert.That(IsAt(pair, grid, clothes, Front), Is.True, "Pile should bring it to the target.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Not a check: prints what a station magnet costs with 200 items on its pile and 100 lying around it. The goal is
    /// under 0.05 ms a tick on average and no walk over 1 ms.
    /// </summary>
    [Test, Explicit]
    public async Task BenchmarkFullPile()
    {
        const int ticks = 3000;
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var map = await pair.CreateTestMap();
        var system = pair.Server.System<WGTidyMagnetSystem>();
        var walks = new List<double>();
        await pair.Server.WaitPost(() =>
        {
            var (grid, magnet) = Station(pair, map.MapId);
            // The prototype's own timing, and items that are always waiting.
            magnet.Comp.ScanInterval = TimeSpan.FromSeconds(5);
            magnet.Comp.Settings.LyingSeconds = 600;
            magnet.Comp.Settings.Reach = 7f;
            for (var i = 0; i < 200; i++)
            {
                Drop(pair, grid, i % 2 == 0 ? Clothes : "Paper", Front.X + 0.5f, Front.Y + 0.5f);
            }

            for (var i = 0; i < 100; i++)
            {
                Drop(pair, grid, Clothes, i % 10 + 0.5f, 6.5f + i / 10 % 5);
            }
        });
        await pair.Server.WaitRunTicks(1500);
        await pair.Server.WaitPost(() => system.Timed = time => walks.Add(time.TotalMilliseconds));
        await pair.Server.WaitRunTicks(ticks);
        await pair.Server.WaitPost(() => system.Timed = null);

        walks.Sort();
        await TestContext.Out.WriteLineAsync($"{walks.Count} walks in {ticks} ticks: {walks.Sum() / ticks:F4} ms a tick, " +
                                             $"longest walk {walks[^1]:F3} ms, 99th percentile {walks[walks.Count * 99 / 100]:F3} ms");
        await pair.CleanReturnAsync();
    }

    /// <summary>The magnets by Caelestinus' cryotubes reach every dressing room and leave the gun shop next door alone.</summary>
    [Test]
    public async Task CaelestinusMagnetsCoverTheDressingRoomsAndNotTheShop()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        MapId mapId = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<MapLoaderSystem>().TryLoadMap(
                new ResPath("/Maps/_Mono/Outpost/caelestinus_central.yml"), out var loaded, out _), Is.True);
            mapId = loaded!.Value.Comp.MapId;
            server.System<SharedMapSystem>().InitializeMap(mapId);
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            var areas = new List<Box2i>();
            var magnets = em.AllEntityQueryEnumerator<WGTidyMagnetComponent, TransformComponent>();
            while (magnets.MoveNext(out var uid, out var magnet, out var xform))
            {
                if (xform.MapID != mapId)
                    continue;

                Assert.That(em.EntityExists(magnet.Target), Is.True, $"{em.ToPrettyString(uid)} has no target.");
                var target = em.GetComponent<TransformComponent>(magnet.Target!.Value);
                Assert.That(em.GetComponent<MetaDataComponent>(magnet.Target.Value).EntityPrototype?.ID, Is.EqualTo("Rack"));
                Assert.That(target.ParentUid, Is.EqualTo(xform.ParentUid));
                Assert.That((target.LocalPosition - xform.LocalPosition).Length(), Is.LessThan(magnet.TargetRange));
                Assert.That(magnet.Settings.PileLimit, Is.EqualTo(200));
                Assert.That(HasUnitNear(em, xform, magnet.TargetRange), Is.True, $"{em.ToPrettyString(uid)} has no disposal unit in reach.");
                Assert.That(em.GetComponent<ApcPowerReceiverComponent>(uid).Provider, Is.Not.Null,
                    $"{em.ToPrettyString(uid)} is out of reach of power.");

                var settings = magnet.Settings;
                Assert.That(settings.Rectangle, Is.True);
                var tile = xform.LocalPosition.Floored();
                areas.Add(new Box2i(tile.X - settings.West, tile.Y - settings.South, tile.X + settings.East, tile.Y + settings.North));
            }

            Assert.That(areas, Has.Count.EqualTo(2));

            // Both corners are tiles of the area, unlike in Box2i.Contains.
            bool Covered(Vector2i tile) => areas.Any(a =>
                tile.X >= a.Left && tile.X <= a.Right && tile.Y >= a.Bottom && tile.Y <= a.Top);

            var rooms = 0;
            var shop = 0;
            var all = em.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (all.MoveNext(out _, out var meta, out var xform))
            {
                if (xform.MapID != mapId)
                    continue;

                var tile = xform.LocalPosition.Floored();
                switch (meta.EntityPrototype?.ID)
                {
                    case "SpawnPointLatejoin":
                        rooms++;
                        Assert.That(Covered(tile), Is.True, $"The dressing room at {tile} is not covered.");
                        break;
                    case "NonLethalVendingMachine" or "LessLethalVendingMachine" or "VendingMachineAmmoPOIMercenary" or "GunSafe":
                        shop++;
                        Assert.That(Covered(tile), Is.False, $"The shop at {tile} is in a magnet's area.");
                        break;
                }
            }

            Assert.That(rooms, Is.EqualTo(5));
            Assert.That(shop, Is.GreaterThan(0));
            server.System<SharedMapSystem>().DeleteMap(mapId);
        });
        await pair.CleanReturnAsync();
    }

    private static bool HasUnitNear(IEntityManager em, TransformComponent magnet, float range)
    {
        var units = em.AllEntityQueryEnumerator<DisposalUnitComponent, TransformComponent>();
        while (units.MoveNext(out _, out var xform))
        {
            if (xform.ParentUid == magnet.ParentUid && (xform.LocalPosition - magnet.LocalPosition).Length() <= range)
                return true;
        }

        return false;
    }

    [Test]
    public void SettingsAreHeldToTheirLimits()
    {
        var wild = new WGTidyMagnetSettings { Reach = 900f, West = -4, North = 500, LyingSeconds = 0, Wait = -1f, PileLimit = 9999 };
        var held = wild.Clamped(12f);
        Assert.That(held, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(held!.Reach, Is.EqualTo(12f));
            Assert.That(held.West, Is.EqualTo(0));
            Assert.That(held.North, Is.EqualTo(12));
            Assert.That(held.LyingSeconds, Is.EqualTo(10));
            Assert.That(held.Wait, Is.EqualTo(1f));
            Assert.That(held.PileLimit, Is.EqualTo(200));
            Assert.That(new WGTidyMagnetSettings { Reach = float.NaN }.Clamped(12f), Is.Null);
        });
    }
}
