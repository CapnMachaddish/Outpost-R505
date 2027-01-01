#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Cyborgs;
using Content.Server._WG.AiCockpit;
using Content.Server._WG.AiCoreCell;
using Content.Server._WG.AiSight;
using Content.Server._WG.Cyborgs;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.AiCockpit;
using Content.Shared._WG.AiCoreCell;
using Content.Shared._WG.AiSight;
using Content.Shared.Emp;
using Content.Shared.Eye;
using Content.Shared.Interaction;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Stealth;
using Content.Shared.Stealth.Components;
using Robust.Server.GameObjects;
using Robust.Shared;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using ClientSight = Content.Client._WG.AiSight.WGAiSightSystem;

namespace Content.IntegrationTests.Tests._WG.AiSight;

/// <summary>What the server sends an AI and what it lets it click: machines without a camera, people as shapes without a name, and quiet rooms.</summary>
[TestFixture]
[TestOf(typeof(WGAiSightSystem))]
public sealed class WGAiSightTest
{
    private const string Door = "AirlockShuttle";
    private const string Console = "ComputerGunneryConsole";

    /// <summary>
    /// Somebody only a door sees comes to the AI's client as a number and a place, and the client is never sent the person or what
    /// they carry. In front of a camera it is, and the shape goes.
    /// </summary>
    [Test]
    public async Task ShapeHasNoIdentityTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var sight = entMan.System<WGAiSightSystem>();
        await StartPvs(pair);
        await WakeAi(pair, map);

        EntityUid person = default, item = default;
        await server.WaitPost(() =>
        {
            person = entMan.SpawnAttachedTo("MobHuman", At(map, 20.5f));
            item = entMan.GetComponent<TransformComponent>(person).ChildEnumerator.MoveNext(out var child) ? child : person;
        });
        await pair.RunTicksSync(40);

        await server.WaitAssertion(() =>
        {
            Assert.That(sight.IsUnseen(person), Is.True, "No camera shows them and they are sent to the AI.");
            Assert.That(entMan.GetComponent<EyeComponent>(pair.Player!.AttachedEntity!.Value).VisibilityMask & (int) VisibilityFlags.WGAiUnseen, Is.Zero);
        });
        await client.WaitAssertion(() =>
        {
            Assert.That(HasEntity(pair, person), Is.False, "The AI's client was sent somebody it sees only as a shape.");
            Assert.That(HasEntity(pair, item), Is.False, "The AI's client was sent a part of somebody it sees only as a shape.");
            var shapes = client.System<ClientSight>().Shapes;
            Assert.That(shapes, Has.Count.EqualTo(1), "The door doesn't show who stands beside it.");
            Assert.That(shapes.Single().To.X, Is.EqualTo(20.5f).Within(0.1f));
        });

        // Out of the door's reach nothing is told at all.
        await Move(pair, person, At(map, 26.5f));
        await client.WaitAssertion(() =>
        {
            Assert.That(HasEntity(pair, person), Is.False);
            Assert.That(client.System<ClientSight>().Shapes, Is.Empty, "A shape is still told of where nothing sees.");
        });

        await Move(pair, person, At(map, 3.5f));
        await client.WaitAssertion(() =>
        {
            Assert.That(HasEntity(pair, person), Is.True, "The core sees them and the client doesn't have them.");
            Assert.That(client.System<ClientSight>().Shapes, Is.Empty, "Somebody in front of a camera is still a shape.");
        });

        await Finish(pair);
    }

    /// <summary>Everyone but an AI looking round goes on seeing people no camera shows, and so does the AI once the sense is off.</summary>
    [Test]
    public async Task OthersSeeTheUnseenTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        await StartPvs(pair);
        var brain = await WakeAi(pair, map);
        var watcher = await server.AddDummySession();

        EntityUid person = default, ghost = default;
        await server.WaitPost(() =>
        {
            person = entMan.SpawnAttachedTo("MobHuman", At(map, 26.5f));
            ghost = entMan.SpawnAttachedTo("MobObserver", At(map, 25.5f));
            server.PlayerMan.SetAttachedEntity(watcher, ghost);
        });
        await pair.RunTicksSync(40);

        await server.WaitAssertion(() =>
        {
            var mask = entMan.GetComponent<MetaDataComponent>(person).VisibilityMask;
            Assert.That(mask & (int) VisibilityFlags.WGAiUnseen, Is.Not.Zero, "Precondition: the person is hidden.");
            Assert.That(entMan.GetComponent<EyeComponent>(ghost).VisibilityMask & mask, Is.EqualTo((int) mask), "A ghost can't see somebody hidden from an AI.");
            entMan.System<SharedEyeSystem>().RefreshVisibilityMask(ghost);
            Assert.That(entMan.GetComponent<EyeComponent>(ghost).VisibilityMask & mask, Is.EqualTo((int) mask), "A refreshed eye lost the layer.");
            server.CfgMan.SetCVar(AiSightCVars.Eyes, false);
        });
        await pair.RunTicksSync(40);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<WGAiSightSystem>().IsUnseen(person), Is.False, "The switch left somebody hidden.");
            Assert.That(entMan.System<WGAiSightSystem>().IsBlind(brain), Is.False);
        });
        await pair.Client.WaitAssertion(() =>
        {
            Assert.That(HasEntity(pair, person), Is.True, "With the sense off the AI isn't sent people as before.");
            Assert.That(pair.Client.System<ClientSight>().Chunks, Is.Empty, "The switch left watched tiles at the client.");
        });

        await server.WaitPost(() => server.CfgMan.SetCVar(AiSightCVars.Eyes, true));
        await Finish(pair);
    }

    /// <summary>A click on another ship is only answered where the AI's own cameras look, so it finds nothing it can't see.</summary>
    [Test]
    public async Task AnotherShipIsOnlyNamedInSightTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var brain = await WakeAi(pair, map);

        EntityUid seen = default, hidden = default;
        await server.WaitPost(() =>
        {
            seen = OnAnotherShip(new Vector2(3f, 3f));
            hidden = OnAnotherShip(new Vector2(3f, 60f));
        });
        var answers = entMan.System<WGAiAnswerSystem>();
        var named = false;
        for (var tick = 0; tick < 600 && !named; tick++)
        {
            await pair.RunTicksSync(1);
            await server.WaitPost(() => named = answers.WhyNot(brain, seen) == WGAiRefusal.OtherShip);
        }

        Assert.That(named, "The console a camera shows is never named as another ship's.");
        await server.WaitAssertion(() =>
        {
            Assert.That(answers.WhyNot(brain, hidden), Is.Null, "The answer gives away a console no camera shows.");
        });
        await Finish(pair);
        return;

        EntityUid OnAnotherShip(Vector2 place)
        {
            var maps = entMan.System<SharedMapSystem>();
            var other = maps.CreateGridEntity(map.MapId);
            entMan.System<SharedTransformSystem>().SetCoordinates(other, new EntityCoordinates(map.MapUid, place));
            maps.SetTile(other.Owner, other.Comp, Vector2i.Zero, map.Tile.Tile);
            return entMan.SpawnAttachedTo(Console, new EntityCoordinates(other.Owner, new Vector2(0.5f, 0.5f)));
        }
    }

    /// <summary>A cloak holds against machines.</summary>
    [Test]
    public async Task CloakLeavesNoShapeTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        await WakeAi(pair, map);
        await server.WaitPost(() =>
        {
            var person = entMan.SpawnAttachedTo("MobHuman", At(map, 20.5f));
            var stealth = entMan.EnsureComponent<StealthComponent>(person);
            entMan.System<SharedStealthSystem>().SetVisibility(person, 0f, stealth);
        });
        await pair.RunTicksSync(40);

        await pair.Client.WaitAssertion(() => Assert.That(pair.Client.System<ClientSight>().Shapes, Is.Empty, "A machine sees through a cloak."));
        await Finish(pair);
    }

    /// <summary>
    /// A machine no camera shows can be clicked while it has power and a whole AI wire and no EMP holds it, on the AI's own ship. One
    /// that asks for a camera still needs it, and the switch takes all of it away.
    /// </summary>
    [Test]
    public async Task MachinesReportTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var power = entMan.System<PowerReceiverSystem>();
        var reach = entMan.System<SharedInteractionSystem>();

        EntityUid brain = default, console = default, drydock = default, person = default, theirs = default;
        await server.WaitPost(() =>
        {
            Floor(entMan, map, 40);
            brain = WGAiTestHelpers.SpawnAi(entMan, At(map, 0.5f));
            console = entMan.SpawnAttachedTo(Console, At(map, 30.5f));
            drydock = entMan.SpawnAttachedTo("WGComputerMobileDrydock", At(map, 32.5f));
            person = entMan.SpawnAttachedTo("MobHuman", At(map, 31.5f));

            var maps = entMan.System<SharedMapSystem>();
            var other = maps.CreateGridEntity(map.MapId);
            entMan.System<SharedTransformSystem>().SetCoordinates(other, new EntityCoordinates(map.MapUid, new Vector2(0f, 20f)));
            maps.SetTile(other.Owner, other.Comp, Vector2i.Zero, map.Tile.Tile);
            theirs = entMan.SpawnAttachedTo(Console, new EntityCoordinates(other.Owner, new Vector2(0.5f, 0.5f)));
            foreach (var uid in new[] { console, drydock, theirs })
                power.SetNeedsPower(uid, false);
        });
        await pair.RunTicksSync(60);

        await server.WaitAssertion(() =>
        {
            bool Clicks(EntityUid uid) => reach.InRangeAndAccessible(brain, uid);
            var stationAi = entMan.System<SharedStationAiSystem>();
            var wire = (console, entMan.GetComponent<StationAiWhitelistComponent>(console));

            Assert.That(Clicks(console), Is.True, "A machine with power and a whole wire doesn't report to its AI.");
            Assert.That(entMan.System<WGAiSystemsMenuSystem>().Consoles(brain), Is.EquivalentTo(new[] { console }));
            Assert.That(Clicks(drydock), Is.False, "A drydock console works without a camera on it.");
            Assert.That(Clicks(person), Is.False, "An AI reaches somebody beside a machine that reports.");
            Assert.That(Clicks(theirs), Is.False, "Another ship's machine reports to the AI.");

            stationAi.SetWhitelistEnabled(wire, false);
            Assert.That(Clicks(console), Is.False, "A cut AI wire doesn't stop the clicks.");
            stationAi.SetWhitelistEnabled(wire, true);

            entMan.EnsureComponent<EmpDisabledComponent>(console);
            Assert.That(Clicks(console), Is.False, "A machine under an EMP reports.");
            entMan.RemoveComponent<EmpDisabledComponent>(console);
            Assert.That(Clicks(console), Is.True);

            server.CfgMan.SetCVar(AiSightCVars.Machines, false);
            Assert.That(Clicks(console), Is.False, "The switch is off and the machine still reports.");
            server.CfgMan.SetCVar(AiSightCVars.Machines, true);

            power.SetNeedsPower(console, true);
        });
        await pair.RunTicksSync(60);

        // A computer runs on for a while on the battery inside it, and reports as long as it does.
        await server.WaitAssertion(() =>
        {
            Assert.That(power.IsPowered(console), Is.True, "Precondition: a computer has a battery of its own.");
            Assert.That(reach.InRangeAndAccessible(brain, console), Is.True, "A computer on its own battery doesn't report.");
            entMan.System<BatterySystem>().SetCharge(console, 0f);
        });

        var powered = true;
        for (var i = 0; i < 60 && powered; i++)
        {
            await pair.RunTicksSync(1);
            await server.WaitPost(() => powered = power.IsPowered(console));
        }

        // In the very tick it goes out, without waiting for the next reading of the ship's machines.
        await server.WaitAssertion(() =>
        {
            Assert.That(powered, Is.False, "Precondition: the console has lost its power.");
            Assert.That(reach.InRangeAndAccessible(brain, console), Is.False, "A machine without power reports.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Wall buttons, switches and levers aren't anchored to a tile. They report to their AI all the same, and show it nobody
    /// (report 3086).
    /// </summary>
    [TestCase("SignalButton")]
    [TestCase("SignalSwitch")]
    [TestCase("TwoWayLever")]
    public async Task ButtonsReportTest(string prototype)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        await StartPvs(pair);

        EntityUid button = default, person = default;
        await server.WaitPost(() =>
        {
            Floor(entMan, map, 40);
            button = entMan.SpawnAttachedTo(prototype, At(map, 30.5f));
        });
        var brain = await WakeAi(pair, map);
        await server.WaitPost(() => person = entMan.SpawnAttachedTo("MobHuman", At(map, 31.5f)));
        await pair.RunTicksSync(90);

        await server.WaitAssertion(() =>
        {
            var sight = entMan.System<WGAiSightSystem>();
            Assert.That(entMan.GetComponent<TransformComponent>(button).Anchored, Is.False, "Precondition: the button isn't anchored.");
            Assert.That(entMan.System<SharedInteractionSystem>().InRangeAndAccessible(brain, button), Is.True, "A button no camera shows doesn't report to its AI.");
            Assert.That(sight.Reporting(map.Grid.Owner).Select(entry => entry.Machine), Does.Contain(button), "The button isn't on the ship's plans.");
            Assert.That(sight.IsUnseen(person), Is.True, "Precondition: no camera shows who stands beside the button.");
        });
        await pair.Client.WaitAssertion(() => Assert.That(pair.Client.System<ClientSight>().Shapes, Is.Empty, "A button shows its AI who stands beside it."));

        await Finish(pair);
    }

    /// <summary>
    /// The window of a machine no camera shows stays open for as long as the machine reports. It closes, at the client too, when the AI
    /// wire is cut or the power goes.
    /// </summary>
    [Test]
    public async Task OpenWindowFollowsTheMachineTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var ui = entMan.System<SharedUserInterfaceSystem>();
        var power = entMan.System<PowerReceiverSystem>();
        var brain = await WakeAi(pair, map);

        EntityUid door = default;
        await server.WaitPost(() =>
        {
            door = entMan.SpawnAttachedTo(Door, At(map, 25.5f));
            power.SetNeedsPower(door, false);
        });
        await pair.RunSeconds(2f);

        await Open();
        await pair.RunSeconds(3f);
        await AssertOpen(true, "The door menu of a door off camera closed by itself.");

        await SetWire(false);
        await pair.RunTicksSync(10);
        await AssertOpen(false, "Cutting the AI wire left the door menu open.");

        await SetWire(true);
        await Open();
        await AssertOpen(true, "Mending the wire didn't let the AI back in.");
        await server.WaitPost(() => power.SetNeedsPower(door, true));
        await pair.RunSeconds(2f);
        await AssertOpen(false, "The door menu outlived the door's power.");

        await Finish(pair);
        return;

        async Task Open()
        {
            await server.WaitAssertion(() => Assert.That(ui.TryOpenUi(door, AiUi.Key, brain), Is.True));
            await pair.RunTicksSync(10);
        }

        async Task SetWire(bool whole)
        {
            await server.WaitPost(() => entMan.System<SharedStationAiSystem>()
                .SetWhitelistEnabled((door, entMan.GetComponent<StationAiWhitelistComponent>(door)), whole));
        }

        async Task AssertOpen(bool open, string message)
        {
            await server.WaitAssertion(() => Assert.That(ui.IsUiOpen(door, AiUi.Key, brain), Is.EqualTo(open), message));
            await pair.Client.WaitAssertion(() =>
            {
                var client = pair.Client.EntMan;
                Assert.That(client.System<SharedUserInterfaceSystem>().IsUiOpen(client.GetEntity(entMan.GetNetEntity(door)), AiUi.Key,
                    client.GetEntity(entMan.GetNetEntity(brain))), Is.EqualTo(open), $"{message} (client)");
            });
        }
    }

    /// <summary>
    /// A watched body camera shows its wearer and who is beside them, and nobody else: those round the core stay hidden though the
    /// wearer's own eye would see them.
    /// </summary>
    [Test]
    public async Task BodyCameraShowsOnlyItsOwnTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var eyes = entMan.System<SharedEyeSystem>();
        await StartPvs(pair);
        var brain = await WakeAi(pair, map, 60);
        var wearerPlayer = await server.AddDummySession();

        EntityUid wearer = default, mate = default, nearCore = default;
        await server.WaitPost(() =>
        {
            wearer = entMan.SpawnAttachedTo("MobHuman", At(map, 50.5f));
            mate = entMan.SpawnAttachedTo("MobHuman", At(map, 52.5f));
            nearCore = entMan.SpawnAttachedTo("MobHuman", At(map, 10.5f));
            server.PlayerMan.SetAttachedEntity(wearerPlayer, wearer);
        });
        await pair.RunTicksSync(40);
        await server.WaitPost(() => eyes.SetTarget(brain, wearer));
        await pair.RunTicksSync(60);

        await server.WaitAssertion(() =>
            Assert.That(pair.Player!.ViewSubscriptions, Does.Not.Contain(wearer), "The AI looks through the wearer's own eye."));
        await pair.Client.WaitAssertion(() =>
        {
            Assert.That(HasEntity(pair, wearer), Is.True, "The feed lost its wearer.");
            Assert.That(HasEntity(pair, mate), Is.True, "The feed doesn't show who is beside the wearer.");
            Assert.That(HasEntity(pair, nearCore), Is.False, "A feed let the AI see somebody by its core no camera shows.");
        });

        await server.WaitPost(() =>
        {
            Assert.That(entMan.System<SharedStationAiSystem>().TryGetCore(brain, out var core), Is.True);
            eyes.SetTarget(brain, core.Comp!.RemoteEntity);
        });
        await pair.RunSeconds(2f);
        await server.WaitAssertion(() => Assert.That(entMan.System<WGAiSightSystem>().IsUnseen(wearer), Is.True, "The wearer is shown after the feed has ended."));
        await Finish(pair);
    }

    /// <summary>People are hidden the moment an AI begins to look round, and those its cameras show come back once the ship is worked out.</summary>
    [Test]
    public async Task NobodyIsShownBeforeTheShipIsReadyTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var sight = entMan.System<WGAiSightSystem>();

        EntityUid near = default, far = default;
        await server.WaitAssertion(() =>
        {
            Floor(entMan, map, 40);
            near = entMan.SpawnAttachedTo("MobHuman", At(map, 2.5f));
            far = entMan.SpawnAttachedTo("MobHuman", At(map, 30.5f));
            var brain = WGAiTestHelpers.SpawnAi(entMan, At(map, 0.5f));
            server.PlayerMan.SetAttachedEntity(pair.Player!, brain);
            Assert.That(sight.IsBlind(brain), Is.True);
            Assert.That(sight.IsUnseen(far), Is.True, "Somebody no camera shows is sent until the ship is worked out.");
        });
        await pair.RunSeconds(6f);

        await server.WaitAssertion(() =>
        {
            Assert.That(sight.IsUnseen(near), Is.False, "Somebody in front of the core stayed hidden.");
            Assert.That(sight.IsUnseen(far), Is.True);
        });
        await Finish(pair);
    }

    /// <summary>
    /// The AI of a loose core is sent who stands beside the core and nobody else, on its ship and in space, and works no machine.
    /// Wrenched down, on the same ship or another, it has its ship's sight again.
    /// </summary>
    [Test]
    public async Task LooseCoreSeesWhoIsBesideItTest([Values] bool otherShip)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var sight = entMan.System<WGAiSightSystem>();
        var stationAi = entMan.System<SharedStationAiSystem>();
        var transforms = entMan.System<SharedTransformSystem>();
        await StartPvs(pair);
        var brain = await WakeAi(pair, map);

        EntityUid core = default, beside = default, away = default, door = default, theirDoor = default, ship = map.Grid.Owner;
        await server.WaitPost(() =>
        {
            Assert.That(stationAi.TryGetCore(brain, out var found), Is.True);
            core = found.Owner;
            beside = entMan.SpawnAttachedTo("MobHuman", At(map, 2.5f));

            // The core's own camera shows them while it is wrenched down.
            away = entMan.SpawnAttachedTo("MobHuman", At(map, 6.5f));
            door = entMan.SpawnAttachedTo(Door, At(map, 25.5f));
            entMan.System<PowerReceiverSystem>().SetNeedsPower(door, false);
            if (!otherShip)
                return;

            var maps = entMan.System<SharedMapSystem>();
            var other = maps.CreateGridEntity(map.MapId);
            ship = other.Owner;
            transforms.SetWorldPosition(ship, transforms.GetWorldPosition(map.Grid.Owner) + new Vector2(0f, 60f));
            for (var x = 0; x < 30; x++)
                maps.SetTile(ship, other.Comp, new Vector2i(x, 0), map.Tile.Tile);
            theirDoor = entMan.SpawnAttachedTo(Door, new EntityCoordinates(ship, new Vector2(21.5f, 0.5f)));
            entMan.System<PowerReceiverSystem>().SetNeedsPower(theirDoor, false);
        });
        await pair.RunSeconds(2f);
        await pair.Client.WaitAssertion(() => Assert.That(HasEntity(pair, away), Is.True, "Precondition: the core shows them."));

        await server.WaitPost(() => transforms.Unanchor(core));
        await pair.RunTicksSync(30);
        await server.WaitAssertion(() =>
        {
            Assert.That(sight.IsKeptFrom(brain, beside), Is.False);
            Assert.That(sight.IsKeptFrom(brain, away), Is.True, "A loose core sees farther than its few tiles.");
            Assert.That(entMan.System<SharedInteractionSystem>().InRangeAndAccessible(brain, door), Is.False, "A machine reports to a loose core.");
        });
        await pair.Client.WaitAssertion(() =>
        {
            Assert.That(HasEntity(pair, beside), Is.True, "An AI isn't sent who stands beside its loose core.");
            Assert.That(HasEntity(pair, away), Is.False, "An AI is sent somebody its loose core doesn't see.");
            Assert.That(pair.Client.System<ClientSight>().Machines, Is.Empty, "The plan of the ship is kept after the core came loose.");
        });

        // Out in space with one of them.
        await server.WaitPost(() =>
        {
            transforms.SetCoordinates(core, new EntityCoordinates(map.MapUid, new Vector2(0f, 30f)));
            transforms.SetCoordinates(away, new EntityCoordinates(map.MapUid, new Vector2(2f, 30f)));
        });
        await pair.RunTicksSync(30);
        await server.WaitAssertion(() => Assert.That(sight.IsKeptFrom(brain, away), Is.False, "A core in space doesn't see who floats beside it."));

        await server.WaitPost(() =>
        {
            transforms.SetCoordinates(core, new EntityCoordinates(ship, new Vector2(0.5f, 0.5f)));
            transforms.AnchorEntity((core, entMan.GetComponent<TransformComponent>(core)));
            transforms.SetCoordinates(beside, new EntityCoordinates(ship, new Vector2(20.5f, 0.5f)));
            transforms.SetCoordinates(away, new EntityCoordinates(ship, new Vector2(5.5f, 0.5f)));
        });
        await pair.RunSeconds(3f);
        await server.WaitAssertion(() =>
        {
            Assert.That(sight.IsBlind(brain), Is.True, "The ship's sight didn't come back.");
            Assert.That(sight.IsKeptFrom(brain, away), Is.False, "The core's camera shows nobody after it was wrenched down.");
            Assert.That(sight.IsKeptFrom(brain, beside), Is.True);
        });
        await pair.Client.WaitAssertion(() =>
        {
            var client = pair.Client.System<ClientSight>();
            Assert.That(client.Ship, Is.EqualTo(entMan.GetNetEntity(ship)), "The plan is of another ship than the core is on.");
            Assert.That(client.Machines.ContainsKey(entMan.GetNetEntity(otherShip ? theirDoor : door)), Is.True, "The machines didn't come back.");
            Assert.That(client.Shapes, Has.Count.EqualTo(1), "The door shows nobody after the core was wrenched down.");
        });

        await Finish(pair);
    }

    /// <summary>
    /// An AI without power is sent nobody, not even who stands beside its core, and reaches nothing, wrenched down or loose. With power
    /// it has its ship's sight again.
    /// </summary>
    [Test]
    public async Task AsleepAiIsSentNobodyTest([Values] bool loose)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var sight = entMan.System<WGAiSightSystem>();
        var cells = entMan.System<WGAiCoreCellSystem>();
        var transforms = entMan.System<SharedTransformSystem>();
        await StartPvs(pair);
        var brain = await WakeAi(pair, map);

        EntityUid core = default, person = default;
        await server.WaitPost(() =>
        {
            core = entMan.GetComponent<TransformComponent>(brain).ParentUid;
            person = entMan.SpawnAttachedTo("MobHuman", At(map, 2.5f));
        });
        await MoveView(pair, At(map, 3.5f));
        await pair.RunSeconds(2f);
        await pair.Client.WaitAssertion(() => Assert.That(HasEntity(pair, person), Is.True, "Precondition: the core shows them."));

        await server.WaitPost(() =>
        {
            entMan.DeleteEntity(cells.CellOf(core)!.Value);
            if (loose)
                transforms.Unanchor(core);
        });
        await pair.RunSeconds(4f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGAiAsleepComponent>(brain), Is.True, "Precondition: the AI sleeps.");
            Assert.That(sight.IsKeptFrom(brain, person), Is.True, "An AI that sleeps is sent who stands beside its core.");
            Assert.That(entMan.System<SharedInteractionSystem>().InRangeAndAccessible(brain, person), Is.False, "An AI that sleeps can examine somebody.");
        });
        await pair.Client.WaitAssertion(() =>
        {
            Assert.That(HasEntity(pair, person), Is.False);
            Assert.That(pair.Client.System<ClientSight>().Machines, Is.Empty, "The plan of the ship is kept for an AI that sleeps.");
        });

        await server.WaitPost(() =>
        {
            if (loose)
                transforms.AnchorEntity((core, entMan.GetComponent<TransformComponent>(core)));

            var containers = entMan.System<SharedContainerSystem>();
            var cell = entMan.SpawnAttachedTo("PowerCellHyper", At(map, 1.5f));
            Assert.That(containers.Insert(cell, containers.GetContainer(core, WGAiCoreCellComponent.Slot)), Is.True);
        });
        await pair.RunSeconds(4f);
        await server.WaitAssertion(() => Assert.That(sight.IsBlind(brain), Is.True, "The ship's sight didn't come back with the power."));
        await pair.Client.WaitAssertion(() =>
        {
            Assert.That(HasEntity(pair, person), Is.True, "The AI woke and isn't sent who stands before its core.");
            Assert.That(pair.Client.System<ClientSight>().Machines, Is.Not.Empty);
        });

        await Finish(pair);
    }

    /// <summary>
    /// The machine or camera an AI looks through can be deleted or leave the ship between two looks, and the ship itself can go.
    /// The glow goes out or moves on, and nothing throws.
    /// </summary>
    [Test]
    public async Task GlowOutlivesWhatItIsOnTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var transforms = entMan.System<SharedTransformSystem>();

        // Each stands farther than a glow reaches from the next, and all are there as the AI wakes.
        EntityUid apc = default, camera = default, console = default;
        await server.WaitPost(() =>
        {
            Floor(entMan, map, 60);
            apc = entMan.SpawnAttachedTo("APCBasic", At(map, 30.5f));
            entMan.System<BatterySystem>().SetCharge(apc, 1000f);
            camera = entMan.SpawnAttachedTo("SurveillanceCameraGeneral", At(map, 40.5f));
            entMan.System<PowerReceiverSystem>().SetNeedsPower(camera, false);
            console = entMan.SpawnAttachedTo(Console, At(map, 50.5f));
            entMan.System<PowerReceiverSystem>().SetNeedsPower(console, false);
        });
        var brain = await WakeAi(pair, map, 60);
        await pair.RunSeconds(3f);

        EntityUid door = default;
        await server.WaitPost(() =>
        {
            var doors = entMan.EntityQueryEnumerator<Content.Shared.Doors.Components.DoorComponent, TransformComponent>();
            while (doors.MoveNext(out var uid, out _, out var xform))
            {
                if (xform.GridUid == map.Grid.Owner)
                    door = uid;
            }
        });

        foreach (var (eye, x) in new[] { (door, 21.5f), (apc, 30.5f), (camera, 40.5f) })
        {
            await MoveView(pair, At(map, x));
            await server.WaitAssertion(() => Assert.That(Glows(x), Is.True, $"Precondition: {entMan.ToPrettyString(eye)} glows."));
            await server.WaitPost(() => entMan.DeleteEntity(eye));
            await pair.RunTicksSync(40);
            await server.WaitAssertion(() => Assert.That(Glows(x), Is.False, $"Something deleted at {x} still glows."));
        }

        // Pulled off the ship, which no deletion tells of.
        await MoveView(pair, At(map, 50.5f));
        await server.WaitAssertion(() => Assert.That(Glows(50.5f), Is.True, "Precondition: the console glows."));
        await server.WaitPost(() =>
        {
            transforms.Unanchor(console);
            transforms.SetCoordinates(console, new EntityCoordinates(map.MapUid, new Vector2(0f, 60f)));
        });
        await pair.RunTicksSync(40);
        await server.WaitAssertion(() => Assert.That(Glows(50.5f), Is.False, "A console off the ship still glows on it."));

        // The core's own camera, and then the whole ship under it.
        await MoveView(pair, At(map, 0.5f));
        await server.WaitAssertion(() => Assert.That(Glows(0.5f), Is.True, "Precondition: the core glows."));
        await server.WaitPost(() => entMan.DeleteEntity(map.Grid.Owner));
        await pair.RunTicksSync(60);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityExists(brain), Is.False, "Precondition: the AI went with its ship.");
            Assert.That(entMan.System<WGAiSightSystem>().Reporting(map.Grid.Owner), Is.Empty);
        });

        await Finish(pair);
        return;

        bool Glows(float x)
        {
            var glows = entMan.EntityQueryEnumerator<PointLightComponent, MetaDataComponent, TransformComponent>();
            while (glows.MoveNext(out _, out var meta, out var xform))
            {
                if (meta.EntityPrototype?.ID == "WGAiTell"
                    && xform.ParentUid == map.Grid.Owner
                    && MathF.Abs(xform.LocalPosition.X - x) < 1f)
                    return true;
            }

            return false;
        }
    }

    /// <summary>A hologram sees people as soon as it stands.</summary>
    [Test]
    public async Task HologramSeesAtOnceTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var brain = await WakeAi(pair, map, 60);
        await MoveView(pair, At(map, 30.5f));

        EntityUid person = default;
        await server.WaitPost(() => person = entMan.SpawnAttachedTo("MobHuman", At(map, 40.5f)));
        await pair.RunTicksSync(40);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<WGAiSightSystem>().IsUnseen(person), Is.True);
            Assert.That(entMan.System<SharedStationAiSystem>().TryGetCore(brain, out var core), Is.True);
            entMan.System<SharedStationAiSystem>().SwitchRemoteEntityMode(core, false);
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
            Assert.That(entMan.System<WGAiSightSystem>().IsUnseen(person), Is.False, "A new hologram doesn't see who stands before it."));
        await Finish(pair);
    }

    /// <summary>The client is told of machines on its own ship and in what state, and of none on another.</summary>
    [Test]
    public async Task ClientLearnsOfMachinesTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        await WakeAi(pair, map);

        EntityUid door = default;
        await server.WaitPost(() =>
        {
            var query = entMan.EntityQueryEnumerator<StationAiWhitelistComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out _, out var xform))
            {
                if (xform.GridUid == map.Grid.Owner && xform.LocalPosition.X > 20f)
                    door = uid;
            }
        });
        var net = entMan.GetNetEntity(door);

        await pair.Client.WaitAssertion(() =>
        {
            var machines = pair.Client.System<ClientSight>().Machines;
            Assert.That(machines.ContainsKey(net), Is.True, "The client wasn't told of a door on its ship.");
            Assert.That(machines[net].Kind, Is.EqualTo(WGAiMachineKind.Door));
            Assert.That(machines[net].State, Is.EqualTo(WGAiMachineState.Answers | WGAiMachineState.Works));
        });

        await server.WaitPost(() => entMan.System<SharedStationAiSystem>()
            .SetWhitelistEnabled((door, entMan.GetComponent<StationAiWhitelistComponent>(door)), false));
        await pair.RunTicksSync(60);
        await pair.Client.WaitAssertion(() =>
        {
            Assert.That(pair.Client.System<ClientSight>().Machines[net].State, Is.EqualTo(WGAiMachineState.None), "A door with its wire cut still tells how it is.");
            Assert.That(pair.Client.System<ClientSight>().Chunks, Is.Empty, "A door with its wire cut still watches.");
        });

        await Finish(pair);
    }

    /// <summary>The small side of a door marked private is quiet, and a room too large can't be made so.</summary>
    [Test]
    public async Task QuietRoomHoldsTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var sight = entMan.System<WGAiSightSystem>();
        await WakeAi(pair, map, 200);

        EntityUid door = default, person = default;
        await server.WaitPost(() =>
        {
            // A room of three tiles behind a second door.
            door = entMan.SpawnAttachedTo(Door, At(map, 196.5f));
            entMan.System<PowerReceiverSystem>().SetNeedsPower(door, false);
            person = entMan.SpawnAttachedTo("MobHuman", At(map, 197.5f));
        });
        await MoveView(pair, At(map, 190.5f));
        await pair.RunSeconds(12f);
        await pair.Client.WaitAssertion(() =>
            Assert.That(pair.Client.System<ClientSight>().Shapes, Has.Count.EqualTo(1), "Precondition: the door shows who is behind it."));

        await server.WaitAssertion(() => Assert.That(sight.SetPrivate(door, true), Is.True, "A door to a room of three tiles can't be private."));
        await pair.RunSeconds(2f);
        await server.WaitAssertion(() => Assert.That(sight.IsUnseen(person), Is.True, "The person in a quiet room is sent to the AI."));
        await pair.Client.WaitAssertion(() =>
        {
            Assert.That(pair.Client.System<ClientSight>().Shapes, Is.Empty, "A machine sees into a quiet room.");
            Assert.That(pair.Client.System<ClientSight>().Chunks.Values.Any(chunk => chunk.Quiet != 0), Is.True, "The plan doesn't show the quiet room.");
        });

        // In front of the same door they show again.
        await Move(pair, person, At(map, 195.5f));
        await pair.Client.WaitAssertion(() =>
            Assert.That(pair.Client.System<ClientSight>().Shapes, Has.Count.EqualTo(1), "A private door sees nothing on its outer side."));

        await server.WaitPost(() => server.CfgMan.SetCVar(AiSightCVars.Quiet, false));
        await Move(pair, person, At(map, 197.5f));
        await pair.RunSeconds(2f);
        await pair.Client.WaitAssertion(() =>
            Assert.That(pair.Client.System<ClientSight>().Shapes, Has.Count.EqualTo(1), "The switch is off and the room is still quiet."));
        await server.WaitPost(() => server.CfgMan.SetCVar(AiSightCVars.Quiet, true));
        await Finish(pair);
    }

    /// <summary>One eye near the view glows, and none with the switch off.</summary>
    [Test]
    public async Task TellTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        await WakeAi(pair, map);

        float[] Glows() => entMan.EntityQuery<MetaDataComponent, TransformComponent>()
            .Where(entry => entry.Item1.EntityPrototype?.ID == "WGAiTell")
            .Select(entry => entry.Item2.LocalPosition.X)
            .ToArray();

        await MoveView(pair, At(map, 0.5f));
        await server.WaitAssertion(() => Assert.That(Glows(), Is.EqualTo(new[] { 0.5f }).Within(0.5f), "The core doesn't glow while the AI looks round it."));
        await MoveView(pair, At(map, 19.5f));
        await server.WaitAssertion(() => Assert.That(Glows(), Is.EqualTo(new[] { 21.5f }).Within(0.5f), "The glow didn't follow the AI's view."));
        await MoveView(pair, At(map, 33.5f));
        await server.WaitAssertion(() => Assert.That(Glows(), Is.Empty, "Something glows where nothing sees."));

        await MoveView(pair, At(map, 19.5f));
        await server.WaitPost(() => server.CfgMan.SetCVar(AiSightCVars.Tell, false));
        await pair.RunTicksSync(40);
        await server.WaitAssertion(() => Assert.That(Glows(), Is.Empty, "The switch is off and an eye glows."));
        await server.WaitPost(() => server.CfgMan.SetCVar(AiSightCVars.Tell, true));
        await Finish(pair);
    }

    /// <summary>The kept map of a ship agrees with what clicks are checked against, walls included.</summary>
    [Test]
    public async Task CasterAgreesWithCamerasTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entMan = pair.Server.EntMan;
        var map = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            var grid = map.Grid.Owner;
            var maps = entMan.System<SharedMapSystem>();
            for (var x = -10; x <= 10; x++)
            {
                for (var y = -10; y <= 10; y++)
                    maps.SetTile(grid, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
            }

            var walls = new HashSet<Vector2i> { new(2, 0), new(2, 1), new(2, 2), new(1, 2), new(-3, -1), new(-3, -2), new(0, -4), new(5, 5), new(-1, 3) };
            foreach (var wall in walls)
                entMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(grid, new Vector2(wall.X + 0.5f, wall.Y + 0.5f)));
            WGAiTestHelpers.SpawnAi(entMan, At(map, 0.5f));

            var seen = new List<Vector2i>();
            new WGSightCaster().Cast(Vector2i.Zero, 7.5f, Vector2i.Zero, true, walls.Contains, seen);
            var known = seen.ToHashSet();
            var vision = entMan.System<StationAiVisionSystem>();
            Entity<BroadphaseComponent, MapGridComponent> ship = (grid, entMan.GetComponent<BroadphaseComponent>(grid), map.Grid.Comp);
            Assert.Multiple(() =>
            {
                for (var x = -10; x <= 10; x++)
                {
                    for (var y = -10; y <= 10; y++)
                    {
                        var tile = new Vector2i(x, y);
                        Assert.That(known.Contains(tile), Is.EqualTo(vision.IsAccessible(ship, tile)), $"They disagree about {tile}.");
                    }
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An AI, or a body at a helm, is given the plans of a ship that never had a map.</summary>
    [Test]
    public async Task ShipGetsItsPlansTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entMan = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        await pair.Server.WaitAssertion(() =>
        {
            entMan.RemoveComponent<Content.Shared.Pinpointer.NavMapComponent>(map.Grid.Owner);
            var body = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            entMan.AddComponent<StationAiOverlayComponent>(body);
            Assert.That(entMan.HasComponent<Content.Shared.Pinpointer.NavMapComponent>(map.Grid.Owner), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>An AI awake in its core on a long floor, with one airlock far from it at 21.5.</summary>
    private static async Task<EntityUid> WakeAi(TestPair pair, TestMapData map, int length = 40)
    {
        var entMan = pair.Server.EntMan;
        EntityUid brain = default;
        await pair.Server.WaitPost(() =>
        {
            Floor(entMan, map, length);
            var door = entMan.SpawnAttachedTo(Door, At(map, 21.5f));
            entMan.System<PowerReceiverSystem>().SetNeedsPower(door, false);
            brain = WGAiTestHelpers.SpawnAi(entMan, At(map, 0.5f));
            pair.Server.PlayerMan.SetAttachedEntity(pair.Player!, brain);
        });
        await pair.RunTicksSync(60);
        await MoveView(pair, At(map, 15.5f));
        return brain;
    }

    private static async Task MoveView(TestPair pair, EntityCoordinates to)
    {
        var entMan = pair.Server.EntMan;
        await pair.Server.WaitPost(() =>
        {
            Assert.That(entMan.System<SharedStationAiSystem>().TryGetCore(pair.Player!.AttachedEntity!.Value, out var core), Is.True);
            entMan.System<SharedTransformSystem>().SetCoordinates(core.Comp!.RemoteEntity!.Value, to);
        });
        await pair.RunTicksSync(20);
    }

    private static async Task Move(TestPair pair, EntityUid person, EntityCoordinates to)
    {
        await pair.Server.WaitPost(() => pair.Server.System<SharedTransformSystem>().SetCoordinates(person, to));
        await pair.RunTicksSync(40);
    }

    /// <summary>The pool runs without PVS, which sends every entity to every client whatever its layer.</summary>
    private static async Task StartPvs(TestPair pair)
    {
        await pair.Server.WaitPost(() => pair.Server.CfgMan.SetCVar(CVars.NetPVS, true));
        await pair.RunTicksSync(5);
    }

    private static async Task Finish(TestPair pair)
    {
        await pair.Server.WaitPost(() =>
        {
            pair.Server.PlayerMan.SetAttachedEntity(pair.Player!, null);
            pair.Server.CfgMan.SetCVar(CVars.NetPVS, false);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Whether the client holds an entity in sight.</summary>
    private static bool HasEntity(TestPair pair, EntityUid uid)
    {
        var client = pair.Client.EntMan;
        return client.TryGetEntity(pair.Server.EntMan.GetNetEntity(uid), out var known)
            && (client.GetComponent<MetaDataComponent>(known.Value).Flags & MetaDataFlags.Detached) == 0;
    }

    private static EntityCoordinates At(TestMapData map, float x) => new(map.Grid.Owner, new Vector2(x, 0.5f));

    private static void Floor(IEntityManager entMan, TestMapData map, int length)
    {
        for (var x = 0; x < length; x++)
        {
            entMan.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);
        }
    }
}
