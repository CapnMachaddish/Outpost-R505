#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Cyborgs;
using Content.Server.Power.EntitySystems;
using Content.Server.Station.Systems;
using Content.Shared._Mono.Company;
using Content.Shared._Rat.Overwatch;
using Content.Shared.Doors.Components;
using Content.Shared.Electrocution;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Station.Components;
using Content.Shared.SurveillanceCamera.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Cyborgs;

/// <summary>
/// An AI works its own doors at once. On another ship it only gets emergency access, beside the crewmate it watches, after
/// ten seconds in which all of that has to stay true.
/// </summary>
[TestFixture]
[TestOf(typeof(WGAiDoorSystem))]
public sealed class WGAiDoorTest
{
    private const string Door = "AirlockShuttle";

    [Test]
    public async Task OtherShipsDoorTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var player = await server.AddDummySession();
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var ui = entMan.System<SharedUserInterfaceSystem>();
        var stationAi = entMan.System<SharedStationAiSystem>();
        var transforms = entMan.System<SharedTransformSystem>();

        EntityUid brain = default, own = default, theirs = default, mate = default, other = default, foreign = default, console = default;
        await server.WaitPost(() =>
        {
            var maps = entMan.System<SharedMapSystem>();
            var power = entMan.System<PowerReceiverSystem>();
            maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(1, 0), map.Tile.Tile);
            var grid = maps.CreateGridEntity(map.MapId);
            other = grid.Owner;
            transforms.SetCoordinates(other, new EntityCoordinates(map.MapUid, new Vector2(40f, 0f)));
            for (var x = 0; x < 12; x++)
                maps.SetTile(other, grid.Comp, new Vector2i(x, 0), map.Tile.Tile);

            brain = WGAiTestHelpers.SpawnAi(entMan, map.GridCoords);
            own = entMan.SpawnAttachedTo(Door, new EntityCoordinates(map.Grid.Owner, new Vector2(1.5f, 0.5f)));
            theirs = entMan.SpawnAttachedTo(Door, new EntityCoordinates(other, new Vector2(0.5f, 0.5f)));
            power.SetNeedsPower(own, false);
            power.SetNeedsPower(theirs, false);
            mate = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(other, new Vector2(2.5f, 0.5f)));
            foreign = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(other, new Vector2(1.5f, 0.5f)));
            foreach (var (person, company) in new[] { (mate, "TSF"), (foreign, "PDV") })
            {
                entMan.EnsureComponent<CompanyComponent>(person).CompanyName = company;
                Assert.That(entMan.System<InventorySystem>().SpawnItemInSlot(person, "neck", "ClothingNeckWearableCamera", true, true), Is.True);
            }

            console = entMan.SpawnAttachedTo("TSFOverwatchComputer", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(player, brain);
        });
        await server.WaitRunTicks(60);

        void Pick(EntityUid door, BaseStationAiAction action)
        {
            ui.OpenUi(door, AiUi.Key, brain);
            ui.RaiseUiMessage(door, AiUi.Key, new StationAiRadialMessage { Event = action, Actor = brain });
        }

        AirlockComponent Airlock(EntityUid door) => entMan.GetComponent<AirlockComponent>(door);
        bool Forcing() => entMan.HasComponent<WGAiDoorOverrideComponent>(theirs);
        void Stand(float x) => transforms.SetCoordinates(mate, new EntityCoordinates(other, new Vector2(x, 0.5f)));

        void Watch(EntityUid person)
        {
            var watching = entMan.EnsureComponent<RatOverwatchWatchingComponent>(brain);
            watching.Console = console;
            watching.Watching = person;
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(Airlock(theirs).Powered, Is.True, "Precondition: the other ship's airlock has power.");

            // Its own door, at once.
            Pick(own, new StationAiEmergencyAccessEvent { EmergencyAccess = true });
            Assert.That(Airlock(own).EmergencyAccess, Is.True, "An AI's own door didn't change at once.");
            Pick(own, new StationAiBoltEvent { Bolted = true });
            Assert.That(entMan.GetComponent<DoorBoltComponent>(own).BoltsDown, Is.True);

            // Another ship's, watching nobody.
            Pick(theirs, new StationAiEmergencyAccessEvent { EmergencyAccess = true });
            Assert.That(ui.IsUiOpen(theirs, AiUi.Key, brain), Is.False, "An AI opened another ship's door menu watching nobody.");
            Assert.That(Forcing(), Is.False);

            // Watching someone its console doesn't offer.
            Watch(foreign);
            Pick(theirs, new StationAiEmergencyAccessEvent { EmergencyAccess = true });
            Assert.That(Forcing(), Is.False, "An AI forced a door beside someone of another faction.");

            // Watching the crewmate beside it: no bolts, no shock, and emergency access only starts.
            Watch(mate);
            Pick(theirs, new StationAiBoltEvent { Bolted = true });
            Pick(theirs, new StationAiElectrifiedEvent { Electrified = true });
            Assert.That(Forcing(), Is.False);
            Pick(theirs, new StationAiEmergencyAccessEvent { EmergencyAccess = true });
            Assert.That(Forcing(), Is.True, "Forcing the door never started.");
            Assert.That(Airlock(theirs).EmergencyAccess, Is.False, "The door opened to everyone at once.");
            Assert.That(entMan.GetComponent<DoorBoltComponent>(theirs).BoltsDown, Is.False, "An AI bolted another ship's door.");
            Assert.That(entMan.GetComponent<ElectrifiedComponent>(theirs).Enabled, Is.False, "An AI shocked another ship's door.");

            Stand(8.5f);
        });
        await pair.RunSeconds(2);

        // The crewmate walked off.
        await server.WaitAssertion(() =>
        {
            Assert.That(Forcing(), Is.False, "The override went on without the crewmate beside the door.");
            Pick(theirs, new StationAiEmergencyAccessEvent { EmergencyAccess = true });
            Assert.That(Forcing(), Is.False, "An AI forced a door eight tiles from its crewmate.");

            Stand(2.5f);
            Pick(theirs, new StationAiEmergencyAccessEvent { EmergencyAccess = true });
            Assert.That(Forcing(), Is.True);
        });
        await pair.RunSeconds(5);

        // The ship's crew cut the AI wire.
        await server.WaitAssertion(() =>
        {
            Assert.That(Forcing(), Is.True);
            stationAi.SetWhitelistEnabled((theirs, entMan.GetComponent<StationAiWhitelistComponent>(theirs)), false);
        });
        await pair.RunSeconds(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(Forcing(), Is.False, "The override went on past a cut AI wire.");
            Assert.That(Airlock(theirs).EmergencyAccess, Is.False);

            stationAi.SetWhitelistEnabled((theirs, entMan.GetComponent<StationAiWhitelistComponent>(theirs)), true);

            // A dead crewmate doesn't count.
            var mobs = entMan.System<MobStateSystem>();
            mobs.ChangeMobState(mate, MobState.Dead);
            Pick(theirs, new StationAiEmergencyAccessEvent { EmergencyAccess = true });
            Assert.That(Forcing(), Is.False, "An AI forced a door beside a dead crewmate.");
            mobs.ChangeMobState(mate, MobState.Alive);

            Pick(theirs, new StationAiEmergencyAccessEvent { EmergencyAccess = true });
            Assert.That(Forcing(), Is.True);
        });

        // The AI's player leaves. The feed goes with them, so it is put back to see that the player is what counts.
        await server.WaitPost(() =>
        {
            server.PlayerMan.SetAttachedEntity(player, null);
            Watch(mate);
        });
        await pair.RunSeconds(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(Forcing(), Is.False, "The override went on for an AI without a player.");
            Assert.That(Airlock(theirs).EmergencyAccess, Is.False);

            server.PlayerMan.SetAttachedEntity(player, brain);
            Watch(mate);
            Pick(theirs, new StationAiEmergencyAccessEvent { EmergencyAccess = true });
            Assert.That(Forcing(), Is.True);
        });

        // Left alone, it takes its ten seconds.
        await pair.RunSeconds(8);
        await server.WaitAssertion(() => Assert.That(Airlock(theirs).EmergencyAccess, Is.False, "The override finished early."));
        await pair.RunSeconds(4);
        await server.WaitAssertion(() =>
        {
            Assert.That(Airlock(theirs).EmergencyAccess, Is.True, "The override never finished.");
            Assert.That(Forcing(), Is.False);
            server.PlayerMan.SetAttachedEntity(player, null);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Door menu commands are the AI's.</summary>
    [Test]
    public async Task DoorCommandSenderTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid brain = default, door = default, person = default;
        await server.WaitPost(() =>
        {
            entMan.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(1, 0), map.Tile.Tile);
            brain = WGAiTestHelpers.SpawnAi(entMan, map.GridCoords);
            person = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            door = entMan.SpawnAttachedTo(Door, new EntityCoordinates(map.Grid.Owner, new Vector2(1.5f, 0.5f)));
            entMan.System<PowerReceiverSystem>().SetNeedsPower(door, false);
        });
        await server.WaitRunTicks(60);

        await server.WaitAssertion(() =>
        {
            foreach (var (sender, works) in new[] { (person, false), (brain, true) })
            {
                entMan.EventBus.RaiseEvent(EventSource.Local, new StationAiRadialMessage
                {
                    Event = new StationAiBoltEvent { Bolted = true },
                    Actor = sender,
                    Entity = entMan.GetNetEntity(door),
                    UiKey = AiUi.Key,
                });
                Assert.That(entMan.GetComponent<DoorBoltComponent>(door).BoltsDown, Is.EqualTo(works));
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>On a station of two grids an AI works the doors of both, and its client offers it every action.</summary>
    [Test]
    public async Task StationOfTwoGridsTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid brain = default, door = default, docked = default;
        await server.WaitPost(() =>
        {
            var maps = entMan.System<SharedMapSystem>();
            var stations = entMan.System<StationSystem>();
            EntityUid Grid(float x)
            {
                var grid = maps.CreateGridEntity(map.MapId);
                entMan.System<SharedTransformSystem>().SetCoordinates(grid.Owner, new EntityCoordinates(map.MapUid, new Vector2(x, 0f)));
                maps.SetTile(grid.Owner, grid.Comp, Vector2i.Zero, map.Tile.Tile);
                return grid.Owner;
            }

            EntityUid Airlock(EntityUid grid)
            {
                var airlock = entMan.SpawnAttachedTo(Door, new EntityCoordinates(grid, new Vector2(0.5f, 0.5f)));
                entMan.System<PowerReceiverSystem>().SetNeedsPower(airlock, false);
                return airlock;
            }

            EntityUid Station(params EntityUid[] grids)
            {
                var station = entMan.Spawn();
                entMan.EnsureComponent<StationDataComponent>(station);
                foreach (var grid in grids)
                {
                    stations.AddGridToStation(station, grid);
                }

                return station;
            }

            var wing = Grid(4f);
            var ship = Grid(8f);
            Station(map.Grid.Owner, wing);
            Station(ship);
            brain = WGAiTestHelpers.SpawnAi(entMan, map.GridCoords);
            door = Airlock(wing);
            docked = Airlock(ship);
            server.PlayerMan.SetAttachedEntity(pair.Player!, brain);
        });
        await pair.RunTicksSync(60);

        await server.WaitAssertion(() =>
        {
            var ui = entMan.System<SharedUserInterfaceSystem>();
            ui.OpenUi(door, AiUi.Key, brain);
            ui.RaiseUiMessage(door, AiUi.Key, new StationAiRadialMessage { Event = new StationAiBoltEvent { Bolted = true }, Actor = brain });
            Assert.That(entMan.GetComponent<DoorBoltComponent>(door).BoltsDown, Is.True, "An AI can't bolt a door on another grid of its station.");
        });

        var (clientBrain, clientDoor, clientDocked) = (pair.ToClientUid(brain), pair.ToClientUid(door), pair.ToClientUid(docked));
        await client.WaitAssertion(() =>
        {
            var stationAi = client.EntMan.System<Content.Client.Silicons.StationAi.StationAiSystem>();
            Assert.That(stationAi.WGIsOwn(clientBrain, clientDoor), Is.True, "The client takes a door of the AI's own station for another ship's.");
            Assert.That(stationAi.WGIsOwn(clientBrain, clientDocked), Is.False, "The client takes a docked ship's door for the station's.");
            foreach (var (airlock, left) in new[] { (clientDoor, 3), (clientDocked, 1) })
            {
                var actions = new List<StationAiRadial>
                {
                    new() { Event = new StationAiBoltEvent { Bolted = true } },
                    new() { Event = new StationAiElectrifiedEvent { Electrified = true } },
                    new() { Event = new StationAiEmergencyAccessEvent { EmergencyAccess = true } },
                };
                stationAi.WGTrimDoorActions(airlock, actions);
                Assert.That(actions, Has.Count.EqualTo(left));
            }
        });
        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, null));

        await pair.CleanReturnAsync();
    }

    /// <summary>An AI only starts watching someone its overwatch console offers.</summary>
    [Test]
    public async Task WatchOnlyOfferedTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var brain = WGAiTestHelpers.SpawnAi(entMan, map.GridCoords, "PlayerStationAiTSFMC");
            var console = entMan.SpawnAttachedTo("TSFOverwatchComputer", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, brain);

            var people = new List<EntityUid>();
            foreach (var company in new[] { "PDV", "TSF" })
            {
                var person = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
                entMan.EnsureComponent<CompanyComponent>(person).CompanyName = company;
                Assert.That(entMan.System<InventorySystem>().SpawnItemInSlot(person, "neck", "ClothingNeckWearableCamera", true, true), Is.True);
                people.Add(person);
            }

            EntityUid? Watch(EntityUid person)
            {
                entMan.EventBus.RaiseLocalEvent(console,
                    new OverwatchViewCameraMessage(entMan.GetNetEntity(person)) { Actor = brain, UiKey = OverwatchUiKey.Key });
                return entMan.TryGetComponent<RatOverwatchWatchingComponent>(brain, out var watching) ? watching.Watching : null;
            }

            Assert.That(Watch(people[0]), Is.Null, "An AI watches someone its console doesn't offer.");
            Assert.That(Watch(people[1]), Is.EqualTo(people[1]));
            server.PlayerMan.SetAttachedEntity(pair.Player!, null);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A body camera in a spare neck slot can be watched, lets an AI help with doors, and is released when the feed ends.</summary>
    [Test]
    public async Task SpareNeckSlotCameraTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await WolfmedGameTest.CreateTestMap(pair);

        await server.WaitAssertion(() =>
        {
            var brain = WGAiTestHelpers.SpawnAi(entMan, map.GridCoords, "PlayerStationAiTSFMC");
            var console = entMan.SpawnAttachedTo("TSFOverwatchComputer", map.GridCoords);
            var person = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            entMan.EnsureComponent<CompanyComponent>(person).CompanyName = "TSF";
            var inventory = entMan.System<InventorySystem>();
            Assert.That(inventory.SpawnItemInSlot(person, "neck2", "ClothingNeckWearableCamera", true, true), Is.True,
                "Precondition: a camera fits a spare neck slot.");
            Assert.That(inventory.TryGetSlotEntity(person, "neck2", out var worn), Is.True, "Precondition: the camera is worn.");
            var camera = entMan.GetComponent<SurveillanceCameraComponent>(worn!.Value);
            server.PlayerMan.SetAttachedEntity(pair.Player!, brain);

            entMan.EventBus.RaiseLocalEvent(console,
                new OverwatchViewCameraMessage(entMan.GetNetEntity(person)) { Actor = brain, UiKey = OverwatchUiKey.Key });
            Assert.That(entMan.TryGetComponent<RatOverwatchWatchingComponent>(brain, out var watching), Is.True,
                "The console can't watch a camera in a spare neck slot.");
            Assert.That(entMan.System<WGAiDoorSystem>().MayWatch(watching!, person), Is.True,
                "The AI can't help someone with a camera in a spare neck slot.");
            Assert.That(camera.ActiveViewers, Does.Contain(brain), "The feed didn't begin on the worn camera.");

            // A second camera, on by default, in a slot that is searched first.
            Assert.That(inventory.SpawnItemInSlot(person, "neck", "ClothingNeckWearableCamera", true, true), Is.True,
                "Precondition: a second camera fits the main neck slot.");
            entMan.EventBus.RaiseLocalEvent(console, new OverwatchStopWatchingMessage { Actor = brain, UiKey = OverwatchUiKey.Key });
            Assert.That(camera.ActiveViewers, Is.Empty, "The feed didn't end on the camera it began on.");
            Assert.That(camera.ActiveMonitors, Is.Empty, "The camera still counts as in use after the feed ended.");
            server.PlayerMan.SetAttachedEntity(pair.Player!, null);
        });

        await pair.CleanReturnAsync();
    }
}
