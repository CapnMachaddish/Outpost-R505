#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Tugs;
using Content.Server.Shuttles.Components;
using Content.Shared._WG.Tugs;
using Content.Shared._WG.Vehicles.Base;
using Content.Shared._WG.Vehicles.Grid.Components;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared._WG.Vehicles.Core;
using Content.Shared.Damage;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Stunnable;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Verbs;
using Robust.Shared.Localization;
using Robust.Shared.Timing;
using System.Linq;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;

namespace Content.IntegrationTests.Tests._WG.Tugs;

/// <summary>A rider drives a luggage tug that tows trolleys along its path, and crates strap onto the trolleys.</summary>
[TestFixture]
public sealed class LuggageTugTest
{
    private const float StartX = 4.5f;
    private const float StartY = 20.5f;

    private sealed class Rig
    {
        public required TestMapData Map;
        public EntityUid Tug;
        public EntityUid Driver;
        public readonly List<EntityUid> Trolleys = new();
    }

    /// <summary>An open plating floor with the tug facing south and six trolleys lined up north of it.</summary>
    private static async Task<Rig> Build(TestPair pair)
    {
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var rig = new Rig { Map = map };

        await server.WaitPost(() =>
        {
            var entMan = server.EntMan;
            var maps = server.System<SharedMapSystem>();
            var plating = server.Resolve<ITileDefinitionManager>()["Plating"].TileId;

            for (var x = -10; x < 20; x++)
            {
                for (var y = -15; y < 30; y++)
                {
                    maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), new Tile(plating));
                }
            }

            rig.Tug = entMan.SpawnAttachedTo("WGLuggageTug", new EntityCoordinates(map.Grid.Owner, StartX, StartY));
            rig.Driver = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid.Owner, StartX, StartY));
            // The test map has no air; the rider's health is about the tug, not the vacuum.
            entMan.RemoveComponent<Content.Server.Atmos.Components.BarotraumaComponent>(rig.Driver);
            entMan.RemoveComponent<Content.Server.Body.Components.RespiratorComponent>(rig.Driver);

            for (var i = 1; i <= 6; i++)
            {
                rig.Trolleys.Add(entMan.SpawnAttachedTo("WGLuggageTrolley", new EntityCoordinates(map.Grid.Owner, StartX, StartY + i)));
            }
        });
        await server.WaitRunTicks(5);

        return rig;
    }

    private static Entity<WGTugComponent> Tug(TestPair pair, Rig rig)
    {
        return (rig.Tug, pair.Server.EntMan.GetComponent<WGTugComponent>(rig.Tug));
    }

    private static Entity<WGTugTrolleyComponent> Trolley(TestPair pair, EntityUid uid)
    {
        return (uid, pair.Server.EntMan.GetComponent<WGTugTrolleyComponent>(uid));
    }

    private static Vector2 Local(TestPair pair, EntityUid uid)
    {
        return pair.Server.EntMan.GetComponent<TransformComponent>(uid).LocalPosition;
    }

    /// <summary>Buckling in makes the rider the operator; unbuckling clears it.</summary>
    [Test]
    public async Task BucklingInTakesTheWheel()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Build(pair);
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var buckle = server.System<SharedBuckleSystem>();
            Assert.That(buckle.TryBuckle(rig.Driver, rig.Driver, rig.Tug), Is.True, "The rider could not buckle in.");
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<BuckleComponent>(rig.Driver).BuckledTo, Is.EqualTo(rig.Tug), "The rider fell off.");
            Assert.That(entMan.GetComponent<RMCVehicleComponent>(rig.Tug).Operator, Is.EqualTo(rig.Driver));
            Assert.That(entMan.HasComponent<GridVehicleOperatorComponent>(rig.Driver), Is.True);
        });

        // Buckling has a short cooldown before you can get up.
        await server.WaitRunTicks(90);
        await server.WaitAssertion(() =>
        {
            var buckle = server.System<SharedBuckleSystem>();
            Assert.That(buckle.TryUnbuckle(rig.Driver, rig.Driver), Is.True, "The rider could not unbuckle.");
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<RMCVehicleComponent>(rig.Tug).Operator, Is.Null);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Five trolleys couple in a row, a sixth is refused, and each one slows the tug.</summary>
    [Test]
    public async Task CouplesUpToFiveTrolleys()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Build(pair);
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var tugs = server.System<WGTugSystem>();
            var mover = entMan.GetComponent<GridVehicleMoverComponent>(rig.Tug);
            var baseSpeed = mover.MaxSpeed;

            for (var i = 0; i < 5; i++)
            {
                Assert.That(tugs.TryCouple(Tug(pair, rig), Trolley(pair, rig.Trolleys[i])), Is.True, $"Trolley {i + 1} did not couple.");
            }

            using (Assert.EnterMultipleScope())
            {
                Assert.That(tugs.TryCouple(Tug(pair, rig), Trolley(pair, rig.Trolleys[5])), Is.False, "A sixth trolley coupled.");
                Assert.That(Tug(pair, rig).Comp.Trolleys, Has.Count.EqualTo(5));
                Assert.That(mover.MaxSpeed, Is.LessThan(baseSpeed), "Towing did not slow the tug.");
            }

            // Uncoupling the third car drops it and the two behind.
            Assert.That(tugs.TryUncouple(Trolley(pair, rig.Trolleys[2])), Is.True);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Tug(pair, rig).Comp.Trolleys, Is.EqualTo(new[] { rig.Trolleys[0], rig.Trolleys[1] }));
                Assert.That(Trolley(pair, rig.Trolleys[4]).Comp.Tug, Is.Null);

                var released = entMan.GetComponent<PhysicsComponent>(rig.Trolleys[2]);
                Assert.That(released.BodyType, Is.EqualTo(BodyType.Dynamic), "A released trolley stayed kinematic.");
                Assert.That(released.CanCollide, Is.True, "A released trolley stayed non-colliding.");
                Assert.That(Trolley(pair, rig.Trolleys[2]).Comp.Towed, Is.False);

                var towed = entMan.GetComponent<PhysicsComponent>(rig.Trolleys[1]);
                Assert.That(towed.BodyType, Is.EqualTo(BodyType.Kinematic), "A towed trolley is not kinematic.");
                Assert.That(towed.CanCollide, Is.False, "A towed trolley still collides.");
                Assert.That(Trolley(pair, rig.Trolleys[1]).Comp.Towed, Is.True);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The rider is still in the seat, unhurt, standing, and not counted as run over by their own tug.</summary>
    private static void AssertRiderUnharmed(TestPair pair, Rig rig)
    {
        var entMan = pair.Server.EntMan;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(entMan.GetComponent<BuckleComponent>(rig.Driver).BuckledTo, Is.EqualTo(rig.Tug), "The rider fell off while driving.");
            Assert.That(entMan.GetComponent<DamageableComponent>(rig.Driver).TotalDamage.Value, Is.Zero, "The tug hurt its own rider.");
            Assert.That(entMan.HasComponent<VehicleRunoverComponent>(rig.Driver), Is.False, "The tug ran over its own rider.");
            Assert.That(entMan.HasComponent<KnockedDownComponent>(rig.Driver), Is.False, "The rider was knocked down.");
            var seat = entMan.GetComponent<StrapComponent>(rig.Tug).BuckleOffset;
            Assert.That((Local(pair, rig.Driver) - seat).Length(), Is.LessThan(0.05f), "The rider was shoved off the seat.");
        }
    }

    private static async Task Ride(TestPair pair, Rig rig)
    {
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<SharedBuckleSystem>().TryBuckle(rig.Driver, rig.Driver, rig.Tug), Is.True);
        });
        await server.WaitRunTicks(2);
    }

    /// <summary>Driving over a bystander, the rider is neither hurt nor shoved off the seat.</summary>
    // The tug no longer smashes what it hits (#1730), so a crate would stop it; NonSmashingVehicleStopsTest covers that.
    [Test]
    public async Task TheTugNeverHurtsItsOwnRider()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Build(pair);
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitPost(() =>
        {
            entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(rig.Map.Grid.Owner, StartX, StartY - 6f));
        });
        await Ride(pair, rig);

        await server.WaitPost(() => entMan.GetComponent<InputMoverComponent>(rig.Driver).HeldMoveButtons = MoveButtons.Up);
        await server.WaitRunTicks(240);

        await server.WaitAssertion(() =>
        {
            Assert.That(Local(pair, rig.Tug).Y, Is.LessThan(StartY - 6f), "The tug was stopped on its way.");
            AssertRiderUnharmed(pair, rig);
        });

        // Getting off puts the rider on free floor beside the tug, not inside its body.
        await server.WaitPost(() => entMan.GetComponent<InputMoverComponent>(rig.Driver).HeldMoveButtons = MoveButtons.None);
        await server.WaitRunTicks(120);
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<SharedBuckleSystem>().TryUnbuckle(rig.Driver, rig.Driver), Is.True);
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            var gap = (Local(pair, rig.Driver) - Local(pair, rig.Tug)).Length();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(entMan.GetComponent<TransformComponent>(rig.Driver).ParentUid, Is.EqualTo(rig.Map.Grid.Owner));
                Assert.That(gap, Is.GreaterThan(0.6f).And.LessThan(2f), "The rider did not get off onto the floor beside the tug.");
                Assert.That(entMan.HasComponent<KnockedDownComponent>(rig.Driver), Is.False, "Dismounting knocked the rider down.");
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Backing up past the start of the trail keeps the trolley behind the tug, and a wall behind the train stops it.</summary>
    [Test]
    public async Task ReversingKeepsTheTrainBehind()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Build(pair);
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitPost(() =>
        {
            // A wall across the grid five tiles behind the tug.
            for (var x = -10; x < 20; x++)
                entMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(rig.Map.Grid.Owner, x + 0.5f, StartY + 5f));
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<WGTugSystem>().TryCouple(Tug(pair, rig), Trolley(pair, rig.Trolleys[0])), Is.True);
        });
        await Ride(pair, rig);

        // The tug faces south, so Down reverses it up the grid, past the one point its trail holds.
        await server.WaitPost(() => entMan.GetComponent<InputMoverComponent>(rig.Driver).HeldMoveButtons = MoveButtons.Down);
        await server.WaitRunTicks(240);

        await server.WaitAssertion(() =>
        {
            var tug = Local(pair, rig.Tug);
            var car = Local(pair, rig.Trolleys[0]);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(tug.Y, Is.GreaterThan(StartY + 1.5f), "The tug did not back up.");
                Assert.That(car.Y - tug.Y, Is.EqualTo(Tug(pair, rig).Comp.HitchDistance).Within(0.15f), "Reversing moved the trolley off its spacing behind the tug.");
                Assert.That(car.X, Is.EqualTo(tug.X).Within(0.2f));
                Assert.That(car.Y, Is.LessThan(StartY + 4.6f), "The trolley was pushed into the wall.");
                Assert.That(Tug(pair, rig).Comp.Trolleys, Has.Count.EqualTo(1), "The train came apart while reversing.");
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A trolley beside the tug, or across its line, cannot be coupled.</summary>
    [Test]
    public async Task OnlyATrolleyBehindTheTugCouples()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Build(pair);
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var tugs = server.System<WGTugSystem>();
            var beside = entMan.SpawnAttachedTo("WGLuggageTrolley", new EntityCoordinates(rig.Map.Grid.Owner, StartX + 1f, StartY));
            var inFront = entMan.SpawnAttachedTo("WGLuggageTrolley", new EntityCoordinates(rig.Map.Grid.Owner, StartX, StartY - 1f));
            var askew = entMan.SpawnAttachedTo("WGLuggageTrolley", new EntityCoordinates(rig.Map.Grid.Owner, StartX + 0.8f, StartY + 1f));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(tugs.TryCouple(Tug(pair, rig), Trolley(pair, beside)), Is.False, "A trolley beside the tug coupled.");
                Assert.That(tugs.TryCouple(Tug(pair, rig), Trolley(pair, inFront)), Is.False, "A trolley in front of the tug coupled.");
                Assert.That(tugs.TryCouple(Tug(pair, rig), Trolley(pair, askew)), Is.False, "A trolley off the tug's line coupled.");
                Assert.That(tugs.TryCouple(Tug(pair, rig), Trolley(pair, rig.Trolleys[0])), Is.True, "The trolley right behind did not couple.");
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Driving pulls the train along the tug's path at its spacing, and leaving the grid drops it.</summary>
    [Test]
    public async Task TrainFollowsTheTug()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Build(pair);
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var tugs = server.System<WGTugSystem>();
            for (var i = 0; i < 3; i++)
            {
                Assert.That(tugs.TryCouple(Tug(pair, rig), Trolley(pair, rig.Trolleys[i])), Is.True);
            }

            Assert.That(server.System<SharedBuckleSystem>().TryBuckle(rig.Driver, rig.Driver, rig.Tug), Is.True);
        });
        await server.WaitRunTicks(2);

        // The tug faces south, so forward drives it down the grid.
        await server.WaitPost(() => entMan.GetComponent<InputMoverComponent>(rig.Driver).HeldMoveButtons = MoveButtons.Up);
        await server.WaitRunTicks(150);

        await server.WaitAssertion(() =>
        {
            var tug = Local(pair, rig.Tug);
            Assert.That(tug.Y, Is.LessThan(StartY - 3f), "The tug barely moved.");
            AssertRiderUnharmed(pair, rig);

            for (var i = 0; i < 3; i++)
            {
                var car = Local(pair, rig.Trolleys[i]);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(car.X, Is.EqualTo(tug.X).Within(0.2f), $"Trolley {i + 1} left the path.");
                    Assert.That(car.Y - tug.Y, Is.EqualTo(WGTugTrail.Distance(Tug(pair, rig).Comp, i)).Within(0.15f), $"Trolley {i + 1} is not at its spacing.");
                }
            }
        });

        await server.WaitPost(() =>
        {
            entMan.GetComponent<InputMoverComponent>(rig.Driver).HeldMoveButtons = MoveButtons.None;
            var xform = entMan.System<SharedTransformSystem>();
            xform.SetCoordinates(rig.Tug, new EntityCoordinates(rig.Map.MapUid, new Vector2(100f, 100f)));
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(Tug(pair, rig).Comp.Trolleys, Is.Empty, "The train stayed coupled to a tug that left its grid.");
            Assert.That(Trolley(pair, rig.Trolleys[0]).Comp.Tug, Is.Null);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A tug that drives onto a grid docked to its own keeps its train, and the cars follow it across onto that grid;
    /// once the grids are undocked, changing grid drops the train again.
    /// </summary>
    [Test]
    public async Task TrainFollowsTheTugOntoADockedGrid()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Build(pair);
        var server = pair.Server;
        var entMan = server.EntMan;
        var xforms = server.System<SharedTransformSystem>();
        EntityUid dock = default, otherDock = default;
        Entity<MapGridComponent> other = default;

        await server.WaitAssertion(() =>
        {
            var maps = server.System<SharedMapSystem>();
            var plating = server.Resolve<ITileDefinitionManager>()["Plating"].TileId;
            var home = rig.Map.Grid.Owner;

            // A second deck south of the first, one empty row between them, its rows 0 to 39 running up to that gap.
            other = maps.CreateGridEntity(rig.Map.MapId);
            for (var x = -10; x < 20; x++)
            {
                for (var y = 0; y < 40; y++)
                {
                    maps.SetTile(other.Owner, other.Comp, new Vector2i(x, y), new Tile(plating));
                }
            }

            xforms.SetWorldPositionRotation(other.Owner, xforms.GetWorldPosition(home) + new Vector2(0f, -56f), xforms.GetWorldRotation(home));

            dock = entMan.SpawnAttachedTo(null, new EntityCoordinates(home, StartX, -14.5f));
            otherDock = entMan.SpawnAttachedTo(null, new EntityCoordinates(other.Owner, StartX, 39.5f));
            entMan.AddComponent<DockingComponent>(dock).DockedWith = otherDock;
            entMan.AddComponent<DockingComponent>(otherDock).DockedWith = dock;

            var tugs = server.System<WGTugSystem>();
            for (var i = 0; i < 3; i++)
            {
                Assert.That(tugs.TryCouple(Tug(pair, rig), Trolley(pair, rig.Trolleys[i])), Is.True);
            }
        });
        await Ride(pair, rig);

        // The tug crosses onto the docked deck, facing south as before.
        await server.WaitPost(() => xforms.SetCoordinates(rig.Tug, new EntityCoordinates(other.Owner, StartX, 38.5f)));
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<TransformComponent>(rig.Tug).ParentUid, Is.EqualTo(other.Owner), "Test setup: the tug is not on the docked deck.");
            Assert.That(Tug(pair, rig).Comp.Trolleys, Has.Count.EqualTo(3), "The train came off a tug that drove onto a docked grid.");
            Assert.That(Tug(pair, rig).Comp.TrailGrid, Is.EqualTo(other.Owner), "The trail was not carried onto the docked grid.");
        });

        await server.WaitPost(() => entMan.GetComponent<InputMoverComponent>(rig.Driver).HeldMoveButtons = MoveButtons.Up);
        await server.WaitRunTicks(150);

        await server.WaitAssertion(() =>
        {
            var tug = Local(pair, rig.Tug);
            Assert.That(tug.Y, Is.LessThan(38.5f - 3f), "The tug barely moved on the docked deck.");
            Assert.That(Tug(pair, rig).Comp.Trolleys, Has.Count.EqualTo(3), "The train came apart on the docked deck.");

            for (var i = 0; i < 3; i++)
            {
                var car = Local(pair, rig.Trolleys[i]);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(entMan.GetComponent<TransformComponent>(rig.Trolleys[i]).ParentUid, Is.EqualTo(other.Owner), $"Trolley {i + 1} did not follow onto the docked grid.");
                    Assert.That(car.X, Is.EqualTo(tug.X).Within(0.2f), $"Trolley {i + 1} left the path.");
                    Assert.That(car.Y - tug.Y, Is.EqualTo(WGTugTrail.Distance(Tug(pair, rig).Comp, i)).Within(0.15f), $"Trolley {i + 1} is not at its spacing.");
                }
            }
        });

        // Undocked, driving back onto the first deck is a grid change like any other.
        await server.WaitPost(() =>
        {
            entMan.GetComponent<InputMoverComponent>(rig.Driver).HeldMoveButtons = MoveButtons.None;
            entMan.GetComponent<DockingComponent>(dock).DockedWith = null;
            entMan.GetComponent<DockingComponent>(otherDock).DockedWith = null;
            xforms.SetCoordinates(rig.Tug, new EntityCoordinates(rig.Map.Grid.Owner, StartX, 0.5f));
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(Tug(pair, rig).Comp.Trolleys, Is.Empty, "The train stayed coupled to a tug that drove onto an undocked grid.");
            Assert.That(Trolley(pair, rig.Trolleys[0]).Comp.Tug, Is.Null);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Re-laying a trail onto a docked grid turned half a turn from the first keeps every point, and the tail's heading,
    /// where they are in the world, with the matrix the tug system builds (old grid's world matrix, then the new one's
    /// inverse).
    /// </summary>
    [Test]
    public void TrailReframesOntoARotatedGrid()
    {
        var from = Matrix3x2.CreateRotation(0.3f) * Matrix3x2.CreateTranslation(10f, -4f);
        var to = Matrix3x2.CreateRotation(0.3f + MathF.PI) * Matrix3x2.CreateTranslation(-6f, 21f);
        Assert.That(Matrix3x2.Invert(to, out var toInverse), Is.True);

        var trail = new List<Vector2> { new(1f, 2f), new(1f, 5f), new(3.5f, 5f) };
        var world = trail.Select(point => Vector2.Transform(point, from)).ToList();
        var tail = new Vector2(0f, -1f);
        var tailWorld = Vector2.TransformNormal(tail, from);

        WGTugTrail.Reframe(trail, from * toInverse, ref tail);

        using (Assert.EnterMultipleScope())
        {
            for (var i = 0; i < trail.Count; i++)
            {
                var back = Vector2.Transform(trail[i], to);
                Assert.That(Vector2.Distance(back, world[i]), Is.LessThan(0.001f), $"Trail point {i} moved in the world.");
            }

            Assert.That(Vector2.Distance(Vector2.TransformNormal(tail, to), tailWorld), Is.LessThan(0.001f),
                "The tail's heading turned in the world.");
        }
    }

    /// <summary>A car whose place on the trail is inside a wall holds where it is, and moves on once the way is clear.</summary>
    [Test]
    public async Task ACarIsNeverPlacedInAWall()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Build(pair);
        var server = pair.Server;
        var entMan = server.EntMan;
        EntityUid wall = default;
        var start = new Vector2(StartX, StartY + 1f);

        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<WGTugSystem>().TryCouple(Tug(pair, rig), Trolley(pair, rig.Trolleys[0])), Is.True);

            // A trail running east from the tug, with a wall on the tile the first car would be put on.
            var tug = Tug(pair, rig);
            tug.Comp.Trail.Clear();
            tug.Comp.Trail.Add(new Vector2(StartX + 2f, StartY));
            tug.Comp.Trail.Add(Local(pair, rig.Tug));
            wall = entMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(rig.Map.Grid.Owner, StartX + 1f, StartY));
        });
        await server.WaitRunTicks(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(Tug(pair, rig).Comp.Trolleys, Has.Count.EqualTo(1), "Test setup: the trolley came uncoupled.");
            Assert.That((Local(pair, rig.Trolleys[0]) - start).Length(), Is.LessThan(0.05f), "The trolley was put inside the wall.");
            entMan.DeleteEntity(wall);
        });
        await server.WaitRunTicks(3);

        await server.WaitAssertion(() =>
        {
            var expected = Local(pair, rig.Tug) + new Vector2(Tug(pair, rig).Comp.HitchDistance, 0f);
            Assert.That((Local(pair, rig.Trolleys[0]) - expected).Length(), Is.LessThan(0.15f), "The trolley did not move on once the wall was gone.");
        });

        await pair.CleanReturnAsync();
    }

    private static Verb? FindVerb(TestPair pair, EntityUid target, EntityUid user, string key)
    {
        var server = pair.Server;
        var text = server.ResolveDependency<ILocalizationManager>().GetString(key);
        return server.System<SharedVerbSystem>().GetLocalVerbs(target, user, typeof(AlternativeVerb), force: true).FirstOrDefault(v => v.Text == text);
    }

    private static int Ticks(TestPair pair, double seconds) => (int) Math.Ceiling(seconds * pair.Server.Timing.TickRate);

    /// <summary>Strapping a crate on and off goes through the verbs and their do-afters: not from too far, and not while the train moves.</summary>
    [Test]
    public async Task CargoVerbsNeedReachAndAStoppedTrain()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Build(pair);
        var server = pair.Server;
        var entMan = server.EntMan;
        var trolleyUid = rig.Trolleys[0];
        EntityUid user = default, crate = default;

        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<WGTugSystem>().TryCouple(Tug(pair, rig), Trolley(pair, trolleyUid)), Is.True);
            user = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(rig.Map.Grid.Owner, StartX + 1f, StartY + 1f));
            crate = entMan.SpawnAttachedTo("CrateGeneric", new EntityCoordinates(rig.Map.Grid.Owner, StartX + 1f, StartY + 2f));
            entMan.RemoveComponent<Content.Server.Atmos.Components.BarotraumaComponent>(user);
            entMan.RemoveComponent<Content.Server.Body.Components.RespiratorComponent>(user);
        });
        await server.WaitRunTicks(2);

        // Too far away, no verb; pulling the crate next to the trolley, the verb is offered.
        await server.WaitAssertion(() =>
        {
            server.System<SharedTransformSystem>().SetCoordinates(user, new EntityCoordinates(rig.Map.Grid.Owner, StartX + 4f, StartY + 1f));
            server.System<SharedTransformSystem>().SetCoordinates(crate, new EntityCoordinates(rig.Map.Grid.Owner, StartX + 4f, StartY + 2f));
            Assert.That(server.System<PullingSystem>().TryStartPull(user, crate), Is.True, "Test setup: the user could not pull the crate.");
            Assert.That(FindVerb(pair, trolleyUid, user, "wg-trolley-verb-load"), Is.Null, "A crate was offered for strapping from too far away.");

            server.System<SharedTransformSystem>().SetCoordinates(user, new EntityCoordinates(rig.Map.Grid.Owner, StartX + 1f, StartY + 1f));
            server.System<SharedTransformSystem>().SetCoordinates(crate, new EntityCoordinates(rig.Map.Grid.Owner, StartX + 1f, StartY + 2f));
            if (!entMan.GetComponent<PullerComponent>(user).Pulling.HasValue)
                Assert.That(server.System<PullingSystem>().TryStartPull(user, crate), Is.True, "Test setup: the user could not pull the crate again.");
            var load = FindVerb(pair, trolleyUid, user, "wg-trolley-verb-load");
            Assert.That(load, Is.Not.Null, "The pulled crate was not offered for strapping.");
            server.System<SharedVerbSystem>().ExecuteVerb(load!, user, trolleyUid, forced: true);
        });

        // The train sets off before the do-after ends: the crate stays loose.
        await Ride(pair, rig);
        await server.WaitPost(() => entMan.GetComponent<InputMoverComponent>(rig.Driver).HeldMoveButtons = MoveButtons.Up);
        await server.WaitRunTicks(Ticks(pair, 2.5));
        // Without a parking brake the tug coasts a good while before it rests.
        await server.WaitPost(() => entMan.GetComponent<InputMoverComponent>(rig.Driver).HeldMoveButtons = MoveButtons.None);
        await server.WaitRunTicks(Ticks(pair, 8));

        await server.WaitAssertion(() =>
        {
            Assert.That(Trolley(pair, trolleyUid).Comp.Cargo!.ContainedEntity, Is.Null, "A crate was strapped onto a moving train.");
            var mover = entMan.GetComponent<GridVehicleMoverComponent>(rig.Tug);
            Assert.That(mover.IsMoving || MathF.Abs(mover.CurrentSpeed) > 0.05f, Is.False, "Test setup: the tug is still rolling.");

            // Stopped again: bring the crate alongside and strap it on through the do-after.
            var trolleyPos = Local(pair, trolleyUid);
            server.System<SharedTransformSystem>().SetCoordinates(user, new EntityCoordinates(rig.Map.Grid.Owner, trolleyPos + new Vector2(1f, 0f)));
            server.System<SharedTransformSystem>().SetCoordinates(crate, new EntityCoordinates(rig.Map.Grid.Owner, trolleyPos + new Vector2(1f, 1f)));
            if (!entMan.GetComponent<PullerComponent>(user).Pulling.HasValue)
                Assert.That(server.System<PullingSystem>().TryStartPull(user, crate), Is.True, "Test setup: the user could not pull the crate again.");
            var load = FindVerb(pair, trolleyUid, user, "wg-trolley-verb-load");
            Assert.That(load, Is.Not.Null, "The crate was not offered for strapping once the train stopped.");
            server.System<SharedVerbSystem>().ExecuteVerb(load!, user, trolleyUid, forced: true);
        });
        await server.WaitRunTicks(Ticks(pair, 2.5));

        await server.WaitAssertion(() =>
        {
            Assert.That(Trolley(pair, trolleyUid).Comp.Cargo!.ContainedEntity, Is.EqualTo(crate), "The do-after did not strap the crate on.");
            var unload = FindVerb(pair, trolleyUid, user, "wg-trolley-verb-unload");
            Assert.That(unload, Is.Not.Null, "No verb to take the crate off.");
            server.System<SharedVerbSystem>().ExecuteVerb(unload!, user, trolleyUid, forced: true);
        });
        await server.WaitRunTicks(Ticks(pair, 2.5));

        await server.WaitAssertion(() =>
        {
            Assert.That(Trolley(pair, trolleyUid).Comp.Cargo!.ContainedEntity, Is.Null, "The do-after did not take the crate off.");
            Assert.That(entMan.GetComponent<TransformComponent>(crate).ParentUid, Is.EqualTo(rig.Map.Grid.Owner));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A crate straps onto a trolley, rides with it, and comes off again.</summary>
    [Test]
    public async Task CratesStrapToTrolleys()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Build(pair);
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var tugs = server.System<WGTugSystem>();
            var trolley = Trolley(pair, rig.Trolleys[0]);
            var crate = entMan.SpawnAttachedTo("CrateGeneric", new EntityCoordinates(rig.Map.Grid.Owner, StartX + 1, StartY + 1));
            var mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(rig.Map.Grid.Owner, StartX + 1, StartY + 2));
            var locker = entMan.SpawnAttachedTo("LockerFreezer", new EntityCoordinates(rig.Map.Grid.Owner, StartX + 2, StartY + 2));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(tugs.TryLoad(trolley, mob), Is.False, "A mob was strapped on as cargo.");
                Assert.That(tugs.TryLoad(trolley, locker), Is.False, "A locker was strapped on as cargo.");
                Assert.That(tugs.TryLoad(trolley, crate), Is.True, "The crate did not strap on.");
                foreach (var (proto, i) in new[] { ("TradeGoodSupplies", 1), ("CrateTradeSecureNormal", 2), ("CrateTradeContrabandSecureUnderground", 3) })
                {
                    var trade = entMan.SpawnAttachedTo(proto, new EntityCoordinates(rig.Map.Grid.Owner, StartX + 1, StartY + 1 + i));
                    Assert.That(tugs.TryLoad(Trolley(pair, rig.Trolleys[i]), trade), Is.True, $"A {proto} did not strap on.");
                }
                Assert.That(trolley.Comp.Cargo!.ContainedEntity, Is.EqualTo(crate));
                Assert.That(entMan.GetComponent<TransformComponent>(crate).ParentUid, Is.EqualTo(trolley.Owner));
            }

            var drop = new EntityCoordinates(rig.Map.Grid.Owner, StartX + 2, StartY + 1);
            Assert.That(tugs.TryUnload(trolley, drop), Is.True);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(trolley.Comp.Cargo!.ContainedEntity, Is.Null);
                Assert.That(entMan.GetComponent<TransformComponent>(crate).ParentUid, Is.EqualTo(rig.Map.Grid.Owner));
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Clicking a trolley with a held trade good straps it on and frees both hands; other held items stay in hand.</summary>
    [Test]
    public async Task ClickingATrolleyWithAHeldCrateStrapsItOn()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Build(pair);
        var server = pair.Server;
        var entMan = server.EntMan;
        var hands = server.System<SharedHandsSystem>();
        var xforms = server.System<SharedTransformSystem>();
        var grid = rig.Map.Grid.Owner;
        EntityUid user = default, held = default, tool = default;

        await server.WaitAssertion(() =>
        {
            user = SpawnHolder(pair, new EntityCoordinates(grid, StartX + 1f, StartY + 1f));
            held = entMan.SpawnAttachedTo("TradeGoodSupplies", new EntityCoordinates(grid, StartX + 1f, StartY + 1f));
            tool = entMan.SpawnAttachedTo("Crowbar", new EntityCoordinates(grid, StartX + 1f, StartY + 1f));
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(hands.TryPickup(user, held), Is.True, "Test setup: the user could not pick up the trade good.");
            Click(pair, user, rig.Trolleys[0], held);
        });
        await server.WaitRunTicks(Ticks(pair, 2.5));

        await server.WaitAssertion(() =>
        {
            Assert.That(Trolley(pair, rig.Trolleys[0]).Comp.Cargo!.ContainedEntity, Is.EqualTo(held), "Clicking with the held trade good did not strap it on.");
            Assert.That(hands.EnumerateHeld(user).ToList(), Is.Empty, "Strapping on the trade good left something in the user's hands.");

            xforms.SetCoordinates(user, new EntityCoordinates(grid, StartX + 1f, StartY + 2f));
            Assert.That(hands.TryPickup(user, tool), Is.True, "Test setup: the user could not pick up the crowbar.");
            Click(pair, user, rig.Trolleys[1], tool);
        });
        await server.WaitRunTicks(Ticks(pair, 2.5));

        await server.WaitAssertion(() =>
        {
            Assert.That(Trolley(pair, rig.Trolleys[1]).Comp.Cargo!.ContainedEntity, Is.Null, "A crowbar was strapped on as cargo.");
            Assert.That(hands.IsHolding(user, tool), Is.True, "Clicking the trolley took the crowbar.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Clicking a trolley that already carries a crate, or one in a moving train, with a held trade good leaves it in hand.</summary>
    [Test]
    public async Task ClickingAFullOrMovingTrolleyLeavesTheHeldCrateInHand()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Build(pair);
        var server = pair.Server;
        var entMan = server.EntMan;
        var hands = server.System<SharedHandsSystem>();
        var xforms = server.System<SharedTransformSystem>();
        var tugs = server.System<WGTugSystem>();
        var grid = rig.Map.Grid.Owner;
        EntityUid user = default, held = default, loaded = default;

        await server.WaitAssertion(() =>
        {
            user = SpawnHolder(pair, new EntityCoordinates(grid, StartX + 1f, StartY + 2f));
            held = entMan.SpawnAttachedTo("TradeGoodSupplies", new EntityCoordinates(grid, StartX + 1f, StartY + 2f));
            loaded = entMan.SpawnAttachedTo("CrateGeneric", new EntityCoordinates(grid, StartX + 1f, StartY + 3f));
            Assert.That(tugs.TryLoad(Trolley(pair, rig.Trolleys[1]), loaded), Is.True, "Test setup: the crate did not strap on.");
            Assert.That(tugs.TryCouple(Tug(pair, rig), Trolley(pair, rig.Trolleys[0])), Is.True, "Test setup: the trolley did not couple.");
            Assert.That(hands.TryPickup(user, held), Is.True, "Test setup: the user could not pick up the trade good.");
            Click(pair, user, rig.Trolleys[1], held);
        });
        await server.WaitRunTicks(Ticks(pair, 2.5));

        await server.WaitAssertion(() =>
        {
            Assert.That(Trolley(pair, rig.Trolleys[1]).Comp.Cargo!.ContainedEntity, Is.EqualTo(loaded), "Clicking a full trolley replaced its crate.");
            Assert.That(hands.IsHolding(user, held), Is.True, "Clicking a full trolley took the trade good.");

            xforms.SetCoordinates(user, new EntityCoordinates(grid, StartX + 1f, StartY + 1f));
            entMan.GetComponent<GridVehicleMoverComponent>(rig.Tug).CurrentSpeed = 1f;
            Click(pair, user, rig.Trolleys[0], held);
            entMan.GetComponent<GridVehicleMoverComponent>(rig.Tug).CurrentSpeed = 0f;
        });
        await server.WaitRunTicks(Ticks(pair, 2.5));

        await server.WaitAssertion(() =>
        {
            Assert.That(Trolley(pair, rig.Trolleys[0]).Comp.Cargo!.ContainedEntity, Is.Null, "Clicking a trolley in a moving train strapped the trade good on.");
            Assert.That(hands.IsHolding(user, held), Is.True, "Clicking a trolley in a moving train took the trade good.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A trade good handed to someone else before the strapping finishes stays in their hands.</summary>
    [Test]
    public async Task HandingOffACrateMidStrapLeavesItWithTheNewHolder()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Build(pair);
        var server = pair.Server;
        var entMan = server.EntMan;
        var hands = server.System<SharedHandsSystem>();
        var grid = rig.Map.Grid.Owner;
        EntityUid user = default, other = default, held = default;

        await server.WaitAssertion(() =>
        {
            user = SpawnHolder(pair, new EntityCoordinates(grid, StartX + 1f, StartY + 1f));
            other = SpawnHolder(pair, new EntityCoordinates(grid, StartX + 1f, StartY + 2f));
            held = entMan.SpawnAttachedTo("TradeGoodSupplies", new EntityCoordinates(grid, StartX + 1f, StartY + 1f));
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(hands.TryPickup(user, held), Is.True, "Test setup: the user could not pick up the trade good.");
            Click(pair, user, rig.Trolleys[0], held);
            Assert.That(hands.TryDrop(user, held), Is.True, "Test setup: the user could not drop the trade good.");
            Assert.That(hands.TryPickup(other, held), Is.True, "Test setup: the other mob could not pick up the trade good.");
        });
        await server.WaitRunTicks(Ticks(pair, 2.5));

        await server.WaitAssertion(() =>
        {
            Assert.That(Trolley(pair, rig.Trolleys[0]).Comp.Cargo!.ContainedEntity, Is.Null, "The trade good was strapped on out of someone else's hands.");
            Assert.That(hands.IsHolding(other, held), Is.True, "The new holder lost the trade good.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Clicking a trolley with the hand dragging a crate or a trade good straps it on and ends the pull.</summary>
    [Test]
    public async Task ClickingATrolleyWithTheDraggingHandStrapsTheCrateOn()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Build(pair);
        var server = pair.Server;
        var entMan = server.EntMan;
        var xforms = server.System<SharedTransformSystem>();
        var pulling = server.System<PullingSystem>();
        var grid = rig.Map.Grid.Owner;
        EntityUid user = default, crate = default, good = default;

        await server.WaitAssertion(() =>
        {
            user = SpawnHolder(pair, new EntityCoordinates(grid, StartX + 1f, StartY + 1f));
            crate = entMan.SpawnAttachedTo("CrateGeneric", new EntityCoordinates(grid, StartX + 1f, StartY + 2f));
            good = entMan.SpawnAttachedTo("TradeGoodSupplies", new EntityCoordinates(grid, StartX + 1.5f, StartY + 3.5f));
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(pulling.TryStartPull(user, crate), Is.True, "Test setup: the user could not pull the crate.");
            Click(pair, user, rig.Trolleys[0], crate);
        });
        await server.WaitRunTicks(Ticks(pair, 2.5));

        await server.WaitAssertion(() =>
        {
            Assert.That(Trolley(pair, rig.Trolleys[0]).Comp.Cargo!.ContainedEntity, Is.EqualTo(crate), "Clicking with the pulled crate did not strap it on.");
            Assert.That(entMan.GetComponent<PullerComponent>(user).Pulling, Is.Null, "The strapped crate is still pulled.");

            xforms.SetCoordinates(user, new EntityCoordinates(grid, StartX + 1f, StartY + 3f));
            Assert.That(pulling.TryStartPull(user, good), Is.True, "Test setup: the user could not pull the trade good.");
            Click(pair, user, rig.Trolleys[2], good);
        });
        await server.WaitRunTicks(Ticks(pair, 2.5));

        await server.WaitAssertion(() =>
        {
            Assert.That(Trolley(pair, rig.Trolleys[2]).Comp.Cargo!.ContainedEntity, Is.EqualTo(good), "Clicking with the pulled trade good did not strap it on.");
            Assert.That(entMan.GetComponent<PullerComponent>(user).Pulling, Is.Null, "The strapped trade good is still pulled.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Clicking a trolley with the hand dragging something that isn't cargo straps nothing on and keeps the drag.</summary>
    [Test]
    public async Task ClickingATrolleyWhileDraggingNonCargoStrapsNothing()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Build(pair);
        var server = pair.Server;
        var entMan = server.EntMan;
        var grid = rig.Map.Grid.Owner;
        EntityUid user = default, dragged = default;

        await server.WaitAssertion(() =>
        {
            user = SpawnHolder(pair, new EntityCoordinates(grid, StartX + 1f, StartY + 1f));
            dragged = SpawnHolder(pair, new EntityCoordinates(grid, StartX + 1f, StartY + 2f));
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<PullingSystem>().TryStartPull(user, dragged), Is.True, "Test setup: the user could not pull the mob.");
            Click(pair, user, rig.Trolleys[0], dragged);
        });
        await server.WaitRunTicks(Ticks(pair, 2.5));

        await server.WaitAssertion(() =>
        {
            Assert.That(Trolley(pair, rig.Trolleys[0]).Comp.Cargo!.ContainedEntity, Is.Null, "A dragged mob was strapped on as cargo.");
            Assert.That(entMan.GetComponent<PullerComponent>(user).Pulling, Is.EqualTo(dragged), "Clicking the trolley ended the drag.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Clicking a trolley in reach while the dragged crate trails more than the cargo reach from it straps nothing on.</summary>
    [Test]
    public async Task ClickingATrolleyWithADraggedCrateTooFarFromItStrapsNothing()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Build(pair);
        var server = pair.Server;
        var entMan = server.EntMan;
        var grid = rig.Map.Grid.Owner;
        EntityUid user = default, crate = default;

        await server.WaitAssertion(() =>
        {
            user = SpawnHolder(pair, new EntityCoordinates(grid, StartX + 1f, StartY + 1f));
            crate = entMan.SpawnAttachedTo("CrateGeneric", new EntityCoordinates(grid, StartX + 2f, StartY + 1f));
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<PullingSystem>().TryStartPull(user, crate), Is.True, "Test setup: the user could not pull the crate.");
            server.System<SharedTransformSystem>().SetCoordinates(crate, new EntityCoordinates(grid, StartX + 3.5f, StartY + 1f));
            Click(pair, user, rig.Trolleys[0], crate);
        });
        await server.WaitRunTicks(Ticks(pair, 2.5));

        await server.WaitAssertion(() =>
        {
            Assert.That(Trolley(pair, rig.Trolleys[0]).Comp.Cargo!.ContainedEntity, Is.Null, "A crate more than the cargo reach from the trolley was strapped on.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Clicking the end of a train with the hand dragging a trolley couples it on the hitch; anywhere else in a train, or a loose trolley, refuses.</summary>
    [Test]
    public async Task ClickingTheEndOfATrainWithADraggedTrolleyCouplesIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Build(pair);
        var server = pair.Server;
        var entMan = server.EntMan;
        var xforms = server.System<SharedTransformSystem>();
        var pulling = server.System<PullingSystem>();
        var grid = rig.Map.Grid.Owner;
        var t = rig.Trolleys;
        EntityUid user = default;

        await server.WaitAssertion(() =>
        {
            user = SpawnHolder(pair, new EntityCoordinates(grid, StartX + 1f, StartY + 1f));
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            var tug = Tug(pair, rig);

            // Off the tug's line, too far askew for the verb to couple it.
            xforms.SetCoordinates(user, new EntityCoordinates(grid, StartX + 1f, StartY + 1f));
            xforms.SetCoordinates(t[0], new EntityCoordinates(grid, StartX + 1.5f, StartY + 2f));
            Assert.That(pulling.TryStartPull(user, t[0]), Is.True, "Test setup: the user could not pull the first trolley.");
            Click(pair, user, rig.Tug, t[0]);
            Assert.That(tug.Comp.Trolleys, Is.EqualTo(new[] { t[0] }), "Clicking the tug with a dragged trolley did not couple it.");
            Assert.That(entMan.GetComponent<PullableComponent>(t[0]).BeingPulled, Is.False, "The coupled trolley is still pulled.");

            xforms.SetCoordinates(t[1], new EntityCoordinates(grid, StartX + 1.5f, StartY + 2.5f));
            Assert.That(pulling.TryStartPull(user, t[1]), Is.True, "Test setup: the user could not pull the second trolley.");
            Click(pair, user, rig.Tug, t[1]);
            Assert.That(tug.Comp.Trolleys, Is.EqualTo(new[] { t[0] }), "A second trolley coupled straight to a tug that already tows one.");

            Click(pair, user, t[0], t[1]);
            Assert.That(tug.Comp.Trolleys, Is.EqualTo(new[] { t[0], t[1] }), "Clicking the last trolley with a dragged trolley did not couple it.");

            xforms.SetCoordinates(user, new EntityCoordinates(grid, StartX + 0.8f, StartY + 1.8f));
            xforms.SetCoordinates(t[2], new EntityCoordinates(grid, StartX + 1.5f, StartY + 3f));
            Assert.That(pulling.TryStartPull(user, t[2]), Is.True, "Test setup: the user could not pull the third trolley.");
            Click(pair, user, t[0], t[2]);
            Assert.That(tug.Comp.Trolleys, Is.EqualTo(new[] { t[0], t[1] }), "A trolley coupled behind one that already has a car behind it.");

            xforms.SetCoordinates(user, new EntityCoordinates(grid, StartX + 1f, StartY + 3.5f));
            Click(pair, user, t[3], t[2]);
            Assert.That(Trolley(pair, t[3]).Comp.Tug, Is.Null, "A loose trolley was coupled to.");
            Assert.That(Trolley(pair, t[2]).Comp.Tug, Is.Null, "A trolley coupled through a loose one.");

            xforms.SetCoordinates(user, new EntityCoordinates(grid, StartX + 0.8f, StartY + 2.2f));
            Click(pair, user, t[1], t[2]);
            Assert.That(tug.Comp.Trolleys, Is.EqualTo(new[] { t[0], t[1], t[2] }), "The dragged trolley did not couple behind the new last trolley.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Alt-clicking a strapped trade good takes it off into both hands if they are free, else onto the floor.</summary>
    [Test]
    public async Task AltClickingAStrappedCrateTakesItOff()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Build(pair);
        var server = pair.Server;
        var entMan = server.EntMan;
        var hands = server.System<SharedHandsSystem>();
        var tugs = server.System<WGTugSystem>();
        var grid = rig.Map.Grid.Owner;
        EntityUid user = default, crate = default, tool = default;

        await server.WaitAssertion(() =>
        {
            user = SpawnHolder(pair, new EntityCoordinates(grid, StartX + 1f, StartY + 1f));
            crate = entMan.SpawnAttachedTo("TradeGoodSupplies", new EntityCoordinates(grid, StartX + 1f, StartY + 2f));
            tool = entMan.SpawnAttachedTo("Crowbar", new EntityCoordinates(grid, StartX + 1f, StartY + 1f));
            Assert.That(tugs.TryLoad(Trolley(pair, rig.Trolleys[0]), crate), Is.True, "Test setup: the trade good did not strap on.");
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            server.System<SharedInteractionSystem>().UserInteraction(user, entMan.GetComponent<TransformComponent>(crate).Coordinates, crate, altInteract: true);
        });
        await server.WaitRunTicks(Ticks(pair, 2.5));

        await server.WaitAssertion(() =>
        {
            Assert.That(Trolley(pair, rig.Trolleys[0]).Comp.Cargo!.ContainedEntity, Is.Null, "Alt-clicking the crate did not take it off.");
            Assert.That(entMan.HasComponent<WGTrolleyCargoComponent>(crate), Is.False, "The crate taken off is still marked as strapped.");
            Assert.That(hands.IsHolding(user, crate), Is.True, "With both hands free, the trade good taken off did not go into them.");

            Assert.That(tugs.TryLoad(Trolley(pair, rig.Trolleys[0]), crate, user), Is.True, "Test setup: the trade good did not strap back on.");
            Assert.That(hands.TryPickup(user, tool), Is.True, "Test setup: the user could not pick up the crowbar.");
            server.System<SharedInteractionSystem>().UserInteraction(user, entMan.GetComponent<TransformComponent>(crate).Coordinates, crate, altInteract: true);
        });
        await server.WaitRunTicks(Ticks(pair, 2.5));

        await server.WaitAssertion(() =>
        {
            Assert.That(Trolley(pair, rig.Trolleys[0]).Comp.Cargo!.ContainedEntity, Is.Null, "Alt-clicking the crate with one hand busy did not take it off.");
            Assert.That(hands.IsHolding(user, crate), Is.False, "The two-handed trade good went into a single free hand.");
            Assert.That(entMan.GetComponent<TransformComponent>(crate).ParentUid, Is.EqualTo(grid), "The trade good taken off is not on the floor.");
        });

        await pair.CleanReturnAsync();
    }

    private static EntityUid SpawnHolder(TestPair pair, EntityCoordinates coordinates)
    {
        var entMan = pair.Server.EntMan;
        var mob = entMan.SpawnAttachedTo("MobHuman", coordinates);
        entMan.RemoveComponent<Content.Server.Atmos.Components.BarotraumaComponent>(mob);
        entMan.RemoveComponent<Content.Server.Body.Components.RespiratorComponent>(mob);
        return mob;
    }

    /// <summary>Makes the hand holding <paramref name="item"/>, or the virtual item pulling it, active and clicks the target with it.</summary>
    private static void Click(TestPair pair, EntityUid user, EntityUid target, EntityUid item)
    {
        var entMan = pair.Server.EntMan;
        var hands = pair.Server.System<SharedHandsSystem>();
        var hand = hands.EnumerateHands(user).FirstOrDefault(h =>
            h.HeldEntity == item ||
            h.HeldEntity is { } heldUid && entMan.TryGetComponent(heldUid, out VirtualItemComponent? virt) && virt.BlockingEntity == item);
        Assert.That(hand, Is.Not.Null, "Test setup: no hand holds or pulls the item.");
        hands.SetActiveHand(user, hand);
        pair.Server.System<SharedInteractionSystem>().UserInteraction(user, entMan.GetComponent<TransformComponent>(target).Coordinates, target);
    }
}
