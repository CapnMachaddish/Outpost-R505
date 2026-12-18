#nullable enable
using Content.Server._WG.Numob;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>
/// The work board's failure recovery, job filters and walk revisions: a post the worker can't reach goes to the next
/// one, a filter hides jobs of other names and categories, and a walk for an older assignment is dropped.
/// </summary>
[TestFixture]
[TestOf(typeof(MobWorkBoardSystem))]
public sealed class NumobJobBoardTest
{
    [Test]
    public async Task UnreachablePostFallsBackAndFiltersApplyTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var tickRate = server.ResolveDependency<IGameTiming>().TickRate;
        EntityUid clerk = default, near = default, far = default;
        await NumobTestKit.StayAwake(pair, async () =>
        {
            await server.WaitAssertion(() =>
            {
                NumobTestKit.Floor(pair, map, 10, 3, gravity: true);
                near = em.SpawnAttachedTo("WGCivilianDesk", NumobTestKit.Tile(map, 3, 1));
                far = em.SpawnAttachedTo("WGCivilianDesk", NumobTestKit.Tile(map, 8, 1));
                clerk = NumobTestKit.Mob(em, "WGMobCivilian", NumobTestKit.Tile(map, 0, 1), true);
            });
            await server.WaitRunTicks(3 * tickRate);
            await server.WaitAssertion(() =>
            {
                var board = em.System<MobWorkBoardSystem>();
                var jobs = em.System<MobJobSystem>();
                var worker = em.GetComponent<MobWorkerComponent>(clerk);
                Assert.That(worker.Post, Is.EqualTo(near), "The nearest desk comes first.");
                var revision = worker.Revision;

                jobs.Invalidate(clerk);
                Assert.That(jobs.TryGetActiveJob(clerk, new MobJobFilter(new[] { "Rounds" }, null), out var job, out _));
                Assert.That(job.Category, Is.EqualTo(MobJobCategory.Routine));
                Assert.That(jobs.TryGetActiveJob(clerk, new MobJobFilter(null, new[] { MobJobCategory.Emergency }), out _, out _),
                    Is.False, "A category filter let a routine job through.");
                Assert.That(jobs.TryGetActiveJob(clerk, new MobJobFilter(new[] { "Medic" }, null), out _, out _),
                    Is.False, "A name filter let another job through.");

                // No way to the desk: it is set aside for him and the next one is his at once.
                ((IMobJob) board).GoalUnreachable(clerk, MobJobFailure.NoPath);
                Assert.That(worker.Post, Is.EqualTo(far), "The worker was not given the next-best desk.");
                Assert.That(worker.Revision, Is.GreaterThan(revision), "A new post kept the old assignment's revision.");
                Assert.That(jobs.Avoids(clerk, near), "The unreachable desk was not set aside.");
                Assert.That(em.System<MobErrandSystem>().Claimant(near), Is.Null, "The unreachable desk stayed claimed.");

                // A walk planned for the old assignment is dropped once the assignment moves on.
                jobs.WalkStarted(clerk, board, revision);
            });
            await server.WaitRunTicks(tickRate);
            await server.WaitAssertion(() =>
                Assert.That(em.System<MobJobSystem>().IsWalking(clerk, em.System<MobWorkBoardSystem>()), Is.False,
                    "A walk for an older revision was kept."));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BreakIsVetoedAndEndsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 4, 3, gravity: true);
            var clerk = NumobTestKit.Mob(em, "WGMobCivilian", NumobTestKit.Tile(map, 1, 1));
            var board = em.System<MobWorkBoardSystem>();
            var worker = em.GetComponent<MobWorkerComponent>(clerk);

            Assert.That(board.TryStartBreak((clerk, worker)), Is.True);
            Assert.That(board.OnBreak(clerk));
            Assert.That(worker.Post, Is.Null, "A worker on a break kept his post.");
            Assert.That(board.FinishBreak(clerk), Is.True);
            Assert.That(board.OnBreak(clerk), Is.False);
            Assert.That(board.FinishBreak(clerk), Is.False, "A break ended twice.");
        });
        await pair.CleanReturnAsync();
    }
}
