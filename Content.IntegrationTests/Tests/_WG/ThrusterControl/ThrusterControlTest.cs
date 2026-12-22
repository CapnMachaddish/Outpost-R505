#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._WG.ThrusterControl;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._WG.ThrusterControl;
using Content.Shared.Access.Components;
using Content.Shared.DeviceLinking;
using Content.Shared.DeviceLinking.Events;
using Content.Shared.Shuttles.Components;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using static Content.IntegrationTests.Tests._WG.Planets.PlanetFixture;

namespace Content.IntegrationTests.Tests._WG.ThrusterControl;

/// <summary>Engines are switched by the pilot of their own ship's console, and by nothing else.</summary>
[TestFixture]
[TestOf(typeof(WGThrusterControlSystem))]
public sealed class ThrusterControlTest
{
    /// <summary>The pilot switches one engine, a bank or all of them; a bystander, a dead console and another ship's engine are refused.</summary>
    [Test]
    public async Task OnlyThePilotSwitchesAndOnlyTheirOwnShip()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var ship = await BuildHull(pair, map.MapId, new Vector2(100f, 0f));
        var other = await BuildHull(pair, map.MapId, new Vector2(200f, 0f));

        await server.WaitAssertion(() =>
        {
            var control = server.System<WGThrusterControlSystem>();
            var engines = Engines(em, ship);
            var foreign = Engines(em, other)[0];
            var console = Helm(em, ship);
            var pilot = Pilot(pair, ship, console);
            var bystander = em.SpawnAttachedTo(ViewerProto, new EntityCoordinates(ship, new Vector2(3.5f, 3.5f)));
            Assert.That(engines, Has.Length.EqualTo(5), "Precondition: four thrusters and a gyroscope.");

            var listed = control.GetEngines(console);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(listed.Select(engine => engine.Bank), Is.EquivalentTo(Enum.GetValues<WGEngineBank>()),
                    "The test hull has one engine for each bank.");
                Assert.That(listed.All(engine => engine.State == WGEngineState.Running), Is.True);
                Assert.That(listed.Select(engine => em.GetEntity(engine.Engine)), Is.EquivalentTo(engines));
            }

            Send(em, console, bystander, new WGEngineSwitchMessage(false));
            Assert.That(engines.All(On), Is.True, "Someone who isn't flying the ship switched its engines.");

            Send(em, console, pilot, new WGEngineSwitchMessage(false, engine: em.GetNetEntity(engines[0])));
            Assert.That(engines.Where(uid => !On(uid)), Is.EqualTo(new[] { engines[0] }), "One engine's switch must leave the rest alone.");
            Send(em, console, pilot, new WGEngineSwitchMessage(true, engine: em.GetNetEntity(engines[0])));

            Send(em, console, pilot, new WGEngineSwitchMessage(false, WGEngineBank.Forward));
            var forward = em.GetEntity(listed.Single(engine => engine.Bank == WGEngineBank.Forward).Engine);
            Assert.That(engines.Where(uid => !On(uid)), Is.EqualTo(new[] { forward }));
            Assert.That(em.GetComponent<ShuttleComponent>(ship).LinearThrust[(int) WGEngineBank.Forward], Is.Zero,
                "The forward bank must be the one that pushes the ship forward.");

            Send(em, console, pilot, new WGEngineSwitchMessage(false));
            Assert.That(engines.Any(On), Is.False);
            Assert.That(control.GetEngines(console).All(engine => engine.State == WGEngineState.Off), Is.True);
            Send(em, console, pilot, new WGEngineSwitchMessage(true));
            Assert.That(engines.All(uid => On(uid) && em.GetComponent<ThrusterComponent>(uid).IsOn), Is.True, "Every engine should run again.");

            Send(em, console, pilot, new WGEngineSwitchMessage(false, engine: em.GetNetEntity(foreign)));
            Assert.That(On(foreign), Is.True, "A console switched another ship's engine.");

            em.GetComponent<ApcPowerReceiverComponent>(console).Powered = false;
            Send(em, console, pilot, new WGEngineSwitchMessage(false));
            Assert.That(engines.All(On), Is.True, "A console with no power switched engines.");
            Assert.That(control.GetEngines(console), Is.Empty);

            // Messages in a flood, which only a modified client sends, stop counting.
            em.GetComponent<ApcPowerReceiverComponent>(console).Powered = true;
            var flips = 0;
            for (var i = 0; i < WGThrusterControlSystem.SwitchesPerWindow * 2; i++)
            {
                var before = On(engines[0]);
                Send(em, console, pilot, new WGEngineSwitchMessage(!before));
                if (On(engines[0]) != before)
                    flips++;
            }

            Assert.That(flips, Is.InRange(1, WGThrusterControlSystem.SwitchesPerWindow));

            bool On(EntityUid uid) => em.GetComponent<ThrusterComponent>(uid).Enabled;
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>No engine has a device port, so nothing can be linked to one, and a signal sent straight to it does nothing.</summary>
    [Test]
    public async Task NoEngineTakesADeviceSignal()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var factory = server.ResolveDependency<IComponentFactory>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var linkable = server.ProtoMan.EnumeratePrototypes<EntityPrototype>()
                .Where(proto => proto.TryComp<ThrusterComponent>(out _, factory) && proto.TryComp<DeviceLinkSinkComponent>(out _, factory))
                .Select(proto => proto.ID);
            Assert.That(linkable, Is.Empty, "These engines can be linked to a switch that would do nothing.");

            var engine = em.SpawnAttachedTo("Thruster", map.GridCoords);
            foreach (var port in new[] { "Off", "Toggle" })
            {
                var signal = new SignalReceivedEvent(port);
                em.EventBus.RaiseLocalEvent(engine, ref signal);
                Assert.That(em.GetComponent<ThrusterComponent>(engine).Enabled, Is.True, $"The {port} signal switched an engine.");
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A ship saved while engines had ports loads without its links to them, and taking its console apart logs no error,
    /// whether the save kept no link component on an engine, one without ports or one with them.
    /// </summary>
    [Test]
    public async Task AnOldSavesLinksToEnginesAreDropped()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var map = await pair.CreateTestMap();
        var file = new ResPath("/thruster control links test.yml");
        var target = MapId.Nullspace;
        EntityUid copy = default;

        await server.WaitAssertion(() =>
        {
            var loader = server.System<MapLoaderSystem>();
            var console = em.SpawnAttachedTo("ComputerShuttle", map.GridCoords);
            var links = em.GetComponent<DeviceLinkSourceComponent>(console).LinkedPorts;
            foreach (var ports in new[] { null, Array.Empty<string>(), new[] { "Toggle" } })
            {
                var engine = em.SpawnAttachedTo("Thruster", map.GridCoords);
                if (ports != null)
                {
                    var sink = em.EnsureComponent<DeviceLinkSinkComponent>(engine);
#pragma warning disable RA0002 // What a save from before the ports were removed holds.
                    foreach (var port in ports)
                        sink.Ports.Add(port);
#pragma warning restore RA0002
                }

                links[engine] = new() { ("device-button-1", "Toggle") };
            }

            Assert.That(loader.TrySaveGrid(map.Grid.Owner, file), Is.True);
            links.Clear();

            maps.CreateMap(out target);
            Assert.That(loader.TryLoadGrid(target, file, out var loaded), Is.True);
            Assert.That(Engines(em, loaded!.Value.Owner), Has.Length.EqualTo(3));
            copy = FindShuttleConsole(em, loaded.Value.Owner);
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<DeviceLinkSourceComponent>(copy).LinkedPorts, Is.Empty, "The console kept a link to an engine.");

            // The pair fails the test on any error logged here.
            em.DeleteEntity(copy);
        });
        await server.WaitRunTicks(2);
        await server.WaitPost(() => maps.DeleteMap(target));

        await pair.CleanReturnAsync();
    }

    /// <summary>A ship saved with an engine off loads with it off, and the engine asks for its real draw once switched on.</summary>
    [Test]
    public async Task AnEngineSavedOffLoadsOffAndDrawsItsRating()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var map = await pair.CreateTestMap();
        var file = new ResPath("/thruster control test.yml");

        await server.WaitAssertion(() =>
        {
            var thrusters = server.System<ThrusterSystem>();
            var loader = server.System<MapLoaderSystem>();
            var engine = em.SpawnAttachedTo("Thruster", map.GridCoords);
            var rated = em.GetComponent<ApcPowerReceiverComponent>(engine).Load;
            Assert.That(rated, Is.GreaterThan(1f), "Precondition: the engine draws power.");
            Assert.That(thrusters.WgSetThrusterEnabled(engine, false), Is.True);
            Assert.That(loader.TrySaveGrid(map.Grid.Owner, file), Is.True);

            maps.CreateMap(out var target);
            Assert.That(loader.TryLoadGrid(target, file, out var loaded), Is.True);
            var copy = Engines(em, loaded!.Value.Owner).Single();
            var thruster = em.GetComponent<ThrusterComponent>(copy);
            var receiver = em.GetComponent<ApcPowerReceiverComponent>(copy);
            Assert.That(thruster.Enabled, Is.False, "The engine came back switched on.");
            Assert.That(receiver.Load, Is.LessThanOrEqualTo(1f), "An engine that is off must not draw its full load.");

            Assert.That(thrusters.WgSetThrusterEnabled(copy, true), Is.True);
            Assert.That(receiver.Load, Is.EqualTo(rated).Within(0.01f), "The engine runs on less than its rated draw.");

            maps.DeleteMap(target);
        });

        await pair.CleanReturnAsync();
    }

    private static EntityUid[] Engines(IEntityManager em, EntityUid grid)
    {
        return Children(em, grid).Where(em.HasComponent<ThrusterComponent>).ToArray();
    }

    /// <summary>The ship's console, open to anyone.</summary>
    private static EntityUid Helm(IEntityManager em, EntityUid ship)
    {
        var console = FindShuttleConsole(em, ship);
        Assert.That(console, Is.Not.EqualTo(EntityUid.Invalid));
        em.RemoveComponent<AccessReaderComponent>(console);
        Assert.That(em.GetComponent<ApcPowerReceiverComponent>(console).Powered, Is.True, "Precondition: the console has power.");
        return console;
    }

    private static EntityUid Pilot(TestPair pair, EntityUid ship, EntityUid console)
    {
        var em = pair.Server.EntMan;
        var pilot = em.SpawnAttachedTo(ViewerProto, new EntityCoordinates(ship, new Vector2(2.5f, 3.5f)));
        em.EnsureComponent<PilotComponent>(pilot);
        pair.Server.System<ShuttleConsoleSystem>().AddPilot(console, pilot, em.GetComponent<ShuttleConsoleComponent>(console));
        return pilot;
    }

    private static void Send(IEntityManager em, EntityUid console, EntityUid actor, BoundUserInterfaceMessage message)
    {
        message.Actor = actor;
        message.Entity = em.GetNetEntity(console);
        message.UiKey = ShuttleConsoleUiKey.Key;
        em.EventBus.RaiseLocalEvent(console, (object) message, true);
    }
}
