#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.DockingTube;
using Content.Server._Mono.Detection;
using Content.Server._Mono.ShipRepair;
using Content.Server._NF.Shipyard.Systems;
using Content.Server._WG.BoardingTube;
using Content.Server._WG.ColdStorage;
using Content.Server._WG.DockingTube;
using Content.Server._WG.SafeZones;
using Content.Server._WG.ShipPa;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._Crescent.ShipShields;
using Content.Shared._Mono.ShipRepair.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.BoardingTube;
using Content.Shared._WG.Newbie;
using Content.Shared.Atmos;
using Content.Shared.Doors.Components;
using Content.Shared.Interaction;
using Content.Shared.Shuttles.Components;
using Content.Shared.Store;
using Content.Shared.Store.Components;
using Content.Shared.Tiles;
using Content.Shared.Tools.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.UnitTesting;
using static Content.IntegrationTests.Tests._WG.DockingTube.WGDockingTubeTest;

namespace Content.IntegrationTests.Tests._WG.BoardingTube;

/// <summary>
/// A boarding tube latches on to a bare hull, cuts a hole a tile wide and keeps the air in while it is there. Everything its
/// victim can do about it works, and it takes no hull it mustn't.
/// </summary>
[TestFixture]
[TestOf(typeof(WGBoardingTubeSystem))]
public sealed class WGBoardingTubeTest
{
    /// <summary>The wall of the other ship in front of the passage, and the floor behind it.</summary>
    private static readonly Vector2i Wall = new(3, 6);
    private static readonly Vector2i Inside = new(3, 5);

    public enum Counter
    {
        Shoot,
        ShootHead,
        FlyOff,
        Jump,
        Pry,
        LetGo,
    }

    public enum Stage
    {
        Cutting,
        BetweenTwoWalls,
        Open,
    }

    private sealed record Scene(Ship Ship, Entity<WGBoardingTubeComponent, WGDockingTubeComponent> Tube, Entity<MapGridComponent> Other);

    /// <summary>A ship with its boarding tube out, and another a little off its end with a wall square to it.</summary>
    private static async Task<Scene> Build(TestPair pair, float gap = 0.6f, float skew = 0f, string wall = "WallSolid", float aside = 0f,
        bool shield = false, string? second = null)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var ship = await MakeShip(pair, map.MapId, new Vector2(100, 100), Angle.Zero, proto: "WGBoardingTube");
        Entity<MapGridComponent> other = default;
        await server.WaitPost(() =>
        {
            var maps = server.System<SharedMapSystem>();
            other = maps.CreateGridEntity(map.MapId);
            var tiles = new List<(Vector2i, Tile)>();
            for (var x = 0; x <= 6; x++)
            {
                for (var y = 0; y <= 6; y++)
                    tiles.Add((new Vector2i(x, y), new Tile(1)));
            }

            maps.SetTiles(other.Owner, other.Comp, tiles);
            // The passage of a ship made by MakeShip ends at (3.5, -4).
            var turn = Angle.FromDegrees(skew);
            var face = new Vector2(103.5f + aside, 96f - gap);
            server.System<SharedTransformSystem>().SetWorldPositionRotation(other, face - turn.RotateVec(new Vector2(3.5f, 7f)), turn);
            foreach (var (tile, _) in tiles)
            {
                if (tile.X is 0 or 6 || tile.Y is 0 or 6)
                    entMan.SpawnAttachedTo(tile == Wall ? wall : "WallSolid", At(other, tile));
            }

            if (second != null)
                entMan.SpawnAttachedTo(second, At(other, Inside));
            entMan.EnsureComponent<GridAtmosphereComponent>(other);
        });
        await server.WaitRunTicks(30);
        await server.WaitPost(() =>
        {
            for (var x = 1; x < 6; x++)
            {
                for (var y = 1; y < 6; y++)
                    server.System<AtmosphereSystem>().GetTileMixture(other.Owner, null, new Vector2i(x, y), true)?.AdjustMoles(Gas.Nitrogen, Atmospherics.MolesCellStandard);
            }
        });
        if (shield)
        {
            await RaiseShield(pair, ship.Grid);
            await RaiseShield(pair, other);
        }

        await Extend(pair, ship);
        return new Scene(ship, (ship.Tube, entMan.GetComponent<WGBoardingTubeComponent>(ship.Tube), ship.Tube.Comp), other);
    }

    /// <summary>Puts a running shield generator on a ship and waits for its field.</summary>
    private static async Task RaiseShield(TestPair pair, EntityUid ship)
    {
        await pair.Server.WaitPost(() => WGDockingTubeTest.Power(pair.Server.EntMan, pair.Server.EntMan.SpawnAttachedTo("ShieldGeneratorSmall", At(ship, new Vector2i(1, 1))), true));
        await pair.RunSeconds(2);
        await pair.Server.WaitAssertion(() => Assert.That(pair.Server.EntMan.HasComponent<ShipShieldedComponent>(ship), Is.True, "Precondition: the shield is up."));
    }

    private static async Task Latch(TestPair pair, Scene scene)
    {
        await pair.Server.WaitAssertion(() => Assert.That(pair.Server.System<WGBoardingTubeSystem>().TryLatch(scene.Tube), Is.True, "It won't latch on."));
    }

    /// <summary>Latches on and cuts through without waiting out the whole cut.</summary>
    private static async Task CutThrough(TestPair pair, Scene scene)
    {
        await Latch(pair, scene);
        await FinishCut(pair, scene);
    }

    private static async Task FinishCut(TestPair pair, Scene scene)
    {
        await pair.RunSeconds(4);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(scene.Tube.Comp1.Phase, Is.EqualTo(WGBoardingPhase.Cutting));
            scene.Tube.Comp1.Done = scene.Tube.Comp1.Need;
        });
        await pair.RunSeconds(2);
        Assert.That(scene.Tube.Comp1.Phase, Is.EqualTo(WGBoardingPhase.Open));
    }

    /// <summary>Latches on to a hull of two walls and gets through the outer one.</summary>
    private static async Task CutOuter(TestPair pair, Scene scene)
    {
        await Latch(pair, scene);
        await pair.RunSeconds(4);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(scene.Tube.Comp1.Walls, Is.EqualTo(2));
            scene.Tube.Comp1.Done = scene.Tube.Comp1.First;
        });
        await pair.RunSeconds(1);
        Assert.That(scene.Tube.Comp1.Through, Is.EqualTo(1), "The outer wall still stands.");
        Assert.That(scene.Tube.Comp1.Phase, Is.EqualTo(WGBoardingPhase.Cutting));
    }

    private static List<EntityUid> WallsOn(IEntityManager entMan, Entity<MapGridComponent> grid, Vector2i tile)
    {
        return entMan.System<SharedMapSystem>().GetAnchoredEntities(grid.Owner, grid.Comp, tile)
            .Where(uid => entMan.TryGetComponent<PhysicsComponent>(uid, out var body) && body is { Hard: true, CanCollide: true }).ToList();
    }

    private static float AirIn(RobustIntegrationTest.ServerIntegrationInstance server, EntityUid grid)
    {
        var moles = 0f;
        for (var x = 1; x < 6; x++)
        {
            for (var y = 1; y < 6; y++)
                moles += server.System<AtmosphereSystem>().GetTileMixture(grid, null, new Vector2i(x, y))?.TotalMoles ?? 0f;
        }

        return moles;
    }

    /// <summary>The other ship is told, the wall goes after the full time, and the air stays until the tube does.</summary>
    [Test]
    public async Task CutsAHoleThatHoldsAirUntilItLetsGo()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var scene = await Build(pair, gap: 0.9f, skew: 6f, aside: 0.3f);
        var comp = scene.Tube.Comp1;
        var boarding = server.System<WGBoardingTubeSystem>();
        var air = 0f;
        await server.WaitPost(() =>
        {
            WGDockingTubeTest.Power(entMan, entMan.SpawnAttachedTo("WGWallmountShipPaSpeaker", At(scene.Other, new Vector2i(1, 1))), true);
            server.System<ShipRepairSystem>().GenerateRepairData(scene.Other);
            air = AirIn(server, scene.Other);
        });
        await pair.RunTicksSync(20);
        Assert.That(air, Is.GreaterThan(1000f), "Precondition: the other ship has air.");
        await Latch(pair, scene);
        await server.WaitAssertion(() =>
        {
            Assert.That(comp.Need, Is.EqualTo(TimeSpan.FromSeconds(25)));
            Assert.That(server.System<ShipPaSystem>().IsAlarmActive(scene.Other, "WGBoardingTube"), Is.True, "Nobody aboard is warned.");
            Assert.That(entMan.HasComponent<DockingComponent>(scene.Tube.Comp2.FittedPort!.Value), Is.False, "The grip is a dock, so ships jump together.");
        });
        await pair.RunSeconds(27);
        await server.WaitAssertion(() =>
        {
            Assert.That(comp.Phase, Is.EqualTo(WGBoardingPhase.Cutting), "It is through too soon.");
            Assert.That(WallsOn(entMan, scene.Other, Wall), Is.Not.Empty);
        });
        await pair.RunSeconds(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(comp.Phase, Is.EqualTo(WGBoardingPhase.Open));
            Assert.That(WallsOn(entMan, scene.Other, Wall), Is.Empty, "The wall still stands.");
            Assert.That(server.System<ShipPaSystem>().IsAlarmActive(scene.Other, "WGBoardingTube"), Is.False);
            Assert.That(entMan.GetComponent<DoorComponent>(scene.Tube.Comp2.FittedPort!.Value).State, Is.EqualTo(DoorState.Open));
            Assert.That(AirIn(server, scene.Other), Is.GreaterThan(air * 0.95f), "The hole lets the air out while the tube seals it.");
            // Flush: a step out of the hole is the last tile of the passage.
            var xforms = server.System<SharedTransformSystem>();
            var step = xforms.ToMapCoordinates(new EntityCoordinates(scene.Other, new Vector2(3.5f, 7.1f))).Position;
            var end = Vector2.Transform(step, xforms.GetInvWorldMatrix(scene.Ship.Grid));
            Assert.That((end - new Vector2(3.5f, -3.9f)).Length(), Is.LessThan(0.1f), "The passage doesn't meet the hole.");
            Assert.That(server.System<WGDockingTubeSystem>().TryRetract(scene.Ship.Tube), Is.False, "It comes in with a ship in its grip.");
            boarding.LetGo(scene.Tube);
        });
        await pair.RunSeconds(10);
        await server.WaitAssertion(() =>
        {
            Assert.That(comp.Phase, Is.EqualTo(WGBoardingPhase.None));
            Assert.That(scene.Tube.Comp2.Torn, Is.False);
            Assert.That(entMan.EntityQuery<WGBoardingMarkComponent>(true), Is.Empty);
            Assert.That(AirIn(server, scene.Other), Is.LessThan(air * 0.8f), "The hole is sealed by nothing.");
            Assert.That(server.System<WGDockingTubeSystem>().TryRetract(scene.Ship.Tube), Is.True);
        });
        await pair.RunSeconds(8);
        await server.WaitAssertion(() =>
        {
            AssertNoLeftovers(server);
            var parts = entMan.GetComponent<ShipRepairDataComponent>(scene.Other).Chunks.Values.SelectMany(chunk => chunk.Entities.Values);
            var wall = parts.Single(part => part.LocalPosition == new Vector2(3.5f, 6.5f));
            Assert.That(entMan.EntityExists(entMan.GetEntity(wall.OriginalEntity!.Value)), Is.False, "A repair device takes the wall for still there.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>What the crew of the other ship, or of this one, can do about it, while it cuts and once it is through.</summary>
    [Test]
    public async Task ItCanBeBeaten([Values] Counter counter, [Values] Stage stage)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var scene = await Build(pair, second: stage == Stage.BetweenTwoWalls ? "WallSolid" : null);
        switch (stage)
        {
            case Stage.Open:
                await CutThrough(pair, scene);
                break;
            case Stage.BetweenTwoWalls:
                await CutOuter(pair, scene);
                break;
            default:
                await Latch(pair, scene);
                await pair.RunSeconds(5);
                break;
        }

        var tube = scene.Tube;
        var mark = tube.Comp1.Mark!.Value;
        var from = stage == Stage.BetweenTwoWalls ? Inside - new Vector2i(0, 1) : Inside;
        var air = 0f;
        await server.WaitPost(() => air = AirIn(server, scene.Other));
        var away = await pair.CreateTestMap();
        EntityUid person = default;
        await server.WaitAssertion(() =>
        {
            switch (counter)
            {
                case Counter.Shoot:
                    entMan.DeleteEntity(tube.Comp2.Sections[1]);
                    break;
                case Counter.ShootHead:
                    entMan.DeleteEntity(tube.Comp2.FittedPort!.Value);
                    break;
                case Counter.FlyOff:
                    server.System<WGTestThrustSystem>().Thrust = (scene.Other, new Vector2(0, -200f));
                    break;
                case Counter.Jump:
                    var shuttles = server.System<ShuttleSystem>();
                    shuttles.TryAddFTLDestination(away.MapId, true, out _);
                    shuttles.FTLToCoordinates(scene.Other, entMan.GetComponent<ShuttleComponent>(scene.Other),
                        new EntityCoordinates(away.MapUid, new Vector2(300, 300)), Angle.Zero, 8f, 6f);
                    break;
                case Counter.Pry:
                    person = entMan.SpawnAttachedTo("MobHuman", At(scene.Other, from));
                    var crowbar = entMan.SpawnAttachedTo("Crowbar", At(scene.Other, from));
                    server.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>().TryPickupAnyHand(person, crowbar, checkActionBlocker: false);
                    Assert.That(server.System<SharedInteractionSystem>().InRangeUnobstructed(person, mark), Is.True, "They can't reach the clamp.");
                    server.System<SharedInteractionSystem>().InteractUsing(person, crowbar, mark, entMan.GetComponent<TransformComponent>(mark).Coordinates);
                    break;
                case Counter.LetGo:
                    server.System<WGBoardingTubeSystem>().LetGo(tube);
                    break;
            }
        });
        if (counter == Counter.Pry)
        {
            await pair.RunSeconds(8);
            Assert.That(tube.Comp1.Phase, Is.Not.EqualTo(WGBoardingPhase.None), "It comes off too soon.");
        }

        await pair.RunSeconds(counter == Counter.FlyOff ? 3 : 11);
        await server.WaitPost(() => server.System<WGTestThrustSystem>().Thrust = null);
        await pair.RunSeconds(8);
        await server.WaitAssertion(() =>
        {
            Assert.That(tube.Comp1.Phase, Is.EqualTo(WGBoardingPhase.None), "It still holds the ship.");
            Assert.That(tube.Comp2.Grip, Is.Null);
            Assert.That(tube.Comp2.Torn, Is.EqualTo(counter != Counter.LetGo));
            Assert.That(entMan.EntityExists(mark), Is.False);
            Assert.That(WallsOn(entMan, scene.Other, Wall), stage == Stage.Cutting ? Is.Not.Empty : Is.Empty);
            Assert.That(entMan.EntityQuery<WGBoardingMarkComponent>(true), Is.Empty);
            if (stage == Stage.BetweenTwoWalls)
            {
                Assert.That(WallsOn(entMan, scene.Other, Inside), Is.Not.Empty, "The inner wall went as well.");
                if (counter != Counter.Jump)
                    Assert.That(AirIn(server, scene.Other), Is.GreaterThan(air * 0.95f), "Air gets out through the inner wall.");
            }

            Assert.That(entMan.HasComponent<WGBoardingRestComponent>(scene.Other), Is.True);
            Assert.That(entMan.TryGetComponent<JointComponent>(scene.Other, out var joints) && joints.JointCount > 0, Is.False, "The ships are still joined.");
            AssertNoLeftovers(server);
            if (counter == Counter.Jump)
            {
                Assert.That(entMan.HasComponent<FTLComponent>(scene.Other), Is.True, "The ship can't jump away.");
                Assert.That(entMan.HasComponent<FTLComponent>(scene.Ship.Grid), Is.False, "The boarder was carried along.");
            }
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Both ships spool up with someone in the passage. It leaks before the jump that comes first, whichever drive began
    /// first, and before the other one if that is called off.
    /// </summary>
    [TestCase(true, false, false)]
    [TestCase(false, true, false)]
    [TestCase(true, true, true)]
    [TestCase(false, false, true)]
    public async Task TheFirstOfTwoJumpsCounts(bool startsLast, bool boarder, bool calledOff)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var shuttles = server.System<ShuttleSystem>();
        var scene = await Build(pair);
        var away = await pair.CreateTestMap();
        await Latch(pair, scene);
        await pair.RunSeconds(5);
        var tube = scene.Tube.Comp2;
        EntityUid soon = boarder ? scene.Ship.Grid : scene.Other;
        EntityUid late = boarder ? scene.Other : scene.Ship.Grid;
        await server.WaitPost(() =>
        {
            entMan.SpawnAttachedTo("MobHuman", At(scene.Ship.Grid, new Vector2i(3, -2)));
            shuttles.TryAddFTLDestination(away.MapId, true, out _);
            Spool(startsLast ? late : soon, startsLast ? 22f : 12f);
        });
        await pair.RunSeconds(2);
        await server.WaitPost(() => Spool(startsLast ? soon : late, startsLast ? 10f : 20f));
        await pair.RunSeconds(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<FTLComponent>(soon) && entMan.HasComponent<FTLComponent>(late), Is.True, "Precondition: both spool up.");
            if (calledOff)
                Assert.That(shuttles.WgAbortFtlSpool(soon), Is.True);
        });
        await pair.RunSeconds(5);
        if (calledOff)
        {
            Assert.That(tube.State, Is.EqualTo(WGDockingTubeState.Out), "It tears for a jump that was called off.");
            await pair.RunSeconds(9.5f);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(tube.State, Is.EqualTo(WGDockingTubeState.Leaking), "Whoever is inside gets no time to leave.");
            var end = entMan.GetComponent<FTLComponent>(calledOff ? late : soon).StateTime.End;
            Assert.That((tube.LeakUntil - end).TotalSeconds, Is.EqualTo(0).Within(0.1), "It follows the wrong jump.");
        });
        await pair.RunSeconds(20);
        await server.WaitAssertion(() => AssertNoLeftovers(server));
        await pair.CleanReturnAsync();

        void Spool(EntityUid ship, float seconds)
        {
            shuttles.FTLToCoordinates(ship, entMan.GetComponent<ShuttleComponent>(ship),
                new EntityCoordinates(away.MapUid, ship == soon ? new Vector2(300, 300) : new Vector2(900, 900)), Angle.Zero, seconds, 6f);
        }
    }

    /// <summary>Every hull and moment it must refuse, each undone again, and the latch that then works.</summary>
    [Test]
    public async Task RefusesWhatItMustNotTake()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var scene = await Build(pair);
        await server.WaitAssertion(() =>
        {
            var boarding = server.System<WGBoardingTubeSystem>();
            var maps = server.System<SharedMapSystem>();
            var physics = server.System<SharedPhysicsSystem>();
            var other = scene.Other;

            Refused("a new player's ship", () => entMan.AddComponent<WGNewbieShipComponent>(other), () => entMan.RemoveComponent<WGNewbieShipComponent>(other));
            Refused("protected", () => entMan.AddComponent<ProtectedGridComponent>(other), () => entMan.RemoveComponent<ProtectedGridComponent>(other));
            Refused("no shuttle", () => entMan.RemoveComponent<ShuttleComponent>(other), () => entMan.AddComponent<ShuttleComponent>(other));
            Refused("fixed", () => physics.SetBodyType(other, BodyType.Static), () => physics.SetBodyType(other, BodyType.Dynamic));
            Refused("own ship protected", () => entMan.AddComponent<ProtectedGridComponent>(scene.Ship.Grid), () => entMan.RemoveComponent<ProtectedGridComponent>(scene.Ship.Grid));
            Refused("speed", () => physics.SetLinearVelocity(other, new Vector2(1.5f, 0)), () => physics.SetLinearVelocity(other, Vector2.Zero));
            Refused("spin", () => physics.SetAngularVelocity(other, 0.1f), () => physics.SetAngularVelocity(other, 0f));
            Refused("power", () => WGDockingTubeTest.Power(entMan, scene.Tube, false), () => WGDockingTubeTest.Power(entMan, scene.Tube, true));
            Refused("hiding", () => server.System<ShuttleSystem>().AddIFFFlag(scene.Ship.Grid, IFFFlags.Hide), () => server.System<ShuttleSystem>().RemoveIFFFlag(scene.Ship.Grid, IFFFlags.Hide));

            EntityUid thing = default;
            foreach (var id in new[] { "Window", "WallPlastitaniumIndestructible" })
            {
                Refused($"{id} behind", () => thing = entMan.SpawnAttachedTo(id, At(other, Inside)), () => entMan.DeleteEntity(thing));
            }

            var further = Inside - new Vector2i(0, 1);
            var second = entMan.SpawnAttachedTo("WallSolid", At(other, Inside));
            foreach (var id in new[] { "WallSolid", "Window", "Autolathe" })
            {
                Refused($"{id} behind two walls", () => thing = entMan.SpawnAttachedTo(id, At(other, further)), () => entMan.DeleteEntity(thing));
            }

            Refused("no floor behind two walls", () => maps.SetTile(other, further, Tile.Empty), () => maps.SetTile(other, further, new Tile(1)));
            entMan.DeleteEntity(second);
            Refused("a machine behind", () => thing = entMan.SpawnAttachedTo("Autolathe", At(other, Inside)), () => entMan.DeleteEntity(thing));
            Refused("no floor behind", () => maps.SetTile(other, Inside, Tile.Empty), () => maps.SetTile(other, Inside, new Tile(1)));
            foreach (var id in new[] { "AirlockShuttle", "WallPlastitaniumIndestructible", null })
            {
                entMan.DeleteEntity(WallsOn(entMan, other, Wall).Single());
                Refused(id ?? "no wall", () => thing = id == null ? default : entMan.SpawnAttachedTo(id, At(other, Wall)), () => entMan.DeleteEntity(thing));
                entMan.SpawnAttachedTo("WallSolid", At(other, Wall));
            }

            Assert.That(boarding.TryLatch(scene.Tube), Is.True, "Nothing is wrong any more and it still won't latch on.");

            void Refused(string what, Action start, Action end)
            {
                start();
                Assert.That(boarding.TryLatch(scene.Tube), Is.False, what);
                Assert.That(scene.Tube.Comp1.Phase, Is.EqualTo(WGBoardingPhase.None), what);
                end();
            }
        });
        await pair.CleanReturnAsync();
    }

    [TestCase(1.4f, 0f, "WallSolid", null)]
    [TestCase(0.6f, 20f, "WallSolid", null)]
    [TestCase(0.05f, 0f, "Window", 25)]
    [TestCase(0.6f, 12f, "WallReinforced", 38)]
    public async Task ReachAndToughness(float gap, float skew, string wall, int? seconds)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var scene = await Build(pair, gap, skew, wall);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(pair.Server.System<WGBoardingTubeSystem>().TryLatch(scene.Tube), Is.EqualTo(seconds != null));
            if (seconds is { } time)
                Assert.That(scene.Tube.Comp1.Need.TotalSeconds, Is.EqualTo(time).Within(1));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Two walls take the time of both. The outer one goes first and no air is lost at any point, until the tube lets go of a
    /// hole that is open right through.
    /// </summary>
    [Test]
    public async Task CutsThroughTwoWalls()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var scene = await Build(pair, gap: 0.9f, skew: 6f, aside: 0.3f, second: "WallSolid");
        var comp = scene.Tube.Comp1;
        var air = 0f;
        await server.WaitPost(() =>
        {
            server.System<ShipRepairSystem>().GenerateRepairData(scene.Other);
            air = AirIn(server, scene.Other);
        });
        Assert.That(air, Is.GreaterThan(1000f), "Precondition: the other ship has air.");
        await CutOuter(pair, scene);
        await pair.RunSeconds(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(comp.Need, Is.EqualTo(TimeSpan.FromSeconds(50)));
            Assert.That(WallsOn(entMan, scene.Other, Wall), Is.Empty);
            Assert.That(WallsOn(entMan, scene.Other, Inside), Is.Not.Empty);
            Assert.That(entMan.GetComponent<TransformComponent>(comp.Mark!.Value).LocalPosition, Is.EqualTo(new Vector2(Inside.X + 0.5f, Inside.Y + 0.5f)), "The cut isn't on the inner wall.");
            Assert.That(entMan.GetComponent<DoorComponent>(scene.Tube.Comp2.FittedPort!.Value).State, Is.EqualTo(DoorState.Closed));
            Assert.That(AirIn(server, scene.Other), Is.GreaterThan(air * 0.95f));
            comp.Done = comp.Need;
        });
        await pair.RunSeconds(5);
        EntityUid person = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(comp.Phase, Is.EqualTo(WGBoardingPhase.Open));
            Assert.That(WallsOn(entMan, scene.Other, Inside), Is.Empty);
            Assert.That(entMan.EntityQuery<WGBoardingMarkComponent>(true), Has.Exactly(2).Items);
            Assert.That(AirIn(server, scene.Other), Is.GreaterThan(air * 0.95f), "The hole lets the air out while the tube seals it.");
            person = entMan.SpawnAttachedTo("MobHuman", At(scene.Ship.Grid, new Vector2i(3, -3)));
        });
        for (var i = 0; i < 75; i++)
        {
            await server.WaitPost(() => server.System<SharedPhysicsSystem>().SetLinearVelocity(person, new Vector2(0, -3)));
            await pair.RunTicksSync(1);
        }

        await server.WaitAssertion(() =>
        {
            var xform = entMan.GetComponent<TransformComponent>(person);
            Assert.That(xform.GridUid, Is.EqualTo(scene.Other.Owner), "They didn't get aboard.");
            Assert.That(xform.LocalPosition.Y, Is.LessThan(5f), "They are stuck in the hole.");
            server.System<WGBoardingTubeSystem>().LetGo(scene.Tube);
        });
        await pair.RunSeconds(10);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityQuery<WGBoardingMarkComponent>(true), Is.Empty);
            Assert.That(WallsOn(entMan, scene.Other, Wall).Concat(WallsOn(entMan, scene.Other, Inside)), Is.Empty);
            Assert.That(AirIn(server, scene.Other), Is.LessThan(air * 0.8f), "The hole is sealed by nothing.");
            var parts = entMan.GetComponent<ShipRepairDataComponent>(scene.Other).Chunks.Values.SelectMany(chunk => chunk.Entities.Values).ToList();
            foreach (var at in new[] { new Vector2(3.5f, 6.5f), new Vector2(3.5f, 5.5f) })
            {
                var wall = parts.Single(part => part.LocalPosition == at);
                Assert.That(entMan.EntityExists(entMan.GetEntity(wall.OriginalEntity!.Value)), Is.False, "A repair device takes a wall for still there.");
            }

            AssertNoLeftovers(server);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>What becomes of the cut when the crew takes a wall away or puts something else there before its turn or during it.</summary>
    [TestCase("outer", null, WGBoardingPhase.Cutting, 50)]
    [TestCase("outer", "WallReinforced", WGBoardingPhase.Cutting, 63)]
    [TestCase("outer", "AirlockShuttle", WGBoardingPhase.None, 0)]
    [TestCase("inner", null, WGBoardingPhase.Open, 0)]
    [TestCase("inner", "WallReinforced", WGBoardingPhase.Cutting, 63)]
    [TestCase("inner", "AirlockShuttle", WGBoardingPhase.None, 0)]
    [TestCase("inner", "Autolathe", WGBoardingPhase.None, 0)]
    [TestCase("inner", "WallPlastitaniumIndestructible", WGBoardingPhase.None, 0)]
    [TestCase("inner early", null, WGBoardingPhase.Open, 0)]
    [TestCase("inner early", "Autolathe", WGBoardingPhase.None, 0)]
    public async Task AWallChangesMeanwhile(string which, string? becomes, WGBoardingPhase phase, int seconds)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var scene = await Build(pair, second: "WallSolid");
        var comp = scene.Tube.Comp1;
        if (which == "inner")
        {
            await CutOuter(pair, scene);
        }
        else
        {
            await Latch(pair, scene);
            await pair.RunSeconds(5);
        }

        var tile = which == "outer" ? Wall : Inside;
        await server.WaitPost(() =>
        {
            entMan.DeleteEntity(WallsOn(entMan, scene.Other, tile).Single());
            if (becomes != null)
                entMan.SpawnAttachedTo(becomes, At(scene.Other, tile));
            if (which == "inner early")
                comp.Done = comp.First;
        });
        await pair.RunSeconds(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(comp.Phase, Is.EqualTo(phase));
            Assert.That(scene.Tube.Comp2.Torn, Is.False);
            if (phase == WGBoardingPhase.Cutting)
            {
                Assert.That(comp.Need.TotalSeconds, Is.EqualTo(seconds).Within(1));
                Assert.That(comp.Through, Is.EqualTo(which == "inner" || becomes == null ? 1 : 0));
                Assert.That(comp.Done, Is.GreaterThanOrEqualTo(comp.Through == 1 ? comp.First : TimeSpan.FromSeconds(1)), "Work already done is lost.");
            }
            else if (phase == WGBoardingPhase.None)
            {
                Assert.That(entMan.EntityQuery<WGBoardingMarkComponent>(true), Is.Empty);
                Assert.That(WallsOn(entMan, scene.Other, tile), Is.Not.Empty, "It took what it can't cut.");
                Assert.That(entMan.HasComponent<WGBoardingRestComponent>(scene.Other), Is.True);
            }
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>In a safe zone it is refused, and the station takes the attempt for an attack.</summary>
    [Test]
    public async Task AnAttemptInASafeZoneIsAnOffence()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var scene = await Build(pair);
        await server.WaitAssertion(() =>
        {
            var map = entMan.GetComponent<TransformComponent>(scene.Ship.Grid).MapID;
            var station = server.System<SharedMapSystem>().CreateGridEntity(map);
            server.System<SharedMapSystem>().SetTile(station.Owner, station.Comp, Vector2i.Zero, new Tile(1));
            server.System<SharedTransformSystem>().SetWorldPosition(station, new Vector2(100, 140));
            entMan.AddComponent(station, new WGSafeZoneComponent { Radius = 100f });
            entMan.EnsureComponent<ShipOwnershipComponent>(scene.Ship.Grid);

            Assert.That(server.System<WGBoardingTubeSystem>().TryLatch(scene.Tube), Is.False);
            Assert.That(server.System<WGSafeZoneSystem>().IsWarned(scene.Ship.Grid), Is.True, "The station lets the attempt pass.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Ships and tubes that go, and hulls that are cut in two, leave no grip, pin or alarm behind.</summary>
    [TestCase("target", false)]
    [TestCase("target", true)]
    [TestCase("tube", false)]
    [TestCase("tube", true)]
    [TestCase("own", true)]
    [TestCase("split", true)]
    [TestCase("tile", true)]
    [TestCase("saved", true)]
    [TestCase("broken up", false)]
    [TestCase("own jumps", true)]
    public async Task LosingEitherEndIsCleanedUp(string what, bool open)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var scene = await Build(pair);
        if (open)
            await CutThrough(pair, scene);
        else
            await Latch(pair, scene);

        await server.WaitPost(() =>
        {
            var maps = server.System<SharedMapSystem>();
            switch (what)
            {
                case "target":
                    entMan.DeleteEntity(scene.Other);
                    break;
                case "tube":
                    entMan.DeleteEntity(scene.Tube);
                    break;
                case "own":
                    entMan.DeleteEntity(scene.Ship.Grid);
                    break;
                case "saved":
                    Assert.That(server.System<ShipyardSystem>().TrySaveShip(scene.Ship.Grid, out var data), Is.True);
                    Assert.That(data, Does.Not.Contain("WGBoardingTubeHead").And.Not.Contain("WGDockingTubeSection"));
                    break;
                case "broken up":
                    server.System<WGDockingTubeSystem>().TearAll(scene.Ship.Grid);
                    break;
                case "own jumps":
                    server.System<ShuttleSystem>().FTLToCoordinates(scene.Ship.Grid, entMan.GetComponent<ShuttleComponent>(scene.Ship.Grid),
                        new EntityCoordinates(entMan.GetComponent<TransformComponent>(scene.Ship.Grid).MapUid!.Value, new Vector2(3000, 3000)), Angle.Zero, 8f, 30f);
                    break;
                case "tile":
                    maps.SetTile(scene.Other, Wall, Tile.Empty);
                    break;
                case "split":
                    maps.SetTiles(scene.Other.Owner, scene.Other.Comp, Enumerable.Range(0, 7).Select(x => (new Vector2i(x, 4), Tile.Empty)).ToList());
                    break;
            }
        });
        await pair.RunSeconds(10);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityQuery<WGBoardingMarkComponent>(true), what == "split" && scene.Tube.Comp1.Phase == WGBoardingPhase.Open ? Has.Exactly(1).Items : Is.Empty);
            if (what is not ("tube" or "own" or "split"))
                Assert.That(scene.Tube.Comp1.Phase, Is.EqualTo(WGBoardingPhase.None));
            if (what is "own jumps")
                Assert.That(entMan.HasComponent<FTLComponent>(scene.Other), Is.False, "The other ship was carried along.");
            if (what is not ("target" or "split"))
                Assert.That(entMan.TryGetComponent<JointComponent>(scene.Other, out var joints) && joints.JointCount > 0, Is.False);
            AssertNoLeftovers(server);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A second tube finds the ship taken, and left alone for a while once the first has let go.</summary>
    [Test]
    public async Task OneTubeAtATimeAndThenARest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var scene = await Build(pair);
        await CutThrough(pair, scene);

        // From the other side: its passage goes north and ends a little under the ship's stern.
        var map = entMan.GetComponent<TransformComponent>(scene.Other).MapID;
        var bottom = Vector2.Zero;
        await server.WaitPost(() => bottom = Vector2.Transform(Vector2.Zero, server.System<SharedTransformSystem>().GetWorldMatrix(scene.Other)));
        var second = await MakeShip(pair, map, bottom - new Vector2(0, 11.6f), Angle.Zero, Direction.North, air: false, proto: "WGBoardingTube");
        await Extend(pair, second);
        Entity<WGBoardingTubeComponent, WGDockingTubeComponent> tube = default;
        await server.WaitAssertion(() =>
        {
            var boarding = server.System<WGBoardingTubeSystem>();
            tube = (second.Tube, entMan.GetComponent<WGBoardingTubeComponent>(second.Tube), second.Tube.Comp);
            Assert.That(boarding.TryLatch(tube), Is.False, "Two tubes hold one ship.");
            boarding.LetGo(scene.Tube);
            Assert.That(boarding.TryLatch(tube), Is.False, "The next one bites at once.");
        });
        await pair.RunSeconds(13);
        await server.WaitAssertion(() => Assert.That(server.System<WGBoardingTubeSystem>().TryLatch(tube), Is.False, "It has less than 15 seconds of rest."));
        await pair.RunSeconds(3);
        await server.WaitAssertion(() => Assert.That(server.System<WGBoardingTubeSystem>().TryLatch(tube), Is.True, "It rests for longer than 15 seconds."));
        await pair.CleanReturnAsync();
    }

    /// <summary>The Filthy Grail's market lists it, and no other uplink with the same categories does.</summary>
    [Test]
    public async Task OnlyTheGrailSellsIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var listing = server.ProtoMan.Index<ListingPrototype>("WGHollowBoardingTube");
            var condition = listing.Conditions!.OfType<WGHollowOnlyCondition>().Single();
            var buyer = entMan.Spawn(null, MapCoordinates.Nullspace);
            foreach (var (id, sells) in new[] { ("WGHollowVendor", true), ("VendingMachineSyndieContraband", false) })
            {
                var vendor = entMan.Spawn(id, MapCoordinates.Nullspace);
                Assert.That(entMan.GetComponent<StoreComponent>(vendor).Categories.Overlaps(listing.Categories), Is.True, id);
                Assert.That(condition.Condition(new ListingConditionArgs(buyer, vendor, listing, entMan)), Is.EqualTo(sells), id);
                entMan.DeleteEntity(vendor);
            }

            entMan.DeleteEntity(buyer);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Someone walks from the passage through the hole into the other ship. A shield stops none of it, neither one that both
    /// ships had up before the passage went out, nor one raised while the gap closes.
    /// </summary>
    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    public async Task BoardersCanWalkThrough(bool before, bool during)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var scene = await Build(pair, skew: 5f, aside: 0.2f, shield: before);
        Assert.That(scene.Tube.Comp2.Sections, Has.Count.EqualTo(4), "The passage stopped short.");
        await Latch(pair, scene);
        if (during)
            await RaiseShield(pair, scene.Other);
        await FinishCut(pair, scene);
        EntityUid person = default;
        await server.WaitPost(() => person = entMan.SpawnAttachedTo("MobHuman", At(scene.Ship.Grid, new Vector2i(3, -3))));
        for (var i = 0; i < 60; i++)
        {
            await server.WaitPost(() => server.System<SharedPhysicsSystem>().SetLinearVelocity(person, new Vector2(0, -3)));
            await pair.RunTicksSync(1);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<ShipShieldedComponent>(scene.Other), Is.EqualTo(before || during), "Precondition: the shield is still up.");
            Assert.That(scene.Tube.Comp2.Torn, Is.False);
            var xform = entMan.GetComponent<TransformComponent>(person);
            Assert.That(xform.GridUid, Is.EqualTo(scene.Other.Owner), "They didn't get aboard.");
            Assert.That(xform.LocalPosition.Y, Is.LessThan(6f), "They are stuck in the hole.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Somebody's own empty ship, asleep in stasis, is woken and held awake, hears the alarm and is cut open with its air kept in.
    /// </summary>
    [Test]
    public async Task AnEmptyShipInStasisIsWokenAndCut()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var stasis = server.System<WGGridStasisSystem>();
        var scene = await Build(pair);
        EntityUid speaker = default;
        var air = 0f;
        await server.WaitPost(() =>
        {
            entMan.EnsureComponent<ShipOwnershipComponent>(scene.Other).OwnerUserId = new NetUserId(Guid.NewGuid());
            entMan.EnsureComponent<ShuttleDeedComponent>(scene.Other);
            speaker = entMan.SpawnAttachedTo("WGWallmountShipPaSpeaker", At(scene.Other, new Vector2i(1, 1)));
            WGDockingTubeTest.Power(entMan, speaker, true);
        });
        await pair.RunTicksSync(30);
        try
        {
            await server.WaitPost(() =>
            {
                air = AirIn(server, scene.Other);
                stasis.Pin(scene.Ship.Grid, "test");
                server.CfgMan.SetCVar(WGStasisCVars.Idle, 0f);
                server.CfgMan.SetCVar(WGStasisCVars.Budget, 1000f);
                server.CfgMan.SetCVar(WGStasisCVars.PlayerShips, true);
                server.CfgMan.SetCVar(WGStasisCVars.Enabled, true);
            });
            for (var i = 0; i < 3; i++)
            {
                await server.WaitPost(stasis.EvaluateNow);
                await pair.RunTicksSync(1);
            }

            await server.WaitAssertion(() =>
            {
                Assert.That(stasis.IsInStasis(scene.Other), Is.True, "Precondition: the ship sleeps.");
                Assert.That(entMan.GetComponent<MetaDataComponent>(speaker).EntityPaused, Is.True, "Precondition: what is on it is paused.");
            });
            await Latch(pair, scene);
            await server.WaitAssertion(() =>
            {
                Assert.That(stasis.IsAsleep(scene.Other), Is.False, "It is cut in its sleep.");
                Assert.That(stasis.IsPinned(scene.Other), Is.True);
                Assert.That(entMan.GetComponent<MetaDataComponent>(speaker).EntityPaused, Is.False);
                Assert.That(server.System<ShipPaSystem>().IsAlarmActive(scene.Other, "WGBoardingTube"), Is.True, "Its alarm slept through it.");
            });
            await FinishCut(pair, scene);
            await pair.RunSeconds(3);
            await server.WaitAssertion(() =>
            {
                Assert.That(stasis.IsAsleep(scene.Other), Is.False, "It falls asleep again with the tube on it.");
                Assert.That(WallsOn(entMan, scene.Other, Wall), Is.Empty);
                Assert.That(AirIn(server, scene.Other), Is.GreaterThan(air * 0.95f));
                server.System<WGBoardingTubeSystem>().LetGo(scene.Tube);
                Assert.That(stasis.IsPinned(scene.Other), Is.False, "It can never sleep again.");
            });
        }
        finally
        {
            await server.WaitPost(() => server.CfgMan.SetCVar(WGStasisCVars.Enabled, false));
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>A ship that hides, and would hide whoever docks to it, passes nothing of that on to the ship boarding it.</summary>
    [Test]
    public async Task TheBoarderKeepsItsOwnRadarFlags()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var scene = await Build(pair);
        var before = IFFFlags.None;
        await server.WaitPost(() =>
        {
            var shuttles = server.System<ShuttleSystem>();
            shuttles.AddIFFFlag(scene.Ship.Grid, IFFFlags.IsPlayerShuttle);
            shuttles.AddIFFFlag(scene.Other, IFFFlags.Hide | IFFFlags.HideLabel);
            entMan.AddComponent(scene.Other, new ApplyIFFFlagsToDockedShipsComponent { Flags = IFFFlags.Hide | IFFFlags.HideLabel });
            before = Flags(scene.Ship.Grid);
        });
        await Latch(pair, scene);
        await pair.RunSeconds(1);
        await Same("latching");
        await FinishCut(pair, scene);
        await Same("once through");
        await server.WaitPost(() => server.System<WGBoardingTubeSystem>().LetGo(scene.Tube));
        await pair.RunSeconds(2);
        await Same("after letting go");
        await pair.CleanReturnAsync();

        async Task Same(string when)
        {
            await server.WaitAssertion(() =>
            {
                Assert.That(Flags(scene.Ship.Grid), Is.EqualTo(before), when);
                Assert.That(Flags(scene.Other) & IFFFlags.Hide, Is.EqualTo(IFFFlags.Hide), $"{when}: the other ship lost its own.");
            });
        }

        IFFFlags Flags(EntityUid ship) => entMan.GetComponent<IFFComponent>(ship).Flags;
    }

    /// <summary>The tag of a new player keeps a tube off, but one that comes up during a cut doesn't throw it off.</summary>
    [Test]
    public async Task ANewPlayersTagCountsOnlyAtTheLatch()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var scene = await Build(pair);
        await Tag();
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<WGBoardingTubeSystem>().TryLatch(scene.Tube), Is.False);
            entMan.RemoveComponent<ShipOwnershipComponent>(scene.Other);
            entMan.RemoveComponent<WGNewbieShipComponent>(scene.Other);
        });
        await Latch(pair, scene);
        await Tag();
        await FinishCut(pair, scene);
        await pair.CleanReturnAsync();

        // As the tag system leaves it on the ship of a new player who is offline.
        async Task Tag()
        {
            await server.WaitPost(() =>
            {
                entMan.EnsureComponent<ShipOwnershipComponent>(scene.Other).OwnerUserId = new NetUserId(Guid.NewGuid());
                entMan.EnsureComponent<WGNewbieShipComponent>(scene.Other).OwnerTagged = true;
            });
            await pair.RunSeconds(3);
            await server.WaitAssertion(() => Assert.That(entMan.HasComponent<WGNewbieShipComponent>(scene.Other), Is.True, "Precondition: the tag stays."));
        }
    }

    /// <summary>What a client sees of the cut comes and goes with it.</summary>
    [Test]
    public async Task AClientSeesTheCutComeAndGo()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var scene = await Build(pair);
        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, server.EntMan.SpawnAttachedTo("MobHuman", At(scene.Other, new Vector2i(3, 3)))));
        await pair.RunTicksSync(30);
        await Latch(pair, scene);
        await pair.RunTicksSync(30);
        var cut = pair.ToClientUid(scene.Tube.Comp1.Mark!.Value);
        await pair.Client.WaitAssertion(() => Assert.That(pair.Client.EntMan.EntityExists(cut), Is.True, "The client doesn't see the cut."));
        await FinishCut(pair, scene);
        await pair.RunTicksSync(30);
        var collar = pair.ToClientUid(scene.Tube.Comp1.Mark!.Value);
        await pair.Client.WaitAssertion(() =>
        {
            Assert.That(pair.Client.EntMan.EntityExists(cut), Is.False);
            Assert.That(pair.Client.EntMan.EntityExists(collar), Is.True, "The client doesn't see the collar.");
        });
        await server.WaitPost(() => server.System<WGBoardingTubeSystem>().LetGo(scene.Tube));
        await pair.RunTicksSync(30);
        await pair.Client.WaitAssertion(() => Assert.That(pair.Client.EntMan.EntityExists(collar), Is.False));
        await pair.CleanReturnAsync();
    }
}
