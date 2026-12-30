#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Drydock;
using Content.Server._WG.Unstuck;
using Content.Server.Salvage;
using Content.Shared._WG.Unstuck;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Unstuck;

/// <summary>A stuck player comes out on the side they went in, asked for or not, however thick the wall is.</summary>
[TestFixture]
[TestOf(typeof(WGUnstuckSystem))]
public sealed class UnstuckWayOutTest
{
    /// <summary>The hull's two rows of wall; space is past the second, at the top.</summary>
    private const int InnerRow = 3;

    private const int OuterRow = 4;

    private const float Space = OuterRow + 1f;

    /// <summary>Where a world's barrier crosses the floor, just past the third row.</summary>
    private const float Barrier = 3.05f;

    /// <summary>
    /// A player who was outside comes back out, though the floor inside is as near; one who was inside comes back in. Either
    /// way there is a wall between them and where they came from.
    /// </summary>
    [TestCase(Space + 1.5f, InnerRow + 0.6f, true)]
    [TestCase(Space + 1.5f, OuterRow + 0.5f, true)]
    [TestCase(1.5f, OuterRow + 0.4f, false)]
    [TestCase(1.5f, InnerRow + 0.5f, false)]
    public async Task ComesOutTheWayTheyWentIn(float from, float stuck, bool outside)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = await BuildHull(pair);
        var mob = await SpawnPlayer(pair, grid, from);

        await server.WaitAssertion(() =>
        {
            Place(pair, grid, mob, stuck);
            Assert.That(server.System<WGUnstuckSystem>().TryUnstuck(mob, out var message), Is.True, message);
            var y = Local(pair, grid, mob).Y;
            if (outside)
                Assert.That(y, Is.GreaterThan(Space), "A player from outside was put inside the ship.");
            else
                Assert.That(y, Is.LessThan(InnerRow), "A player from inside was put out in space.");

            Assert.That(server.System<WGUnstuckSystem>().TryUnstuck(mob, out _), Is.False, "The player is still stuck.");
        });

        await Finish(pair, mob);
    }

    /// <summary>A player from outside isn't left in a floored gap between two hulls: that is inside the ship.</summary>
    [Test]
    public async Task GapInTheHullIsInside()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = await BuildHull(pair);
        await server.WaitPost(() =>
        {
            for (var x = 0; x < 5; x++)
                DrydockTest.SpawnAnchored(pair, grid, "WallSolid", new Vector2i(x, InnerRow - 2));
        });
        var mob = await SpawnPlayer(pair, grid, Space + 1.5f);

        await server.WaitAssertion(() =>
        {
            Place(pair, grid, mob, InnerRow - 1.5f);
            Assert.That(server.System<WGUnstuckSystem>().TryUnstuck(mob, out var message), Is.True, message);
            Assert.That(Local(pair, grid, mob).Y, Is.GreaterThan(Space), "A player from outside was left in the gap in the hull.");
        });

        await Finish(pair, mob);
    }

    /// <summary>Where someone was on another map has no say in which side they come out on.</summary>
    [Test]
    public async Task AnotherMapHasNoSay()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var elsewhere = await BuildHull(pair);
        var grid = await BuildHull(pair);
        var mob = await SpawnPlayer(pair, elsewhere, Space + 1.5f);

        await server.WaitAssertion(() =>
        {
            Place(pair, grid, mob, InnerRow + 0.2f);
            Assert.That(server.System<WGUnstuckSystem>().TryUnstuck(mob, out var message), Is.True, message);
            Assert.That(Local(pair, grid, mob).Y, Is.LessThan(InnerRow), "A player with floor beside them was sent elsewhere.");
        });

        await Finish(pair, mob);
    }

    /// <summary>A player inside a wall is freed without asking after a few seconds, but not at once.</summary>
    [Test]
    public async Task FreedWithoutAsking()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = await BuildHull(pair);
        var mob = await SpawnPlayer(pair, grid, Space + 1.5f);
        server.CfgMan.SetCVar(WGUnstuckCVars.AutoSeconds, WGUnstuckCVars.AutoSeconds.DefaultValue);

        // On the seam between two walls, where the solver can't push it out.
        await server.WaitPost(() => Place(pair, grid, mob, OuterRow + 0.04f));
        await pair.RunSeconds(3);
        await server.WaitAssertion(() => Assert.That(Local(pair, grid, mob).Y, Is.LessThan(Space), "The player was freed at once, or the wall pushed them out."));
        await pair.RunSeconds(4);
        await server.WaitAssertion(() => Assert.That(Local(pair, grid, mob).Y, Is.GreaterThan(Space), "The player was never freed."));

        server.CfgMan.SetCVar(WGUnstuckCVars.AutoSeconds, 0f);
        await Finish(pair, mob);
    }

    /// <summary>A player a moving hull catches again soon after they were freed doesn't wait long to be freed again (feedback 2507).</summary>
    [Test]
    public async Task FreedAgainSoonAfter()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = await BuildHull(pair);
        var mob = await SpawnPlayer(pair, grid, Space + 1.5f);
        server.CfgMan.SetCVar(WGUnstuckCVars.AutoSeconds, WGUnstuckCVars.AutoSeconds.DefaultValue);

        await server.WaitPost(() => Place(pair, grid, mob, OuterRow + 0.04f));
        await pair.RunSeconds(7);
        await server.WaitAssertion(() =>
        {
            Assert.That(Local(pair, grid, mob).Y, Is.GreaterThan(Space), "The player was never freed.");
            Place(pair, grid, mob, OuterRow + 0.04f);
        });

        // Ten seconds after the first time, well short of thirty.
        await pair.RunSeconds(12);
        await server.WaitAssertion(() => Assert.That(Local(pair, grid, mob).Y, Is.GreaterThan(Space), "The player wasn't freed a second time."));

        server.CfgMan.SetCVar(WGUnstuckCVars.AutoSeconds, 0f);
        await Finish(pair, mob);
    }

    /// <summary>Someone the server looks at after they end up in a wall, and before physics notices, comes out the same way.</summary>
    [TestCase(Space + 1.5f, OuterRow + 0.04f, true)]
    [TestCase(1.5f, OuterRow + 0.04f, false)]
    public async Task SeenBeforePhysicsNoticesComesOutTheSameWay(float from, float stuck, bool outside)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = await BuildHull(pair);
        var mob = await SpawnPlayer(pair, grid, from);

        await server.WaitPost(() =>
        {
            Place(pair, grid, mob, stuck);
            server.System<WGUnstuckSystem>().WatchPlayers();
        });
        await pair.RunSeconds(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<WGUnstuckSystem>().TryUnstuck(mob, out var message), Is.True, message);
            var y = Local(pair, grid, mob).Y;
            if (outside)
                Assert.That(y, Is.GreaterThan(Space), "A player from outside was put inside the ship.");
            else
                Assert.That(y, Is.LessThan(InnerRow), "A player from inside was put out in space.");
        });

        await Finish(pair, mob);
    }

    /// <summary>A wall someone was seen in before physics noticed isn't where they came from once they are freed from it.</summary>
    [Test]
    public async Task FreedBeforePhysicsNoticesForgetsTheWall()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = await BuildHull(pair);
        var mob = await SpawnPlayer(pair, grid, Space + 1.5f);

        await server.WaitAssertion(() =>
        {
            var unstuck = server.System<WGUnstuckSystem>();
            for (var i = 0; i < 2; i++)
            {
                Place(pair, grid, mob, OuterRow + 0.04f);
                if (i == 0)
                    unstuck.WatchPlayers();

                Assert.That(unstuck.TryUnstuck(mob, out var message), Is.True, message);
                Assert.That(Local(pair, grid, mob).Y, Is.GreaterThan(Space), "A player from outside was put inside the ship.");
                unstuck.WatchPlayers();
            }
        });

        await Finish(pair, mob);
    }

    /// <summary>Standing against a wall isn't being stuck in it, whichever way the ship is turned.</summary>
    [TestCase(0f)]
    [TestCase(30f)]
    [TestCase(45f)]
    public async Task LeaningOnAWallIsNotStuck(float turn)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = await BuildHull(pair);
        await server.WaitAssertion(() =>
        {
            server.System<SharedTransformSystem>().SetWorldRotation(grid, Angle.FromDegrees(turn));
            var mob = server.EntMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, 2.5f, InnerRow - 0.36f));
            Assert.That(server.System<WGUnstuckSystem>().TryUnstuck(mob, out _), Is.False, "A player leaning on a wall counted as stuck.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Machines in the way don't trap someone, as a wall does.</summary>
    [Test]
    public async Task PackedMachinesDoNotTrap()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            DrydockTest.SetFloor(pair, map.Grid, 7);
            for (var x = 1; x < 6; x++)
            {
                for (var y = 1; y < 6; y++)
                    DrydockTest.SpawnAnchored(pair, map.Grid, "Autolathe", new Vector2i(x, y));
            }

            var mob = server.EntMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid, 3.5f, 3.5f));
            Assert.That(server.System<WGUnstuckSystem>().TryUnstuck(mob, out var message), Is.True, message);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Someone who builds a wall on themselves beside a world's barrier comes out on the inside, though the floor past it
    /// is nearest (feedback 2935).
    /// </summary>
    [Test]
    public async Task WalledInBesideABarrierStaysInside()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = await BuildBarrier(pair);
        var mob = await SpawnPlayer(pair, grid, Barrier - 0.4f);

        await server.WaitAssertion(() =>
        {
            Assert.That(Local(pair, grid, mob).Y, Is.EqualTo(Barrier - 0.4f).Within(0.01f), "The player didn't stay where they were put.");
            DrydockTest.SpawnAnchored(pair, grid, "WallSolid", new Vector2i(2, 2));
            Assert.That(server.System<WGUnstuckSystem>().TryUnstuck(mob, out var message), Is.True, message);
            Assert.That(Local(pair, grid, mob).Y, Is.LessThan(Barrier), "The player was put outside the barrier.");
        });

        await Finish(pair, mob);
    }

    /// <summary>Someone in a wall outside a world's barrier is put back inside it.</summary>
    [Test]
    public async Task StuckOutsideABarrierComesBackInside()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = await BuildBarrier(pair);

        await server.WaitAssertion(() =>
        {
            DrydockTest.SpawnAnchored(pair, grid, "WallSolid", new Vector2i(2, 3));
            var mob = server.EntMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, 2.5f, 3.8f));
            Assert.That(server.System<WGUnstuckSystem>().TryUnstuck(mob, out var message), Is.True, message);
            Assert.That(Local(pair, grid, mob).Y, Is.LessThan(Barrier), "The player was left outside the barrier.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A floor with the top of a world's barrier across it, and two rows of floor outside.</summary>
    private static async Task<EntityUid> BuildBarrier(TestPair pair)
    {
        // The barrier stands a quarter of a tile past its range.
        const float range = 60f;
        var map = await pair.CreateTestMap();
        await pair.Server.WaitPost(() =>
        {
            DrydockTest.SetFloor(pair, map.Grid, 5);
            var top = pair.Server.System<SharedTransformSystem>().ToMapCoordinates(new EntityCoordinates(map.Grid, 2.5f, Barrier)).Position;
            pair.Server.System<RestrictedRangeSystem>()
                .CreateBoundary(new EntityCoordinates(map.MapUid, top - new Vector2(0f, range + 0.25f)), range);
        });
        await pair.Server.WaitRunTicks(5);
        return map.Grid;
    }

    private static async Task<EntityUid> BuildHull(TestPair pair)
    {
        var map = await pair.CreateTestMap();
        await pair.Server.WaitPost(() =>
        {
            DrydockTest.SetFloor(pair, map.Grid, 5);
            for (var x = 0; x < 5; x++)
            {
                DrydockTest.SpawnAnchored(pair, map.Grid, "WallSolid", new Vector2i(x, InnerRow));
                DrydockTest.SpawnAnchored(pair, map.Grid, "WallSolid", new Vector2i(x, OuterRow));
            }
        });
        await pair.Server.WaitRunTicks(5);
        return map.Grid;
    }

    private static async Task<EntityUid> SpawnPlayer(TestPair pair, EntityUid grid, float y)
    {
        var server = pair.Server;
        var session = (await server.AddDummySessions(1))[0];
        var mob = EntityUid.Invalid;
        await server.WaitPost(() =>
        {
            var at = server.System<SharedTransformSystem>().ToMapCoordinates(new EntityCoordinates(grid, 2.5f, y));
            mob = server.EntMan.Spawn("MobHuman", at);
            server.PlayerMan.SetAttachedEntity(session, mob);
        });
        await pair.RunSeconds(2);
        return mob;
    }

    private static void Place(TestPair pair, EntityUid grid, EntityUid mob, float y)
    {
        pair.Server.System<SharedTransformSystem>().SetCoordinates(mob, new EntityCoordinates(grid, 2.5f, y));
    }

    private static Vector2 Local(TestPair pair, EntityUid grid, EntityUid mob)
    {
        var xforms = pair.Server.System<SharedTransformSystem>();
        return Vector2.Transform(xforms.GetWorldPosition(mob), xforms.GetInvWorldMatrix(grid));
    }

    private static async Task Finish(TestPair pair, EntityUid mob)
    {
        await pair.Server.WaitPost(() => pair.Server.EntMan.DeleteEntity(mob));
        await pair.Server.RemoveAllDummySessions();
        await pair.CleanReturnAsync();
    }
}
