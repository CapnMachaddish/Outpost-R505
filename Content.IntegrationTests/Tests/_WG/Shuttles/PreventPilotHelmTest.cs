#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.ShipPa;
using Content.Server._Mono.NPC.HTN;
using Content.Server._WG.Drydock;
using Content.Server._WG.RadarMenu;
using Content.Server.NPC.HTN;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._Mono.Shuttles;
using Content.Shared._WG.Planets;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Events;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using static Content.IntegrationTests.Tests._WG.Planets.PlanetFixture;

namespace Content.IntegrationTests.Tests._WG.Shuttles;

/// <summary>Report 2918: the helm of a ship nobody may pilot, such as the bus, neither undocks it nor flies it by autopilot.</summary>
[TestFixture]
[TestOf(typeof(DockingSystem))]
public sealed class PreventPilotHelmTest
{
    /// <summary>The bus' helm can't undock it, a drydock's can cast off visitors, and any other ship's undocks as before.</summary>
    [TestCase(false, false, false, true)]
    [TestCase(false, false, true, true)]
    [TestCase(true, false, false, false)]
    [TestCase(true, false, true, false)]
    [TestCase(true, true, false, true)]
    [TestCase(true, true, true, true)]
    public async Task HelmUndocksOnlyAShipItMayPilot(bool preventPilot, bool takesVisitors, bool undockAll, bool undocks)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var em = pair.Server.EntMan;
        var (bus, station) = await DockedDecks(pair);

        await pair.Server.WaitAssertion(() =>
        {
            if (preventPilot)
                em.EnsureComponent<PreventPilotComponent>(bus.Grid);
            if (takesVisitors)
                em.EnsureComponent<WGVisitorDocksComponent>(bus.Grid);

            RequestUndock(em, bus.Helm, bus.Dock, undockAll);
            Assert.That(em.GetComponent<DockingComponent>(bus.Dock).Docked, Is.Not.EqualTo(undocks));
            Assert.That(em.GetComponent<DockingComponent>(station.Dock).Docked, Is.Not.EqualTo(undocks));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The player at the bus' helm is told once why it stays docked, and nothing is said when a ship undocks.</summary>
    [Test]
    public async Task HelmSaysWhyItStaysDocked([Values] bool preventPilot, [Values] bool undockAll)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var (bus, _) = await DockedDecks(pair);
        var observer = pair.Client.System<ShipPaFeedbackObserver>();
        var reason = string.Empty;

        await server.WaitPost(() =>
        {
            reason = server.ResolveDependency<ILocalizationManager>().GetString("wg-undock-refuse-prevent-pilot");
            if (preventPilot)
                em.EnsureComponent<PreventPilotComponent>(bus.Grid);
        });

        observer.CursorPopups.Clear();
        await server.WaitAssertion(() =>
        {
            var user = SpawnUser(em, bus.Helm);
            server.PlayerMan.SetAttachedEntity(pair.Player!, user);
            RequestUndock(em, bus.Helm, bus.Dock, undockAll, user);
            Assert.That(em.GetComponent<DockingComponent>(bus.Dock).Docked, Is.EqualTo(preventPilot));
        });
        await pair.RunTicksSync(10);

        Assert.That(observer.CursorPopups.Count(popup => popup.Message == reason), Is.EqualTo(preventPilot ? 1 : 0));

        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, null));
        await pair.CleanReturnAsync();
    }

    /// <summary>A ship docked to one that can't be piloted can still leave from its own helm.</summary>
    [Test]
    public async Task ShipDockedToItCanLeave([Values] bool undockAll)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var em = pair.Server.EntMan;
        var (bus, visitor) = await DockedDecks(pair);

        await pair.Server.WaitAssertion(() =>
        {
            em.EnsureComponent<PreventPilotComponent>(bus.Grid);
            RequestUndock(em, visitor.Helm, visitor.Dock, undockAll);
            Assert.That(em.GetComponent<DockingComponent>(visitor.Dock).Docked, Is.False);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The map's autopilot and the radar menu's trips are refused at such a helm and taken at any other.</summary>
    [Test]
    public async Task HelmTakesAutopilotOnlyForAShipItMayPilot([Values] bool preventPilot)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitPost(() => em.DeleteEntity(map.Grid));
        var hull = await BuildHull(pair, map.MapId);
        var other = await BuildHull(pair, map.MapId, new Vector2(200f, 0f));

        await server.WaitAssertion(() =>
        {
            var console = FindShuttleConsole(em, hull);
            var helm = em.GetComponent<ShuttleConsoleComponent>(console);
            var htn = em.GetComponent<HTNComponent>(console);
            htn.Enabled = false;
            var pilot = em.SpawnAttachedTo(ViewerProto, new EntityCoordinates(hull, new Vector2(3.5f, 3.5f)));
            var autoDock = em.System<WGAutoDockSystem>();

            // A world 6 km off whose orbit reaches 2 km out.
            var orbitMap = em.System<SharedMapSystem>().CreateMap(out _);
            em.EnsureComponent<WGOrbitLayerComponent>(orbitMap).Range = 2000f;
            var planet = em.Spawn(null, new MapCoordinates(new Vector2(6000f, 0f), map.MapId));
            var sector = em.EnsureComponent<WGSectorPlanetComponent>(planet);
            sector.OrbitMap = em.GetNetEntity(orbitMap);

            if (preventPilot)
                em.EnsureComponent<PreventPilotComponent>(hull);

            em.EventBus.RaiseLocalEvent(console, new ShuttleConsoleAutopilotPositionMessage
            {
                Coordinates = new MapCoordinates(new Vector2(0f, 500f), map.MapId),
                Actor = pilot,
                UiKey = ShuttleConsoleUiKey.Key,
            });

            Assert.Multiple(() =>
            {
                Assert.That(htn.Blackboard.TryGetValue<EntityCoordinates>(helm.AutopilotTargetKey, out _, em), Is.Not.EqualTo(preventPilot),
                    "Autopilot from the map.");
                Assert.That(autoDock.TryKeepStation((console, helm), other, 100f, pilot), Is.Not.EqualTo(preventPilot), "Keep station.");
                Assert.That(autoDock.TryStart((console, helm), other, null, pilot), Is.Not.EqualTo(preventPilot), "Dock at.");
                Assert.That(autoDock.TryStartOrbit((console, helm), planet, true, pilot), Is.Not.EqualTo(preventPilot), "Autopilot into orbit.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Steering already set on a ship, as an autopilot or an NPC pilot does, moves it only while it may be piloted.</summary>
    [Test]
    public async Task SteeringMovesOnlyAShipThatMayBePiloted([Values] bool preventPilot)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitPost(() => em.DeleteEntity(map.Grid));
        var hull = await BuildHull(pair, map.MapId);

        await server.WaitAssertion(() =>
        {
            if (preventPilot)
                em.EnsureComponent<PreventPilotComponent>(hull);

            // Steered directly, so the planner doesn't end the trip for its own reasons.
            var console = FindShuttleConsole(em, hull);
            em.GetComponent<HTNComponent>(console).Enabled = false;
            var target = new EntityCoordinates(map.MapUid, new Vector2(2000f, 0f));
            Assert.That(server.System<ShipSteeringSystem>().Steer(console, target), Is.Not.Null);
        });

        await server.WaitRunTicks(pair.SecondsToTicks(3f));

        await server.WaitAssertion(() =>
        {
            var speed = em.GetComponent<PhysicsComponent>(hull).LinearVelocity.Length();
            Assert.That(speed, preventPilot ? Is.LessThan(0.01f) : Is.GreaterThan(1f));
        });

        await pair.CleanReturnAsync();
    }

    private static EntityUid SpawnUser(IEntityManager em, EntityUid helm)
    {
        return em.SpawnAttachedTo(null, new EntityCoordinates(em.GetComponent<TransformComponent>(helm).GridUid!.Value, new Vector2(1.5f, 0.5f)));
    }

    private static void RequestUndock(IEntityManager em, EntityUid helm, EntityUid dock, bool all, EntityUid? actor = null)
    {
        var user = actor ?? SpawnUser(em, helm);
        if (all)
        {
            em.EventBus.RaiseLocalEvent(helm, new UndockAllRequestMessage(new List<NetEntity> { em.GetNetEntity(dock) })
            {
                Actor = user,
                UiKey = ShuttleConsoleUiKey.Key,
            });
            return;
        }

        em.EventBus.RaiseLocalEvent(helm, new UndockRequestMessage
        {
            DockEntity = em.GetNetEntity(dock),
            Actor = user,
            UiKey = ShuttleConsoleUiKey.Key,
        });
    }

    /// <summary>Two three-tile decks, each with a port and a helm, docked to each other.</summary>
    private static async Task<(Deck First, Deck Second)> DockedDecks(TestPair pair)
    {
        var map = await pair.CreateTestMap();
        var em = pair.Server.EntMan;
        Deck first = default, second = default;

        await pair.Server.WaitPost(() =>
        {
            // 0.1 m apart, their ports facing each other across the gap.
            first = Build(new Vector2(500f, 500f), 0, 2, new Vector2(-1f, 0f));
            second = Build(new Vector2(500f - 3.1f, 500f), 2, 0, new Vector2(1f, 0f));
        });
        await pair.RunTicksSync(5);
        await pair.Server.WaitAssertion(() =>
        {
            var docking = em.System<DockingSystem>();
            Entity<DockingComponent> ours = (first.Dock, em.GetComponent<DockingComponent>(first.Dock));
            Entity<DockingComponent> theirs = (second.Dock, em.GetComponent<DockingComponent>(second.Dock));
            Assert.That(docking.CanDock(ours, theirs), Is.True, "Precondition: the ports line up.");
            docking.Dock(ours, theirs);
        });

        return (first, second);

        Deck Build(Vector2 at, int dockTile, int helmTile, Vector2 facing)
        {
            var maps = em.System<SharedMapSystem>();
            var xforms = em.System<SharedTransformSystem>();
            var grid = maps.CreateGridEntity(map.MapId);
            for (var x = 0; x < 3; x++)
                maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, 0), map.Tile.Tile);
            xforms.SetWorldPosition(grid.Owner, at);
            var dock = em.SpawnAttachedTo("AirlockShuttle", new EntityCoordinates(grid.Owner, new Vector2(dockTile + 0.5f, 0.5f)));
            xforms.SetLocalRotation(dock, facing.ToWorldAngle());
            var helm = em.SpawnAttachedTo("ComputerShuttle", new EntityCoordinates(grid.Owner, new Vector2(helmTile + 0.5f, 0.5f)));
            return new Deck(grid.Owner, dock, helm);
        }
    }

    private readonly record struct Deck(EntityUid Grid, EntityUid Dock, EntityUid Helm);
}
