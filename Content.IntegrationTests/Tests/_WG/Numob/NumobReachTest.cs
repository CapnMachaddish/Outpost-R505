using System.Numerics;
using System.Linq;
using Content.IntegrationTests.Tests._WG.CargoLoad;
using Content.Server._WG.NpcIntents;
using Content.Server._WG.Numob;
using Content.Server._WG.Numob.HTN;
using Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Points;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Content.Server.NPC.Pathfinding;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>A mob reaches any grid joined to its own through docks, however many ships away, and no loose grid.</summary>
[TestFixture]
[TestOf(typeof(NumobSystem))]
public sealed class NumobReachTest
{
    [Test]
    public async Task OrderPursuitHomeAndIntentUseTheRotatedPort()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var transforms = em.System<SharedTransformSystem>();
            var ship = CargoDeck.Create(em, map, new Vector2(100, 0), 4);
            var station = CargoDeck.Create(em, map, new Vector2(96, 0), 4);
            transforms.SetLocalRotation(ship, Angle.FromDegrees(90));
            transforms.SetLocalRotation(station, Angle.FromDegrees(90));
            CargoDeck.Dock(em, CargoDeck.AddPort(em, ship, new Vector2(1.5f, 3.5f), 180f),
                CargoDeck.AddPort(em, station, new Vector2(1.5f, 0.5f), 0f));
            var start = new EntityCoordinates(ship, new Vector2(1.5f, 2.5f));
            var end = new EntityCoordinates(station, new Vector2(1.5f, 3.5f));
            var mob = NumobTestKit.Mob(em, "MobCow", start);
            var target = em.SpawnAttachedTo("MobCow", end);

            void Check(EntityUid owner, MobPointOperator pick)
            {
                var board = em.GetComponent<HTNComponent>(owner).Blackboard;
                var planning = pick.Plan(board, default);
                Assert.That(planning.IsCompletedSuccessfully, Is.True, pick.GetType().Name);
                var (valid, effects) = planning.GetAwaiter().GetResult();
                Assert.That(valid, Is.True, pick.GetType().Name);
                var leg = (EntityCoordinates) effects![pick.TargetKey];
                Assert.That(leg.EntityId, Is.EqualTo(station));
                Assert.That(Vector2.Distance(leg.Position, new Vector2(1.5f, 1.5f)), Is.LessThan(0.01f));
                Assert.That(effects[NumobBlackboard.DirectMoveTarget], Is.True);
                if (pick is MobPickJobGoalOperator job)
                    Assert.That(effects[job.RangeKey!], Is.EqualTo(0.6f));
            }

            Assert.That(em.System<MobCommandSystem>().Command(mob, MobCommand.MoveTo(end)));
            var command = new MobPickCommandPointOperator();
            command.Initialize(em.EntitySysManager);
            Check(mob, command);
            var leash = em.EnsureComponent<MobLeashComponent>(mob);
            leash.Home = end;
            leash.HomeGrid = station;
            var home = new MobPickHomeOperator { OffGrid = true };
            home.Initialize(em.EntitySysManager);
            Check(mob, home);
            var senses = em.EnsureComponent<MobSensesComponent>(mob);
            senses.Hostile = target;
            senses.HostilePosition = end;
            var advance = new MobPickAdvanceOperator();
            advance.Initialize(em.EntitySysManager);
            Check(mob, advance);
            var raider = em.SpawnAttachedTo("WGMobTunnelRaider", start);
            var intent = em.GetComponent<WGNpcIntentComponent>(raider);
            intent.Holds = true;
            intent.Phase = WGNpcIntentPhase.Taking;
            intent.Target = target;
            var taking = server.ProtoMan.Index<HTNCompoundPrototype>("WGIntentCompound")
                .Branches.SelectMany(branch => branch.Tasks).OfType<HTNPrimitiveTask>()
                .Select(task => task.Operator).OfType<MobPickJobGoalOperator>()
                .Single(op => op.DefaultRangeKey == "InteractRange");
            Check(raider, taking);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ReachRunsThroughDockedChainsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var transforms = entMan.System<SharedTransformSystem>();

            // Ship, station and a ship beyond it in a row, docked end to end, and a loose grid apart.
            var ship = CargoDeck.Create(entMan, map, new Vector2(100f, 0f), 3);
            var station = CargoDeck.Create(entMan, map, new Vector2(100f, 3f), 3);
            var beyond = CargoDeck.Create(entMan, map, new Vector2(100f, 6f), 3);
            var loose = CargoDeck.Create(entMan, map, new Vector2(100f, 20f), 3);
            CargoDeck.Dock(entMan, CargoDeck.AddPort(entMan, ship, new Vector2(1.5f, 2.5f), 180f),
                CargoDeck.AddPort(entMan, station, new Vector2(1.5f, 0.5f), 0f));
            CargoDeck.Dock(entMan, CargoDeck.AddPort(entMan, station, new Vector2(0.5f, 2.5f), 180f),
                CargoDeck.AddPort(entMan, beyond, new Vector2(0.5f, 0.5f), 0f));

            var mob = entMan.SpawnAttachedTo("MobCow", new EntityCoordinates(ship, new Vector2(0.5f, 0.5f)));
            entMan.EnsureComponent<NumobComponent>(mob);
            var ai = entMan.System<NumobSystem>();
            MapCoordinates On(EntityUid grid) => transforms.ToMapCoordinates(new EntityCoordinates(grid, new Vector2(1.5f, 1.5f)));

            var nav = entMan.System<MobNavigationSystem>();
            var destination = new EntityCoordinates(beyond, new Vector2(1.5f, 1.5f));
            var waypoint = nav.Waypoint(mob, destination, 1f);
            Assert.That(transforms.GetGrid(waypoint), Is.EqualTo(ship));
            Assert.That(waypoint.Position, Is.EqualTo(new Vector2(1.5f, 2.5f)));
            Assert.That(nav.TryNextGrid(ship, beyond, out var hop));
            Assert.That(hop, Is.EqualTo(station));
            Assert.That(nav.TryNextGrid(ship, loose, out _), Is.False);
            Assert.That(ai.CanMoveInSpace(mob), Is.False, "Precondition: a cow can't cross space.");
            // One who thinks he can strolls off an open deck and drifts away for good.
            var human = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(ship, new Vector2(1.5f, 0.5f)));
            Assert.That(ai.CanMoveInSpace(human), Is.False, "A human with no jetpack can't cross space.");
            var carp = entMan.SpawnAttachedTo("MobCarp", new EntityCoordinates(ship, new Vector2(2.5f, 0.5f)));
            Assert.That(ai.CanMoveInSpace(carp), Is.True, "A carp swims through space.");
            Assert.Multiple(() =>
            {
                Assert.That(ai.CanReach(mob, On(station)), Is.True, "the docked station is out of reach");
                Assert.That(ai.CanReach(mob, On(beyond)), Is.True, "the ship docked beyond the station is out of reach");
                Assert.That(ai.CanReach(mob, On(loose)), Is.False, "a grid docked to nothing is in reach");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An item asked about before its grid has a navmesh is not skipped; one walled off on a built navmesh is.</summary>
    [Test]
    public async Task ItemOnAGridWithNoNavmeshYetIsNotSkippedTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var items = entMan.System<MobItemUseSystem>();
        var errands = entMan.System<MobErrandSystem>();
        EntityUid mob = default, near = default, walled = default;
        Task<bool> first = null;

        await server.WaitPost(() =>
        {
            var deck = CargoDeck.Create(entMan, map, new Vector2(100f, 0f), 10);
            for (var y = 0; y < 10; y++)
                entMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(deck, new Vector2(5.5f, y + 0.5f)));

            mob = NumobTestKit.Mob(entMan, NumobTestKit.Merc, new EntityCoordinates(deck, new Vector2(1.5f, 1.5f)));
            near = entMan.SpawnAttachedTo("Magazine45_ACPPistolFMJ", new EntityCoordinates(deck, new Vector2(3.5f, 1.5f)));
            walled = entMan.SpawnAttachedTo("Magazine45_ACPPistolFMJ", new EntityCoordinates(deck, new Vector2(8.5f, 1.5f)));
            // On the tick the deck was made, as a crew spawned with its ship plans.
            first = items.CanReach(mob, near, PathFlags.None, default);
        });

        Assert.That(await Answer(first), Is.False, "Precondition: a path was found with no navmesh to find it on.");
        await server.WaitAssertion(() =>
            Assert.That(errands.Rejected(mob, near), Is.False, "the mob skips an item it asked about before the navmesh was built"));

        await pair.RunSeconds(1f);
        Assert.That(await Ask(near), Is.True, "no path to an item across open floor");
        Assert.That(await Ask(walled), Is.False, "a path was found through a wall");
        await server.WaitAssertion(() =>
            Assert.That(errands.Rejected(mob, walled), Is.True, "an item walled off on a built navmesh is not skipped"));

        await pair.CleanReturnAsync();
        return;

        async Task<bool> Ask(EntityUid item)
        {
            Task<bool> reach = null;
            await server.WaitPost(() => reach = items.CanReach(mob, item, PathFlags.None, default));
            return await Answer(reach);
        }

        // A third of a second at most, so the first answer comes before the deck's navmesh does.
        async Task<bool> Answer(Task<bool> reach)
        {
            for (var i = 0; i < 10 && !reach.IsCompleted; i++)
                await pair.RunTicksSync(1);

            Assert.That(reach.IsCompleted, Is.True, "the pathfinder never answered");
            return await reach;
        }
    }
}
