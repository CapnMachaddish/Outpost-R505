#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.ShipAccess;
using Content.Server._WG.DockingTube;
using Content.Server._WG.Drydock;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Server._NF.Shipyard.Systems;
using Content.Server._WG.ShipAccess;
using Content.Shared._WG.ShipAccess;
using Content.Shared.Shuttles.BUIStates;
using Content.Shared._WG.DockingTube;
using Content.Shared._WG.Drydock;
using Content.Shared.Atmos;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._WG.DockingTube;

// Rough use of a docking tube: people in the way, jumps, cut hulls, spammed buttons and locked ships.
public sealed partial class WGDockingTubeTest
{
    /// <summary>Pushes one grid in every physics substep, as thrusters do.</summary>
    public sealed class WGTestThrustSystem : EntitySystem
    {
        public (EntityUid Grid, Vector2 Force)? Thrust;

        public override void Initialize()
        {
            base.Initialize();
            SubscribeLocalEvent<PhysicsUpdateBeforeSolveEvent>(OnSolve);
        }

        private void OnSolve(ref PhysicsUpdateBeforeSolveEvent args)
        {
            if (Thrust is not { } thrust || TerminatingOrDeleted(thrust.Grid))
                return;

            var physics = EntityManager.System<SharedPhysicsSystem>();
            physics.WakeBody(thrust.Grid);
            physics.ApplyForce(thrust.Grid, thrust.Force);
        }
    }

    /// <summary>Keeps the popups a client gets, only while a test asks it to.</summary>
    public sealed class WGTestTubePopupSystem : EntitySystem
    {
        public readonly List<(string Text, NetEntity? At)> Received = new();
        public bool Recording;

        public override void Initialize()
        {
            base.Initialize();
            if (!IoCManager.Resolve<INetManager>().IsClient)
                return;

            SubscribeNetworkEvent<PopupEntityEvent>(ev => Keep(ev.Message, ev.Uid));
            SubscribeNetworkEvent<PopupCoordinatesEvent>(ev => Keep(ev.Message, null));
        }

        private void Keep(string text, NetEntity? at)
        {
            if (Recording)
                Received.Add((text, at));
        }
    }

    internal sealed record Ship(Entity<MapGridComponent> Grid, Entity<WGDockingTubeComponent> Tube, Vector2i Out);

    /// <summary>A walled room full of air anywhere on a map, turned any way, with its housing in any wall.</summary>
    internal static async Task<Ship> MakeShip(TestPair pair, MapId map, Vector2 at, Angle turn, Direction side = Direction.South,
        int edge = Edge, bool air = true, string proto = "WGDockingTube")
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        Entity<MapGridComponent> grid = default;
        EntityUid tube = default;
        var outward = side.ToIntVec();
        var hatch = side switch
        {
            Direction.South => new Vector2i(3, 0),
            Direction.North => new Vector2i(3, edge),
            Direction.East => new Vector2i(edge, 3),
            _ => new Vector2i(0, 3),
        };

        await server.WaitPost(() =>
        {
            grid = maps.CreateGridEntity(map);
            var tiles = new List<(Vector2i, Tile)>();
            for (var x = 0; x <= edge; x++)
            {
                for (var y = 0; y <= edge; y++)
                    tiles.Add((new Vector2i(x, y), new Tile(1)));
            }

            maps.SetTiles(grid.Owner, grid.Comp, tiles);
            server.System<SharedTransformSystem>().SetWorldPositionRotation(grid, at, turn);
            foreach (var (index, _) in tiles)
            {
                if ((index.X == 0 || index.X == edge || index.Y == 0 || index.Y == edge) && index != hatch)
                    entMan.SpawnAttachedTo("WallSolid", At(grid, index));
            }

            tube = entMan.SpawnAttachedTo(proto, At(grid, hatch), rotation: side.ToAngle());
            Power(entMan, tube, true);
            entMan.EnsureComponent<GridAtmosphereComponent>(grid);
        });
        await server.WaitRunTicks(30);
        if (air)
        {
            await server.WaitPost(() =>
            {
                var atmos = server.System<AtmosphereSystem>();
                for (var x = 1; x < edge; x++)
                {
                    for (var y = 1; y < edge; y++)
                        atmos.GetTileMixture(grid.Owner, null, new Vector2i(x, y), true)!.AdjustMoles(Gas.Nitrogen, Atmospherics.MolesCellStandard);
                }
            });
        }

        await pair.RunSeconds(2);
        return new Ship(grid, (tube, entMan.GetComponent<WGDockingTubeComponent>(tube)), outward);
    }

    private static Vector2i Hatchway(RobustIntegrationTest.ServerIntegrationInstance server, Ship ship)
    {
        return server.System<SharedMapSystem>().TileIndicesFor(ship.Grid.Owner, ship.Grid.Comp,
            server.EntMan.GetComponent<TransformComponent>(ship.Tube).Coordinates);
    }

    /// <summary>A second full hull with an ordinary docking airlock lined up with a passage's end.</summary>
    private static (EntityUid Grid, EntityUid Dock) Hull(RobustIntegrationTest.ServerIntegrationInstance server, EntityUid beside, int size = 7, float skew = 0f)
    {
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var xforms = server.System<SharedTransformSystem>();
        var hull = maps.CreateGridEntity(entMan.GetComponent<TransformComponent>(beside).MapID);
        var tiles = new List<(Vector2i, Tile)>();
        for (var x = 0; x < size; x++)
        {
            for (var y = 0; y < size; y++)
                tiles.Add((new Vector2i(x, y), new Tile(1)));
        }

        maps.SetTiles(hull.Owner, hull.Comp, tiles);
        var mid = new Vector2i(size / 2, size - 1);
        var turn = Angle.FromDegrees(skew);
        // The passage of a ship made by MakeShip ends at (3, -4), so this airlock stands on (3, -5.1).
        xforms.SetWorldPositionRotation(hull.Owner, xforms.GetWorldPosition(beside) + new Vector2(3.5f, -4.6f) - turn.RotateVec((Vector2) mid + new Vector2(0.5f, 0.5f)), turn);
        var dock = entMan.SpawnAttachedTo("AirlockShuttle", At(hull.Owner, mid), rotation: Direction.North.ToAngle());
        return (hull.Owner, dock);
    }

    /// <summary>Turns a hull's dampers off, so it keeps the speed and spin it is given.</summary>
    internal static void Drift(RobustIntegrationTest.ServerIntegrationInstance server, EntityUid grid, Vector2 speed, float degrees = 0f)
    {
        server.EntMan.GetComponent<ShuttleComponent>(grid).DampingModifier = 0f;
        var physics = server.System<SharedPhysicsSystem>();
        physics.WakeBody(grid);
        physics.SetLinearVelocity(grid, speed);
        physics.SetAngularVelocity(grid, MathHelper.DegreesToRadians(degrees));
    }

    internal static void Power(IEntityManager entMan, EntityUid uid, bool on)
    {
        var power = entMan.GetComponent<ApcPowerReceiverComponent>(uid);
        power.NeedsPower = !on;
        power.Powered = on;
    }

    private static Entity<DockingComponent> Dock(IEntityManager entMan, EntityUid uid) => (uid, entMan.GetComponent<DockingComponent>(uid));

    internal static async Task Extend(TestPair pair, Ship ship)
    {
        await pair.Server.WaitAssertion(() => Assert.That(pair.Server.System<WGDockingTubeSystem>().TryExtend(ship.Tube), Is.True, "It won't extend."));
        for (var i = 0; i < 60 && ship.Tube.Comp.State != WGDockingTubeState.Out; i++)
            await pair.RunSeconds(0.5f);
        Assert.That(ship.Tube.Comp.State, Is.EqualTo(WGDockingTubeState.Out));
    }

    private static async Task Join(TestPair pair, Ship ship, EntityUid other)
    {
        await pair.Server.WaitAssertion(() =>
        {
            var docking = pair.Server.System<DockingSystem>();
            var ours = Dock(pair.Server.EntMan, ship.Tube.Comp.FittedPort!.Value);
            var theirs = Dock(pair.Server.EntMan, other);
            Assert.That(docking.CanDock(ours, theirs), Is.True, "The ports don't line up.");
            docking.Dock(ours, theirs);
        });
    }

    /// <summary>No passage floor or piece anywhere without a tube that owns it.</summary>
    internal static void AssertNoLeftovers(RobustIntegrationTest.ServerIntegrationInstance server)
    {
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var floor = server.ResolveDependency<ITileDefinitionManager>()["WGDockingTubeFloor"].TileId;
        var owned = new HashSet<(EntityUid, Vector2i)>();
        var parts = new HashSet<EntityUid>();
        var tubes = entMan.AllEntityQueryEnumerator<WGDockingTubeComponent, TransformComponent>();
        while (tubes.MoveNext(out _, out var comp, out var xform))
        {
            parts.UnionWith(comp.Sections);
            if (comp.FittedPort is { } port)
                parts.Add(port);
            if (xform.GridUid is not { } gridUid)
                continue;
            var tile = maps.TileIndicesFor(gridUid, entMan.GetComponent<MapGridComponent>(gridUid), xform.Coordinates);
            for (var i = 1; i <= comp.Sections.Count; i++)
                owned.Add((gridUid, tile + xform.LocalRotation.GetCardinalDir().ToIntVec() * i));
        }

        var grids = entMan.AllEntityQueryEnumerator<MapGridComponent>();
        while (grids.MoveNext(out var uid, out var grid))
        {
            foreach (var tile in maps.GetAllTiles(uid, grid).ToList())
            {
                if (tile.Tile.TypeId == floor)
                    Assert.That(owned, Does.Contain((uid, tile.GridIndices)), $"Stray passage floor at {tile.GridIndices} on {uid}.");
            }
        }

        var query = entMan.AllEntityQueryEnumerator<WGDockingTubePartComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            if (!entMan.IsQueuedForDeletion(uid))
                Assert.That(parts, Does.Contain(uid), $"Stray piece {entMan.ToPrettyString(uid)}.");
        }
    }

    /// <summary>A button held down, or a fast signal loop, must not work the passage faster than its own pace.</summary>
    [Test]
    public async Task SpammedButtonKeepsThePace()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var tubes = server.System<WGDockingTubeSystem>();
        var map = await pair.CreateTestMap();
        var ship = await MakeShip(pair, map.MapId, new Vector2(100, 100), Angle.Zero);
        var steps = 0;
        var last = 0;
        const int seconds = 10;
        for (var i = 0; i < seconds * 30; i++)
        {
            await server.WaitPost(() =>
            {
                if (ship.Tube.Comp.State == WGDockingTubeState.Stowed)
                    tubes.TryExtend(ship.Tube);
                else
                    tubes.TryRetract(ship.Tube);
            });
            await pair.RunTicksSync(1);
            steps += Math.Abs(ship.Tube.Comp.Sections.Count - last);
            last = ship.Tube.Comp.Sections.Count;
        }

        await server.WaitAssertion(() => AssertNoLeftovers(server));
        Assert.That(steps, Is.LessThanOrEqualTo(seconds + 2), "The passage moves faster than a tile a second.");
        await pair.CleanReturnAsync();
    }

    /// <summary>A second passage beside the first is no hull that someone built onto it.</summary>
    [Test]
    public async Task TwoSideBySideComeInOnTheirOwn()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var tubes = server.System<WGDockingTubeSystem>();
        var map = await pair.CreateTestMap();
        var ship = await MakeShip(pair, map.MapId, new Vector2(100, 100), Angle.Zero);
        Entity<WGDockingTubeComponent> second = default;
        await server.WaitPost(() =>
        {
            foreach (var wall in server.System<SharedMapSystem>().GetAnchoredEntities(ship.Grid.Owner, ship.Grid.Comp, new Vector2i(4, 0)).ToList())
                entMan.DeleteEntity(wall);
            var uid = entMan.SpawnAttachedTo("WGDockingTube", At(ship.Grid, new Vector2i(4, 0)));
            second = (uid, entMan.GetComponent<WGDockingTubeComponent>(uid));
            Power(entMan, uid, true);
        });
        await Extend(pair, ship);
        await Extend(pair, ship with { Tube = second });
        await server.WaitAssertion(() => Assert.That(tubes.TryRetract(ship.Tube), Is.True, "The first can't come in while the second is out beside it."));
        await pair.RunSeconds(8);
        await server.WaitAssertion(() =>
        {
            Assert.That(ship.Tube.Comp.State, Is.EqualTo(WGDockingTubeState.Stowed));
            Assert.That(second.Comp!.Sections, Has.Count.EqualTo(4));
            Assert.That(second.Comp.Torn, Is.False);
            AssertNoLeftovers(server);
            Assert.That(tubes.TryRetract(second), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Undocked before the passage has filled, with someone standing in the port's doorway.</summary>
    [Test]
    public async Task PortHeldOpenWhileFillingShutsLater()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var ship = await MakeShip(pair, map.MapId, new Vector2(100, 100), Angle.Zero, air: false);
        await server.WaitPost(() =>
        {
            // A ship with too little air for the passage keeps it filling for its full time.
            server.System<AtmosphereSystem>().GetTileMixture(ship.Grid.Owner, null, new Vector2i(3, 0), true)!.AdjustMoles(Gas.Nitrogen, 40);
            server.System<WGDockingTubeSystem>().TryExtend(ship.Tube);
        });
        for (var i = 0; i < 300 && ship.Tube.Comp.State != WGDockingTubeState.Filling; i++)
            await pair.RunTicksSync(1);
        Assert.That(ship.Tube.Comp.State, Is.EqualTo(WGDockingTubeState.Filling));
        (EntityUid Grid, EntityUid Dock) deck = default;
        EntityUid person = default;
        await server.WaitPost(() => deck = Deck(server, ship.Grid, new Vector2(3f, -5.1f)));
        await Join(pair, ship, deck.Dock);
        await pair.RunTicksSync(30);
        await server.WaitPost(() =>
        {
            person = entMan.SpawnAttachedTo("MobHuman", At(ship.Grid, new Vector2i(3, -4)));
            server.System<DockingSystem>().Undock(Dock(entMan, deck.Dock));
        });
        for (var i = 0; i < 60 && ship.Tube.Comp.State != WGDockingTubeState.Out; i++)
            await pair.RunSeconds(0.5f);
        await pair.RunSeconds(1);
        var port = ship.Tube.Comp.FittedPort!.Value;
        await server.WaitPost(() =>
        {
            entMan.DeleteEntity(person);
        });
        await pair.RunSeconds(5);
        await server.WaitAssertion(() => Assert.That(entMan.GetComponent<DoorComponent>(port).State, Is.EqualTo(DoorState.Closed), "The port stays open to space."));
        await pair.CleanReturnAsync();
    }

    /// <summary>An outage holds it before its first tile, and the ship jumps: it must not go out in hyperspace.</summary>
    [Test]
    public async Task AnOutageThenAJumpKeepsItIn()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var target = await pair.CreateTestMap();
        var ship = await MakeShip(pair, map.MapId, new Vector2(100, 100), Angle.Zero);
        await server.WaitPost(() =>
        {
            server.System<WGDockingTubeSystem>().TryExtend(ship.Tube);
            Power(entMan, ship.Tube, false);
            var shuttles = server.System<ShuttleSystem>();
            shuttles.TryAddFTLDestination(target.MapId, true, out _);
            shuttles.FTLToCoordinates(ship.Grid, entMan.GetComponent<ShuttleComponent>(ship.Grid), new EntityCoordinates(target.MapUid, new Vector2(300, 300)), Angle.Zero, 1f, 12f);
        });
        await pair.RunSeconds(3);
        await server.WaitPost(() => Power(entMan, ship.Tube, true));
        await pair.RunSeconds(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<FTLComponent>(ship.Grid).State, Is.EqualTo(FTLState.Travelling), "Precondition: it is in the jump.");
            Assert.That(ship.Tube.Comp.Sections, Is.Empty, "It goes out in hyperspace.");
            Assert.That(ship.Tube.Comp.State, Is.EqualTo(WGDockingTubeState.Stowed));
        });
        await pair.RunSeconds(10);
        await pair.CleanReturnAsync();
    }

    /// <summary>Either ship jumps with the other locked to it. Only that one goes, whoever was in the passage stays, and it can go out again while the drive cools down.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task AJumpTearsItAndLeavesTheOtherShip(bool other)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var target = await pair.CreateTestMap();
        var ship = await MakeShip(pair, map.MapId, new Vector2(100, 100), Angle.Zero);
        await Extend(pair, ship);
        (EntityUid Grid, EntityUid Dock) deck = default;
        EntityUid person = default;
        await server.WaitPost(() => deck = Deck(server, ship.Grid, new Vector2(3f, -5.1f)));
        await Join(pair, ship, deck.Dock);
        var jumper = other ? deck.Grid : ship.Grid.Owner;
        var stays = other ? ship.Grid.Owner : deck.Grid;
        await server.WaitPost(() =>
        {
            person = entMan.SpawnAttachedTo("MobHuman", At(ship.Grid, new Vector2i(3, -2)));
            server.System<ShuttleConsoleSystem>().ToggleFTLLock(jumper, new List<NetEntity> { entMan.GetNetEntity(stays) }, true);
            var shuttles = server.System<ShuttleSystem>();
            shuttles.TryAddFTLDestination(target.MapId, true, out _);
            shuttles.FTLToCoordinates(jumper, entMan.GetComponent<ShuttleComponent>(jumper), new EntityCoordinates(target.MapUid, new Vector2(300, 300)), Angle.Zero, 3f, 6f);
        });
        await pair.RunSeconds(6);
        await server.WaitAssertion(() =>
        {
            Assert.That(ship.Tube.Comp.Torn, Is.True, "The jump didn't tear it.");
            Assert.That(entMan.HasComponent<FTLComponent>(stays), Is.False, "The ship left behind is in a jump.");
            Assert.That(entMan.GetComponent<TransformComponent>(stays).MapID, Is.EqualTo(map.MapId));
            Assert.That(entMan.GetComponent<TransformComponent>(person).MapID, Is.EqualTo(map.MapId), "The person in it was carried along.");
            Assert.That(entMan.GetComponent<TransformComponent>(person).GridUid, Is.Null);
            AssertNoLeftovers(server);
        });
        if (other)
        {
            await pair.CleanReturnAsync();
            return;
        }

        await pair.RunSeconds(10);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<FTLComponent>(jumper), Is.True, "Precondition: the drive is still cooling down.");
            ship.Tube.Comp.Torn = false;
            Assert.That(server.System<WGDockingTubeSystem>().TryExtend(ship.Tube), Is.True, "It takes the drive cooling down for a jump.");
        });
        await pair.RunSeconds(3);
        await pair.CleanReturnAsync();
    }

    /// <summary>A locked ship's hatch opens to its owner and not to a stranger in the passage, as its airlocks do.</summary>
    [Test]
    public async Task ALockedShipKeepsBoardersOut()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var ship = await MakeShip(pair, map.MapId, new Vector2(100, 100), Angle.Zero);
        EntityUid airlock = default;
        await server.WaitPost(() =>
        {
            airlock = entMan.SpawnAttachedTo("AirlockShuttle", At(ship.Grid, new Vector2i(3, 5)));
            var access = new Entity<WGShipAccessComponent>(ship.Grid, entMan.EnsureComponent<WGShipAccessComponent>(ship.Grid));
            entMan.System<WGShipAccessServerSystem>().SetLocked(access, true);
        });
        await Extend(pair, ship);
        await server.WaitAssertion(() =>
        {
            var stranger = entMan.SpawnAttachedTo("MobHuman", At(ship.Grid, new Vector2i(3, -1)));
            var doors = server.System<SharedDoorSystem>();
            Assert.That(doors.HasAccess(airlock, stranger), Is.False, "Precondition: the ship is locked.");
            Assert.That(doors.CanOpen(ship.Tube, user: stranger), Is.False, "Anyone in the passage opens a locked ship's hatch.");

            var (owner, card) = ShipAccessTest.SpawnPersonWithCard(entMan, entMan.System<SharedHandsSystem>(), map, "Ada Vance", 1);
            ShipAccessTest.GiveDeed(entMan, card, ship.Grid);
            entMan.System<WGShipAccessServerSystem>().SetLocked((ship.Grid, entMan.GetComponent<WGShipAccessComponent>(ship.Grid)), false);
            entMan.System<WGShipAccessServerSystem>().SetLocked((ship.Grid, entMan.GetComponent<WGShipAccessComponent>(ship.Grid)), true);
            Assert.That(doors.HasAccess(airlock, owner), Is.True, "Precondition: the owner opens the ship's airlock.");
            Assert.That(doors.CanOpen(ship.Tube, user: owner), Is.True, "The hatch shuts out the owner too.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A passage filled past one atmosphere and taken in again and again doesn't make a gas tank of the housing.</summary>
    [Test]
    public async Task TheHousingIsNoGasTank()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var ship = await MakeShip(pair, map.MapId, new Vector2(100, 100), Angle.Zero);
        for (var cycle = 0; cycle < 2; cycle++)
        {
            await Extend(pair, ship);
            await server.WaitAssertion(() =>
            {
                for (var i = 1; i <= 4; i++)
                    server.System<AtmosphereSystem>().GetTileMixture(ship.Grid.Owner, null, new Vector2i(3, -i), true)!.AdjustMoles(Gas.Plasma, 1000);
                Assert.That(server.System<WGDockingTubeSystem>().TryRetract(ship.Tube), Is.True);
            });
            await pair.RunSeconds(8);
        }

        var comp = ship.Tube.Comp;
        Assert.That(comp.Reserve.TotalMoles, Is.GreaterThan(0f));
        Assert.That(comp.Reserve.Pressure, Is.LessThan(comp.FillPressure * comp.Reach * 1.01f));
        await pair.CleanReturnAsync();
    }

    /// <summary>Saved docked and with a crate in its open hatch, the copy shuts its hatch once the crate is gone.</summary>
    [Test]
    public async Task SavedWithACrateInTheHatchShutsLater()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var shipyard = server.System<ShipyardSystem>();
        var map = await pair.CreateTestMap();
        var ship = await MakeShip(pair, map.MapId, new Vector2(100, 100), Angle.Zero);
        await Extend(pair, ship);
        (EntityUid Grid, EntityUid Dock) deck = default;
        await server.WaitPost(() => deck = Deck(server, ship.Grid, new Vector2(3f, -5.1f)));
        await Join(pair, ship, deck.Dock);
        await server.WaitAssertion(() => Assert.That(server.System<SharedDoorSystem>().TryOpen(ship.Tube), Is.True));
        await pair.RunSeconds(3);
        EntityUid copy = default;
        await server.WaitAssertion(() =>
        {
            entMan.SpawnAttachedTo("CrateGenericSteel", At(ship.Grid, Hatch));
            Assert.That(shipyard.TrySaveShip(ship.Grid, out var data), Is.True);
            Assert.That(shipyard.TryAddSavedShip(data!, out var loaded), Is.True);
            copy = loaded!.Value;
            server.System<SharedMapSystem>().SetPaused(entMan.GetComponent<TransformComponent>(copy).MapID, false);
        });
        await pair.RunSeconds(4);
        EntityUid tube = default;
        await server.WaitAssertion(() =>
        {
            var crates = new List<EntityUid>();
            var children = entMan.GetComponent<TransformComponent>(copy).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                if (entMan.HasComponent<WGDockingTubeComponent>(child))
                    tube = child;
                else if (entMan.GetComponent<MetaDataComponent>(child).EntityPrototype?.ID == "CrateGenericSteel")
                    crates.Add(child);
            }

            Assert.That(entMan.GetComponent<DoorComponent>(tube).State, Is.EqualTo(DoorState.Open), "Precondition: the crate holds it open.");
            crates.ForEach(crate => entMan.DeleteEntity(crate));
        });
        await pair.RunSeconds(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<DoorComponent>(tube).State, Is.EqualTo(DoorState.Closed), "The copy's hatch stands open to space.");
            AssertNoLeftovers(server);
            entMan.DeleteEntity(copy);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The port shows on a docking screen that was already open when the passage went out.</summary>
    [Test]
    public async Task AnOpenDockingScreenShowsThePort()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var ship = await MakeShip(pair, map.MapId, new Vector2(100, 100), Angle.Zero);
        EntityUid helm = default;
        await server.WaitPost(() =>
        {
            helm = entMan.SpawnAttachedTo("ComputerShuttle", At(ship.Grid, new Vector2i(3, 4)));
            var pilot = entMan.SpawnAttachedTo("MobHuman", At(ship.Grid, new Vector2i(3, 3)));
            server.System<SharedUserInterfaceSystem>().OpenUi(helm, ShuttleConsoleUiKey.Key, pilot);
            server.System<ShuttleConsoleSystem>().RefreshShuttleConsoles();
        });
        await Extend(pair, ship);
        await pair.RunSeconds(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(Shown(), Is.True, "The port isn't on a docking screen that was open.");
            Assert.That(server.System<WGDockingTubeSystem>().TryRetract(ship.Tube), Is.True);
        });
        await pair.RunSeconds(8);
        await server.WaitAssertion(() => Assert.That(Shown(), Is.False, "The port is still on the screen after it came in."));
        await pair.CleanReturnAsync();

        bool Shown()
        {
            return server.System<SharedUserInterfaceSystem>().TryGetUiState<ShuttleBoundUserInterfaceState>(helm, ShuttleConsoleUiKey.Key, out var state)
                   && state.DockState.Docks.Values.Any(ports => ports.Any(port => port.LabelName == Loc.GetString("wg-docking-tube-port-label")));
        }
    }

    /// <summary>Large hulls docked askew take a minute to press flush, and drifting along must not tear them apart meanwhile.</summary>
    [Test]
    public async Task LargeHullsDockedAskewDriftWithoutTearing()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var ship = await MakeShip(pair, map.MapId, new Vector2(100, 100), Angle.Zero, edge: 24, air: false);
        await Extend(pair, ship);
        (EntityUid Grid, EntityUid Dock) other = default;
        await server.WaitPost(() => other = Hull(server, ship.Grid, 25, 12f));
        await Join(pair, ship, other.Dock);
        await server.WaitPost(() =>
        {
            Drift(server, ship.Grid, new Vector2(5, 0));
            Drift(server, other.Grid, new Vector2(5, 0));
        });
        await pair.RunSeconds(45);
        Assert.That(ship.Tube.Comp.Torn, Is.False, "It tore with nobody at the helm.");
        await pair.CleanReturnAsync();
    }

    /// <summary>Whichever way the housing faces on a ship that lies askew, the port is at the far end and an open hatch leaks nothing.</summary>
    [Test]
    public async Task EverySideOfATurnedShipHoldsAir()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var n = 0;
        foreach (var side in new[] { Direction.South, Direction.East, Direction.North, Direction.West })
        {
            var ship = await MakeShip(pair, map.MapId, new Vector2(60 * ++n, 60), Angle.FromDegrees(37), side);
            var air = 0f;
            await server.WaitPost(() => air = Air(server, ship.Grid, ship.Tube));
            await Extend(pair, ship);
            var hatch = Vector2i.Zero;
            await server.WaitAssertion(() =>
            {
                hatch = Hatchway(server, ship);
                Assert.That(ship.Tube.Comp.Sections, Has.Count.EqualTo(4), $"{side}");
                var port = server.EntMan.GetComponent<TransformComponent>(ship.Tube.Comp.FittedPort!.Value);
                Assert.That((port.LocalPosition - (Vector2) (hatch + ship.Out * 4) - new Vector2(0.5f, 0.5f)).Length(), Is.LessThan(0.01f), $"{side}: port is off");
                Assert.That(server.System<SharedDoorSystem>().TryOpen(ship.Tube), Is.True);
            });
            await pair.RunSeconds(15);
            await server.WaitAssertion(() =>
            {
                var now = Air(server, ship.Grid, ship.Tube);
                Assert.That(now, Is.EqualTo(air).Within(1).Percent, $"{side}: it leaks");
                AssertNoLeftovers(server);
            });
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Two small shuttles at 300 N, about what the weakest direction of a shuttle makes: a nudge holds, flying off tears it.
    /// </summary>
    [TestCase(0.6f, false)]
    [TestCase(5f, true)]
    public async Task NudgingHoldsAndFlyingOffTearsIt(float seconds, bool tears)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var ship = await MakeShip(pair, map.MapId, new Vector2(100, 100), Angle.Zero, air: false);
        await Extend(pair, ship);
        (EntityUid Grid, EntityUid Dock) other = default;
        await server.WaitPost(() => other = Hull(server, ship.Grid));
        await Join(pair, ship, other.Dock);
        await pair.RunSeconds(8);
        await server.WaitPost(() => server.System<WGTestThrustSystem>().Thrust = (ship.Grid, new Vector2(0, 300f)));
        await pair.RunSeconds(seconds);
        await server.WaitPost(() => server.System<WGTestThrustSystem>().Thrust = null);
        await pair.RunSeconds(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(ship.Tube.Comp.Torn, Is.EqualTo(tears));
            AssertNoLeftovers(server);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A hull is cut in two behind the hatch or behind the other ship's airlock, while docked.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task AHullSplitsWhileDocked(bool other)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var map = await pair.CreateTestMap();
        var ship = await MakeShip(pair, map.MapId, new Vector2(100, 100), Angle.Zero);
        await Extend(pair, ship);
        (EntityUid Grid, EntityUid Dock) deck = default;
        await server.WaitPost(() => deck = Hull(server, ship.Grid));
        await Join(pair, ship, deck.Dock);
        await pair.RunSeconds(7);
        await server.WaitPost(() =>
        {
            if (other)
            {
                var gap = new List<(Vector2i, Tile)>();
                for (var x = 0; x < 7; x++)
                    gap.Add((new Vector2i(x, 4), Tile.Empty));
                maps.SetTiles(deck.Grid, entMan.GetComponent<MapGridComponent>(deck.Grid), gap);
                return;
            }

            var cut = new List<(Vector2i, Tile)>();
            for (var x = 0; x <= Edge; x++)
                cut.Add((new Vector2i(x, 1), Tile.Empty));
            maps.SetTiles(ship.Grid.Owner, ship.Grid.Comp, cut);
        });
        await pair.RunSeconds(1);
        await server.WaitAssertion(() =>
        {
            AssertNoLeftovers(server);
            Assert.That(ship.Tube.Comp.Torn, Is.False);
            Assert.That(entMan.GetComponent<DockingComponent>(deck.Dock).Docked, Is.True);
            if (entMan.GetComponent<DockingComponent>(deck.Dock) is { DockedWith: { } with, DockJoint: { } joint })
            {
                var ends = new[] { joint.BodyAUid, joint.BodyBUid };
                Assert.That(ends, Does.Contain(entMan.GetComponent<TransformComponent>(with).GridUid!.Value), "The dock holds the wrong half.");
                Assert.That(ends, Does.Contain(entMan.GetComponent<TransformComponent>(deck.Dock).GridUid!.Value), "The dock holds the wrong half.");
            }
        });
        await pair.RunSeconds(10);
        await server.WaitAssertion(() =>
        {
            AssertNoLeftovers(server);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Everything a crew might leave in it: it never comes in on any of them, and all of them survive a tear.</summary>
    [Test]
    public async Task NothingInsideIsCrushedOrLost()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var tubes = server.System<WGDockingTubeSystem>();
        var map = await pair.CreateTestMap();
        var ship = await MakeShip(pair, map.MapId, new Vector2(100, 100), Angle.Zero);
        await Extend(pair, ship);
        var things = new List<EntityUid>();
        await server.WaitAssertion(() =>
        {
            foreach (var id in new[] { "MobHuman", "MobMouse", "CrateGenericSteel", "LockerSteel", "MechRipley", "ChairOfficeLight", "Table", "WallSolid", "CableApcExtension", "Crowbar" })
            {
                var uid = entMan.SpawnAttachedTo(id, At(ship.Grid, new Vector2i(3, -3)));
                Assert.That(tubes.TryRetract(ship.Tube), Is.False, id);
                entMan.DeleteEntity(uid);
            }

            var corpse = entMan.SpawnAttachedTo("MobHuman", At(ship.Grid, new Vector2i(3, -2)));
            server.System<MobStateSystem>().ChangeMobState(corpse, MobState.Dead);
            Assert.That(tubes.TryRetract(ship.Tube), Is.False, "corpse");
            things.Add(corpse);
            foreach (var (id, y) in new[] { ("MobHuman", -1), ("CrateGenericSteel", -2), ("MechRipley", -3), ("Crowbar", -4), ("LockerSteel", -3), ("ChairOfficeLight", -4) })
                things.Add(entMan.SpawnAttachedTo(id, At(ship.Grid, new Vector2i(3, y))));
            entMan.SpawnAttachedTo("WallSolid", At(ship.Grid, new Vector2i(3, -2)));
            entMan.DeleteEntity(ship.Tube.Comp.Sections[2]);
        });
        await pair.RunSeconds(8);
        await server.WaitAssertion(() =>
        {
            Assert.That(ship.Tube.Comp.Torn, Is.True);
            foreach (var uid in things)
            {
                Assert.That(entMan.EntityExists(uid), Is.True, "Something in the passage was deleted.");
                Assert.That(entMan.GetComponent<TransformComponent>(uid).GridUid, Is.Null, $"{entMan.ToPrettyString(uid)} isn't in space.");
                Assert.That(entMan.GetComponent<TransformComponent>(uid).MapID, Is.EqualTo(map.MapId));
            }

            AssertNoLeftovers(server);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A player's client builds the passage, follows it out of view and back, and loses it when it tears.</summary>
    [Test]
    public async Task AClientLosesAPassageItDidNotSeeGo()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var ship = await MakeShip(pair, map.MapId, new Vector2(100, 100), Angle.Zero);
        EntityUid person = default;
        await server.WaitPost(() =>
        {
            person = entMan.SpawnAttachedTo("MobHuman", At(ship.Grid, new Vector2i(3, 1)));
            server.PlayerMan.SetAttachedEntity(pair.Player!, person);
        });
        await pair.RunTicksSync(30);
        await Extend(pair, ship);
        await pair.RunTicksSync(30);
        var net = pair.ToClientUid(ship.Tube);
        await client.WaitAssertion(() =>
        {
            Assert.That(Seen(), Is.EqualTo((4, 1)));
            Assert.That(client.EntMan.GetComponent<WGDockingHatchComponent>(net).Locked, Is.False);
        });

        // In and out again in view.
        await server.WaitAssertion(() => Assert.That(server.System<WGDockingTubeSystem>().TryRetract(ship.Tube), Is.True));
        await pair.RunSeconds(7);
        await client.WaitAssertion(() => Assert.That(Seen(), Is.EqualTo((0, 0)), "The client keeps a passage that came in."));
        await Extend(pair, ship);
        await pair.RunTicksSync(30);

        // It tears while they are out of view.
        await server.WaitPost(() => server.System<SharedTransformSystem>().SetCoordinates(person, new EntityCoordinates(map.MapUid, new Vector2(3000, 3000))));
        await pair.RunTicksSync(60);
        await server.WaitPost(() => entMan.DeleteEntity(ship.Tube.Comp.Sections[0]));
        await pair.RunSeconds(8);
        await server.WaitPost(() => server.System<SharedTransformSystem>().SetCoordinates(person, At(ship.Grid, new Vector2i(3, 1))));
        await pair.RunTicksSync(60);
        await client.WaitAssertion(() =>
        {
            Assert.That(Seen(), Is.EqualTo((0, 0)), "The client keeps a torn passage it didn't see go.");
            Assert.That(client.EntMan.GetComponent<WGDockingHatchComponent>(net).Locked, Is.True);
        });
        await pair.CleanReturnAsync();

        (int, int) Seen()
        {
            var (sections, ports) = (0, 0);
            var query = client.EntMan.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out _, out var meta, out var xform))
            {
                if (xform.MapUid == null || (meta.Flags & MetaDataFlags.Detached) != 0)
                    continue;
                sections += meta.EntityPrototype?.ID == "WGDockingTubeSection" ? 1 : 0;
                ports += meta.EntityPrototype?.ID == "WGDockingTubePort" ? 1 : 0;
            }

            return (sections, ports);
        }
    }

    /// <summary>
    /// An end that can't shut as the passage tears, with someone standing in it, shuts once they are out of it. After that it
    /// stays as whoever is inside leaves it.
    /// </summary>
    [Test]
    public async Task ATornPassageShutsAnEndThatWasHeldOpen()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var doors = server.System<SharedDoorSystem>();
        var xforms = server.System<SharedTransformSystem>();
        var map = await pair.CreateTestMap();
        var ship = await MakeShip(pair, map.MapId, new Vector2(100, 100), Angle.Zero);
        await Extend(pair, ship);
        (EntityUid Grid, EntityUid Dock) deck = default;
        await server.WaitPost(() => deck = Deck(server, ship.Grid, new Vector2(3f, -5.1f)));
        await Join(pair, ship, deck.Dock);
        await server.WaitPost(() => doors.TryOpen(ship.Tube));
        await pair.RunSeconds(2);
        var ends = new[] { ship.Tube.Owner, ship.Tube.Comp.FittedPort!.Value };
        var people = new List<EntityUid>();
        await server.WaitAssertion(() =>
        {
            foreach (var end in ends)
            {
                Assert.That(entMan.GetComponent<DoorComponent>(end).State, Is.EqualTo(DoorState.Open), "Precondition: both ends stand open.");
                people.Add(entMan.SpawnAttachedTo("MobHuman", entMan.GetComponent<TransformComponent>(end).Coordinates));
            }
        });
        await pair.RunTicksSync(5);
        await server.WaitPost(() =>
        {
            ship.Tube.Comp.LeakTime = TimeSpan.FromSeconds(12);
            entMan.DeleteEntity(ship.Tube.Comp.Sections[1]);
        });
        await pair.RunSeconds(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(ship.Tube.Comp.State, Is.EqualTo(WGDockingTubeState.Leaking));
            Assert.That(entMan.GetComponent<DoorComponent>(ship.Tube).State, Is.EqualTo(DoorState.Open), "Precondition: someone holds the hatch open.");
            foreach (var person in people)
                xforms.SetCoordinates(person, At(ship.Grid, new Vector2i(3, -2)));
        });
        await pair.RunSeconds(2.5f);
        await server.WaitAssertion(() =>
        {
            foreach (var end in ends)
            {
                Assert.That(entMan.GetComponent<DoorComponent>(end).State, Is.EqualTo(DoorState.Closed), $"{entMan.ToPrettyString(end)} never shut.");
                Assert.That(doors.TryOpen(end), Is.True, "They can't open it again.");
            }
        });
        await pair.RunSeconds(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(ship.Tube.Comp.State, Is.EqualTo(WGDockingTubeState.Leaking));
            foreach (var end in ends)
                Assert.That(entMan.GetComponent<DoorComponent>(end).State, Is.EqualTo(DoorState.Open), $"{entMan.ToPrettyString(end)} was shut on them.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// An empty passage that comes in for a jump is stopped, by someone in it or in its hatch. They have the same warning and
    /// the same seconds as if they had been there from the start, and if they leave in time it comes in after all.
    /// </summary>
    [TestCase(-3, false)]
    [TestCase(0, false)]
    [TestCase(-3, true)]
    public async Task StoppedComingInForAJumpItLeaksFirst(int tile, bool leaves)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var ship = await MakeShip(pair, map.MapId, new Vector2(100, 100), Angle.Zero);
        await Extend(pair, ship);
        await server.WaitPost(() =>
        {
            server.System<SharedDoorSystem>().TryOpen(ship.Tube);
        });
        await pair.RunSeconds(2);
        await server.WaitPost(() => server.System<ShuttleSystem>().FTLToCoordinates(ship.Grid, entMan.GetComponent<ShuttleComponent>(ship.Grid),
            new EntityCoordinates(map.MapUid, new Vector2(3000, 3000)), Angle.Zero, 20f, 5f));
        await pair.RunTicksSync(3);
        EntityUid person = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(ship.Tube.Comp.State, Is.EqualTo(WGDockingTubeState.Retracting), "Precondition: it started to come in.");
            person = entMan.SpawnAttachedTo("MobHuman", At(ship.Grid, new Vector2i(3, tile)));
        });
        await pair.RunSeconds(6);
        await server.WaitAssertion(() =>
        {
            Assert.That(ship.Tube.Comp.State, Is.EqualTo(WGDockingTubeState.Out), "Precondition: they stopped it.");
            if (leaves)
                server.System<SharedTransformSystem>().SetCoordinates(person, At(ship.Grid, new Vector2i(3, 3)));
        });
        await pair.RunSeconds(10);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<FTLComponent>(ship.Grid).State, Is.EqualTo(FTLState.Starting), "Precondition: the ship hasn't gone yet.");
            Assert.That(ship.Tube.Comp.State, Is.EqualTo(leaves ? WGDockingTubeState.Stowed : WGDockingTubeState.Leaking));
            Assert.That(ship.Tube.Comp.Torn, Is.EqualTo(!leaves));
        });
        await pair.RunSeconds(5);
        await server.WaitAssertion(() => AssertNoLeftovers(server));
        await pair.RunSeconds(8);
        await pair.CleanReturnAsync();
    }

    /// <summary>An outage holds a passage half in with someone inside. A jump gives them the same seconds to get out.</summary>
    [Test]
    public async Task HeldUpHalfInItLeaksBeforeAJump()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var ship = await MakeShip(pair, map.MapId, new Vector2(100, 100), Angle.Zero);
        await Extend(pair, ship);
        await server.WaitAssertion(() => Assert.That(server.System<WGDockingTubeSystem>().TryRetract(ship.Tube), Is.True));
        for (var i = 0; i < 40 && ship.Tube.Comp.Sections.Count > 3; i++)
            await pair.RunTicksSync(5);
        EntityUid person = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(ship.Tube.Comp.Sections, Has.Count.EqualTo(3), "Precondition: part of it is still out.");
            Power(entMan, ship.Tube, false);
            person = entMan.SpawnAttachedTo("MobHuman", At(ship.Grid, new Vector2i(3, -1)));
            server.System<ShuttleSystem>().FTLToCoordinates(ship.Grid, entMan.GetComponent<ShuttleComponent>(ship.Grid),
                new EntityCoordinates(map.MapUid, new Vector2(3000, 3000)), Angle.Zero, 20f, 5f);
        });
        await pair.RunSeconds(10);
        Assert.That(ship.Tube.Comp.State, Is.EqualTo(WGDockingTubeState.Retracting), "Precondition: the outage holds it.");
        await pair.RunSeconds(7);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<FTLComponent>(ship.Grid).State, Is.EqualTo(FTLState.Starting), "Precondition: the ship hasn't gone yet.");
            Assert.That(ship.Tube.Comp.State, Is.EqualTo(WGDockingTubeState.Leaking), "They get no time to leave.");
            Assert.That(entMan.GetComponent<WGDockingHatchComponent>(ship.Tube).Locked, Is.False, "They can't open the hatch.");
        });
        await pair.RunSeconds(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<TransformComponent>(person).GridUid, Is.Null);
            AssertNoLeftovers(server);
        });
        await pair.RunSeconds(8);
        await pair.CleanReturnAsync();
    }

    /// <summary>A person of the test's player, at a spot in a ship's frame, whose client keeps the popups it gets from now on.</summary>
    private static async Task<(EntityUid Person, WGTestTubePopupSystem Popups)> Listen(TestPair pair, Ship ship, Vector2 at)
    {
        EntityUid person = default;
        await pair.Server.WaitPost(() =>
        {
            person = pair.Server.EntMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(ship.Grid, at));
            pair.Server.PlayerMan.SetAttachedEntity(pair.Player!, person);
        });
        await pair.RunTicksSync(10);
        var popups = pair.Client.System<WGTestTubePopupSystem>();
        await pair.Client.WaitPost(() =>
        {
            popups.Received.Clear();
            popups.Recording = true;
        });
        return (person, popups);
    }

    private static async Task StopListening(TestPair pair, WGTestTubePopupSystem popups)
    {
        await pair.Client.WaitPost(() =>
        {
            popups.Recording = false;
            popups.Received.Clear();
        });
    }

    /// <summary>An outage that stops the passage on its way is said once, at the hatch or at the helm.</summary>
    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    public async Task AnOutageOnItsWayIsSaidOnce(bool retracting, bool helm)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var tubes = server.System<WGDockingTubeSystem>();
        var map = await pair.CreateTestMap();
        var ship = await MakeShip(pair, map.MapId, new Vector2(100, 100), Angle.Zero);
        if (retracting)
            await Extend(pair, ship);
        var (person, popups) = await Listen(pair, ship, new Vector2(3.5f, 3.5f));
        var at = ship.Tube.Owner;
        await server.WaitAssertion(() =>
        {
            if (helm)
            {
                at = entMan.SpawnAttachedTo("ComputerShuttle", At(ship.Grid, new Vector2i(3, 4)));
                entMan.EnsureComponent<PilotComponent>(person);
                server.System<ShuttleConsoleSystem>().AddPilot(at, person, entMan.GetComponent<ShuttleConsoleComponent>(at));
            }

            Assert.That(retracting ? tubes.TryRetract(ship.Tube) : tubes.TryExtend(ship.Tube), Is.True);
        });
        for (var i = 0; i < 40 && ship.Tube.Comp.Sections.Count != 2; i++)
            await pair.RunTicksSync(5);
        await server.WaitPost(() => Power(entMan, ship.Tube, false));
        await pair.RunSeconds(4);
        Assert.That(ship.Tube.Comp.Sections, Has.Count.EqualTo(2), "Precondition: the outage holds it.");
        await server.WaitPost(() => Power(entMan, ship.Tube, true));
        await pair.RunSeconds(1.5f);
        var text = string.Empty;
        await server.WaitPost(() => text = Loc.GetString("wg-docking-tube-stalled"));
        Assert.That(popups.Received.Where(popup => popup.Text == text).Select(popup => popup.At),
            Is.EqualTo(new NetEntity?[] { entMan.GetNetEntity(at) }));
        Assert.That(ship.Tube.Comp.Sections, Has.Count.Not.EqualTo(2), "It doesn't go on with the power back.");
        await StopListening(pair, popups);
        await pair.CleanReturnAsync();
    }

    /// <summary>Whoever is inside is told the seconds they really have, and a drive faster than the leak starts it at once.</summary>
    [TestCase(2f, 2)]
    [TestCase(6f, 5)]
    public async Task ItSaysTheTimeLeftBeforeAJump(float spool, int seconds)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var ship = await MakeShip(pair, map.MapId, new Vector2(100, 100), Angle.Zero);
        await Extend(pair, ship);
        var (_, popups) = await Listen(pair, ship, new Vector2(3.5f, -1.5f));
        await server.WaitPost(() => server.System<ShuttleSystem>().FTLToCoordinates(ship.Grid, entMan.GetComponent<ShuttleComponent>(ship.Grid),
            new EntityCoordinates(map.MapUid, new Vector2(3000, 3000)), Angle.Zero, spool, 5f));
        await pair.RunSeconds(spool < 5f ? 0.5f : spool - 4f);
        var text = string.Empty;
        await server.WaitAssertion(() =>
        {
            Assert.That(ship.Tube.Comp.State, Is.EqualTo(WGDockingTubeState.Leaking));
            var end = entMan.GetComponent<FTLComponent>(ship.Grid).StateTime.End;
            Assert.That((ship.Tube.Comp.LeakUntil - end).TotalSeconds, Is.EqualTo(0).Within(0.1), "It isn't leaking until the jump.");
            text = Loc.GetString("wg-docking-tube-leaking", ("seconds", seconds));
        });
        Assert.That(popups.Received.Select(popup => popup.Text), Does.Contain(text));
        await StopListening(pair, popups);
        await pair.RunSeconds(12);
        await pair.CleanReturnAsync();
    }

    /// <summary>Someone in the passage, even between two of its tiles, reads each message about a jump once.</summary>
    [Test]
    public async Task AJumpIsToldOnceToWhoeverIsInside()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var ship = await MakeShip(pair, map.MapId, new Vector2(100, 100), Angle.Zero);
        await Extend(pair, ship);
        var (_, popups) = await Listen(pair, ship, new Vector2(3.5f, -2f));
        await server.WaitPost(() => server.System<ShuttleSystem>().FTLToCoordinates(ship.Grid, entMan.GetComponent<ShuttleComponent>(ship.Grid),
            new EntityCoordinates(map.MapUid, new Vector2(3000, 3000)), Angle.Zero, 7f, 5f));
        await pair.RunSeconds(9);
        var texts = new List<string>();
        await server.WaitAssertion(() =>
        {
            Assert.That(ship.Tube.Comp.Torn, Is.True, "Precondition: the jump tore it.");
            texts.Add(Loc.GetString("wg-docking-tube-warn-jump"));
            texts.Add(Loc.GetString("wg-docking-tube-torn-jump"));
        });
        foreach (var text in texts)
            Assert.That(popups.Received.Count(popup => popup.Text == text), Is.EqualTo(1), text);
        await StopListening(pair, popups);
        await pair.RunSeconds(8);
        await pair.CleanReturnAsync();
    }

    /// <summary>Floor built onto a passage, whole or half out, keeps it out even when a hull tile beside it went meanwhile.</summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task FloorBuiltOntoItKeepsItOut(bool whole)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var maps = server.System<SharedMapSystem>();
        var tubes = server.System<WGDockingTubeSystem>();
        var map = await pair.CreateTestMap();
        var ship = await MakeShip(pair, map.MapId, new Vector2(100, 100), Angle.Zero);
        var before = new Vector2i(4, -1);
        var built = new Vector2i(2, -1);
        await server.WaitPost(() => maps.SetTile(ship.Grid.Owner, ship.Grid.Comp, before, new Tile(1)));
        if (whole)
        {
            await Extend(pair, ship);
        }
        else
        {
            await server.WaitAssertion(() => Assert.That(tubes.TryExtend(ship.Tube), Is.True));
            for (var i = 0; i < 40 && ship.Tube.Comp.Sections.Count < 2; i++)
                await pair.RunTicksSync(5);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(ship.Tube.Comp.Sections, Has.Count.EqualTo(whole ? 4 : 2), "Precondition: it is as far out as it should be.");
            maps.SetTile(ship.Grid.Owner, ship.Grid.Comp, before, Tile.Empty);
            maps.SetTile(ship.Grid.Owner, ship.Grid.Comp, built, new Tile(1));
            Assert.That(tubes.TryRetract(ship.Tube), Is.False, "It comes in from under the new floor.");
            maps.SetTile(ship.Grid.Owner, ship.Grid.Comp, built, Tile.Empty);
            maps.SetTile(ship.Grid.Owner, ship.Grid.Comp, before, new Tile(1));
            Assert.That(tubes.TryRetract(ship.Tube), Is.True, "Hull that was there before keeps it out.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>What it slides aside gets its own speed back when the passage stops before it has got anywhere.</summary>
    [TestCase("retracted")]
    [TestCase("unpowered")]
    [TestCase("refused")]
    public async Task StoppingLetsGoOfWhatItPushes(string how)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var ship = await MakeShip(pair, map.MapId, new Vector2(100, 100), Angle.Zero, air: false);
        EntityUid crate = default;
        await server.WaitPost(() =>
        {
            crate = entMan.Spawn("CrateGenericSteel", new MapCoordinates(new Vector2(103.45f, 99.5f), map.MapId));
            server.System<WGDockingTubeSystem>().TryExtend(ship.Tube);
        });
        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(ship.Tube.Comp.Pushed.Keys, Does.Contain(crate), "Precondition: it pushes the crate.");
            Assert.That(entMan.GetComponent<PhysicsComponent>(crate).LinearVelocity.Length(), Is.GreaterThan(1f));
            if (how == "retracted")
                Assert.That(server.System<WGDockingTubeSystem>().TryRetract(ship.Tube), Is.True);
            else if (how == "unpowered")
                Power(entMan, ship.Tube, false);
            else
                ship.Tube.Comp.Torn = true;
        });
        await pair.RunSeconds(0.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(ship.Tube.Comp.Sections, Is.Empty, "Precondition: it stopped before the first tile.");
            Assert.That(ship.Tube.Comp.Pushed, Is.Empty);
            Assert.That(entMan.GetComponent<PhysicsComponent>(crate).LinearVelocity.Length(), Is.LessThan(0.1f), "The crate is sent off.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>What a drydock offers for breaking a ship doesn't count the floor of a passage that is out.</summary>
    [Test]
    public async Task ABreakQuoteLeavesThePassageOut()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var ship = await MakeShip(pair, map.MapId, new Vector2(100, 100), Angle.Zero, air: false);
        Dictionary<string, int> stowed = new();
        WGDrydockMaterialPaymentComponent pay = default!;
        await server.WaitAssertion(() =>
        {
            pay = entMan.GetComponent<WGDrydockMaterialPaymentComponent>(entMan.Spawn("WGComputerMobileDrydock", new MapCoordinates(-50, -50, map.MapId)));
            stowed = server.System<WGDrydockSystem>().BreakPreview(ship.Grid, pay);
            Assert.That(pay.BreakTileYield, Is.Not.Empty, "Precondition: a tile pays something.");
        });
        await Extend(pair, ship);
        await server.WaitAssertion(() => Assert.That(server.System<WGDrydockSystem>().BreakPreview(ship.Grid, pay), Is.EquivalentTo(stowed)));
        await pair.CleanReturnAsync();
    }
}
