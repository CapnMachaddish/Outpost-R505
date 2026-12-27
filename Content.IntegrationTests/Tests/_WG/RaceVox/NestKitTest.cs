#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Construction;
using Content.Server._WG.RaceVox.NestKit;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Atmos.Piping.Unary.Components;
using Content.Server.Cargo.Systems;
using Content.Server.DeviceNetwork.Systems;
using Content.Shared._Mono.VendingMachine;
using Content.Shared.Atmos;
using Content.Shared.DeviceNetwork.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

#pragma warning disable RA0002 // reads whether machines run

namespace Content.IntegrationTests.Tests._WG.RaceVox;

/// <summary>A nest unpacks only in a small sealed room, runs only while its alarm hangs on that room's wall with power, and never earns money.</summary>
[TestFixture]
[TestOf(typeof(WGNestKitSystem))]
public sealed class NestKitTest
{
    private const string Kit = "WGNestKitFlatpack";

    [Test]
    public async Task ItRunsOnlyWhileItsAlarmHangsWithPower()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await VoxTestKit.AirDeck(pair);
        EntityUid pack = default, wall = default, alarm = default;

        await server.WaitAssertion(() =>
        {
            wall = Room(entMan, map);
            pack = Unpack(entMan, map);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(pack), Is.True, "the kit didn't unpack in a sealed room");
            Assert.That(entMan.GetComponent<TransformComponent>(Find(entMan, "NitrogenCanister").Single()).Anchored, Is.True);
            Assert.That(Vent(entMan), Is.False, "the vent changes the air with no alarm to say so");
            Assert.That(Scrubber(entMan), Is.False, "the scrubber changes the air with no alarm to say so");
            Assert.That(TryHang(entMan, map, 5, 1, wall), Is.True);
        });
        await pair.RunSeconds(4);

        await server.WaitAssertion(() =>
        {
            alarm = Find(entMan, "WGNestAirAlarm").Single();
            Assert.That(entMan.GetComponent<DeviceListComponent>(alarm).Devices, Has.Count.EqualTo(2), "it isn't linked to the vent and the scrubber");
            Assert.That(Scrubber(entMan), Is.False, "it runs with a dead alarm");
            SetPower(entMan, alarm, true);
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(Vent(entMan), Is.True);
            Assert.That(Scrubber(entMan), Is.True);
            SetPower(entMan, alarm, false);
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(Vent(entMan), Is.False, "the vent runs on with a dead alarm");
            Assert.That(Scrubber(entMan), Is.False, "the scrubber runs on with a dead alarm");
            SetPower(entMan, alarm, true);
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(Scrubber(entMan), Is.True, "it didn't start again");
            entMan.DeleteEntity(alarm);
            Assert.That(Vent(entMan), Is.False, "the vent runs on without its alarm");
            Assert.That(Scrubber(entMan), Is.False, "the scrubber runs on without its alarm");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A hole in the room stops the machines too, as the alarm can't answer for what lies beyond.</summary>
    [Test]
    public async Task AScrubberThatIsMovedOrInAnOpenRoomStandsStill()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await VoxTestKit.AirDeck(pair);
        EntityUid wall = default, scrubber = default;

        await server.WaitAssertion(() =>
        {
            wall = Room(entMan, map);
            var vent = VoxTestKit.Place(entMan, map, "WGNestVent", 1, 1);
            scrubber = VoxTestKit.Place(entMan, map, "WGNestScrubber", 3, 1);
            HangNow(entMan, map, 6, 1, vent, scrubber);
        });
        await pair.RunSeconds(4);

        await server.WaitAssertion(() =>
        {
            Assert.That(Scrubber(entMan), Is.True);
            var transform = entMan.System<SharedTransformSystem>();
            transform.Unanchor(scrubber);
            Assert.That(Scrubber(entMan), Is.False, "it runs while it is loose");
            transform.SetCoordinates(scrubber, new EntityCoordinates(map.Grid.Owner, 5.5f, 3.5f));
            Assert.That(transform.AnchorEntity(scrubber), Is.True);
        });
        await pair.RunSeconds(4);

        await server.WaitAssertion(() =>
        {
            Assert.That(Scrubber(entMan), Is.False, "it started by itself where it was put down");
            Assert.That(Vent(entMan), Is.True, "the other machine stopped with it");
            entMan.DeleteEntity(wall);
        });
        await pair.RunSeconds(4);

        await server.WaitAssertion(() => Assert.That(Vent(entMan), Is.False, "it runs in a room with a hole in it"));
        await pair.CleanReturnAsync();
    }

    /// <summary>Three rooms in a row, with the nest in the first. Its alarm belongs on a wall of that room, on either side.</summary>
    [Test]
    public async Task AnAlarmTwoRoomsAwayDoesNothing()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await VoxTestKit.AirDeck(pair);
        EntityUid scrubber = default;

        await server.WaitAssertion(() =>
        {
            var plating = map.Grid.Comp;
            var maps = entMan.System<SharedMapSystem>();
            Assert.That(maps.TryGetTileRef(map.Grid.Owner, plating, new Vector2i(1, 1), out var floor), Is.True);
            for (var x = 8; x <= 12; x++)
            {
                for (var y = 0; y <= 4; y++)
                {
                    maps.SetTile(map.Grid.Owner, plating, new Vector2i(x, y), floor.Tile);
                }
            }

            var near = Room(entMan, map);
            EntityUid far = default;
            for (var x = 7; x <= 12; x++)
            {
                for (var y = 0; y <= 4; y++)
                {
                    if (y is > 0 and < 4 && x is not (9 or 12))
                        continue;

                    var wall = VoxTestKit.Place(entMan, map, "WallSolid", x, y);
                    if (x == 12 && y == 1)
                        far = wall;
                }
            }

            var vent = VoxTestKit.Place(entMan, map, "WGNestVent", 1, 1);
            scrubber = VoxTestKit.Place(entMan, map, "WGNestScrubber", 3, 1);
            Assert.That(TryHang(entMan, map, 11, 1, far), Is.False, "it hangs on a wall of another room");
            HangNow(entMan, map, 12, 1, vent, scrubber);
            Assert.That(TryHang(entMan, map, 7, 1, near), Is.True, "it doesn't hang on the outside of the nest's wall");
        });
        await pair.RunSeconds(3.5f);

        // Both alarms are linked now, but only the far one has power.
        await server.WaitAssertion(() => Assert.That(Scrubber(entMan), Is.False, "an alarm two rooms away started the nest"));
        await pair.CleanReturnAsync();
    }

    /// <summary>The kit's own pipes and canisters, with power: oxygen out, nitrogen in.</summary>
    [Test]
    public async Task ItTradesOxygenForNitrogen()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var atmos = entMan.System<AtmosphereSystem>();
        var map = await VoxTestKit.Deck(pair, 0f, 0f);

        await server.WaitPost(() =>
        {
            Room(entMan, map);
            entMan.EnsureComponent<GridAtmosphereComponent>(map.Grid);
        });
        await pair.RunTicksSync(30);

        float InRoom(Gas gas)
        {
            var total = 0f;
            for (var x = 1; x <= 5; x++)
            {
                for (var y = 1; y <= 3; y++)
                {
                    total += atmos.GetTileMixture(map.Grid.Owner, null, new Vector2i(x, y))?.GetMoles(gas) ?? 0f;
                }
            }

            return total;
        }

        await server.WaitPost(() =>
        {
            for (var x = 1; x <= 5; x++)
            {
                for (var y = 1; y <= 3; y++)
                {
                    var air = atmos.GetTileMixture(map.Grid.Owner, null, new Vector2i(x, y), true)!;
                    air.Temperature = Atmospherics.T20C;
                    air.AdjustMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
                    air.AdjustMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);
                }
            }

            Unpack(entMan, map);
        });
        await pair.RunTicksSync(5);

        var oxygen = 0f;
        var nitrogen = 0f;
        await server.WaitAssertion(() =>
        {
            var vent = Find(entMan, "WGNestVent").Single();
            var scrubber = Find(entMan, "WGNestScrubber").Single();
            SetPower(entMan, vent, true);
            SetPower(entMan, scrubber, true);
            HangNow(entMan, map, 6, 1, vent, scrubber);
            oxygen = InRoom(Gas.Oxygen);
            nitrogen = InRoom(Gas.Nitrogen);
            Assert.That(oxygen, Is.GreaterThan(200f), "the room has no air to begin with");
        });
        await pair.RunSeconds(30);

        await server.WaitAssertion(() =>
        {
            Assert.That(Scrubber(entMan), Is.True);
            Assert.That(InRoom(Gas.Oxygen), Is.LessThan(oxygen * 0.8f), "the scrubber took no oxygen out");
            Assert.That(InRoom(Gas.Nitrogen), Is.GreaterThan(nitrogen), "the vent brought no nitrogen in");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheAlarmTellsPeopleAboutTheAir()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await VoxTestKit.AirDeck(pair);

        await server.WaitAssertion(() =>
        {
            var nests = entMan.System<WGNestKitSystem>();
            var vent = VoxTestKit.Place(entMan, map, "WGNestVent", 2, 2);
            var alarm = VoxTestKit.Place(entMan, map, "WGNestAirAlarm", 3, 2);
            Entity<WGNestAlarmComponent> ent = (alarm, entMan.GetComponent<WGNestAlarmComponent>(alarm));
            Assert.That(nests.ReadAir(ent), Is.EqualTo("wg-nest-alarm-nothing"));

            entMan.System<DeviceListSystem>().UpdateDeviceList(alarm, new[] { vent });
            Assert.That(nests.ReadAir(ent), Is.EqualTo("wg-nest-alarm-oxygen"));
            VoxTestKit.SetAir(entMan, map, 5f, 95f);
            Assert.That(nests.ReadAir(ent), Is.EqualTo("wg-nest-alarm-nobody"));
            VoxTestKit.SetAir(entMan, map, 0f, 100f);
            Assert.That(nests.ReadAir(ent), Is.EqualTo("wg-nest-alarm-vox-air"));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AnOpenRoomIsRefused()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await VoxTestKit.AirDeck(pair);
        EntityUid pack = default;

        await server.WaitAssertion(() =>
        {
            entMan.DeleteEntity(Room(entMan, map));
            pack = Unpack(entMan, map);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(pack), Is.False, "it unpacked in a room with a hole in it");
            Assert.That(Find(entMan, "NitrogenCanister"), Is.Empty);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NothingInItEarnsMoney()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await VoxTestKit.AirDeck(pair);

        await server.WaitAssertion(() =>
        {
            var pricing = entMan.System<PricingSystem>();
            var price = pricing.GetEstimatedVendPrice(server.ResolveDependency<IPrototypeManager>().Index<EntityPrototype>(Kit));
            Assert.That(price, Is.EqualTo(15000));

            var bought = VoxTestKit.Place(entMan, map, Kit, 1, 1);
            entMan.AddComponent<VendingMachinePurchaseComponent>(bought).OriginalPurchasePrice = price;
            Assert.That(pricing.GetPrice(bought), Is.LessThan(price));
            Assert.That(entMan.System<WGFlatpackResaleSystem>().ResalePrice(bought), Is.LessThan(price));

            // Whole, and taken apart as far as it goes, with every sheet at its full worth.
            var parts = new Dictionary<string, int>
            {
                { "GasPort", 2 }, { "NitrogenCanister", 1 }, { "StorageCanister", 1 }, { "WGNestVent", 1 }, { "WGNestScrubber", 1 },
                { "WGNestAlarmPack", 1 }, { "WGNestAirAlarm", 1 }, { "AirAlarmElectronics", 1 }, { "SheetSteel10", 1 }, { "SheetPlasteel10", 1 },
                { "CableApcStack10", 1 },
            };
            var worth = 0.0;
            foreach (var (part, count) in parts)
            {
                worth += pricing.GetPrice(VoxTestKit.Place(entMan, map, part, 3, 3)) * count;
            }

            Assert.That(worth, Is.LessThan(price / 4), "the parts are worth too much of the kit's price");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Walls round a room of five tiles by three, from (1,1) to (5,3). Returns the wall beside (5,1).</summary>
    private static EntityUid Room(IEntityManager entMan, TestMapData map)
    {
        EntityUid beside = default;
        for (var x = 0; x <= 6; x++)
        {
            for (var y = 0; y <= 4; y++)
            {
                if (x is > 0 and < 6 && y is > 0 and < 4)
                    continue;

                var wall = VoxTestKit.Place(entMan, map, "WallSolid", x, y);
                if (x == 6 && y == 1)
                    beside = wall;
            }
        }

        return beside;
    }

    private static EntityUid Unpack(IEntityManager entMan, TestMapData map)
    {
        var pack = VoxTestKit.Place(entMan, map, Kit, 1, 1);
        var user = VoxTestKit.Place(entMan, map, "MobHuman", 3, 1);
        var wrench = VoxTestKit.Place(entMan, map, "Wrench", 3, 1);
        entMan.EventBus.RaiseLocalEvent(pack, new InteractUsingEvent(user, wrench, pack, new EntityCoordinates(map.Grid.Owner, 1.5f, 1.5f)));
        return pack;
    }

    /// <summary>Gives someone a packed alarm and lets them use it on a wall.</summary>
    private static bool TryHang(IEntityManager entMan, TestMapData map, int x, int y, EntityUid wall)
    {
        var user = VoxTestKit.Place(entMan, map, "MobHuman", x, y);
        var packed = VoxTestKit.Place(entMan, map, "WGNestAlarmPack", x, y);
        Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(user, packed), Is.True);
        return entMan.System<WGNestKitSystem>().TryHang((packed, entMan.GetComponent<WGNestAlarmPackComponent>(packed)), user, wall);
    }

    /// <summary>A powered alarm on a tile, linked by hand.</summary>
    private static void HangNow(IEntityManager entMan, TestMapData map, int x, int y, params EntityUid[] machines)
    {
        var alarm = VoxTestKit.Place(entMan, map, "WGNestAirAlarm", x, y);
        SetPower(entMan, alarm, true);
        entMan.System<DeviceListSystem>().UpdateDeviceList(alarm, machines);
    }

    /// <summary>A machine that needs no power counts as powered; one that needs it has none here.</summary>
    private static void SetPower(IEntityManager entMan, EntityUid uid, bool on)
    {
        entMan.System<SharedPowerReceiverSystem>().SetNeedsPower(uid, !on);
    }

    private static bool Vent(IEntityManager entMan)
    {
        return entMan.GetComponent<GasVentPumpComponent>(Find(entMan, "WGNestVent").Single()).Enabled;
    }

    private static bool Scrubber(IEntityManager entMan)
    {
        return entMan.GetComponent<GasVentScrubberComponent>(Find(entMan, "WGNestScrubber").Single()).Enabled;
    }

    private static List<EntityUid> Find(IEntityManager entMan, string prototype)
    {
        var found = new List<EntityUid>();
        var query = entMan.AllEntityQueryEnumerator<MetaDataComponent>();
        while (query.MoveNext(out var uid, out var meta))
        {
            if (meta.EntityPrototype?.ID == prototype)
                found.Add(uid);
        }

        return found;
    }
}
