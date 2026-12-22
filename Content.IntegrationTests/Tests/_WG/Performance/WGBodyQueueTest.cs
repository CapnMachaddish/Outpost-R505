#nullable enable
using System;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>
/// Bloodstreams and respirators wait in a queue ordered by their next update instead of being walked every tick. A body
/// joins both, keeps to its intervals, sits out a pause, and leaves when it is deleted.
/// </summary>
[TestFixture]
[TestOf(typeof(BloodstreamSystem))]
[TestOf(typeof(RespiratorSystem))]
public sealed class WGBodyQueueTest
{
    [Test]
    public async Task BodiesJoinTheQueuesKeepTimeAndLeave()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var blood = server.System<BloodstreamSystem>();
        var breath = server.System<RespiratorSystem>();
        var metaData = server.System<MetaDataSystem>();
        var map = await pair.CreateTestMap();
        EntityUid human = default;
        BloodstreamComponent stream = default!;
        RespiratorComponent lungs = default!;

        await server.WaitAssertion(() =>
        {
            human = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            stream = entMan.GetComponent<BloodstreamComponent>(human);
            lungs = entMan.GetComponent<RespiratorComponent>(human);
            AssertQueued("A new body");
        });

        await server.WaitRunTicks(200);
        await server.WaitAssertion(() =>
        {
            AssertQueued("An updated body");
            AssertOnTime();
            metaData.SetEntityPaused(human, true);
        });

        await server.WaitRunTicks(200);
        await server.WaitAssertion(() =>
        {
            Assert.That(blood.WGIsQueued(stream) || breath.WGIsQueued(lungs), Is.False, "A paused body kept its place.");
            metaData.SetEntityPaused(human, false);
            AssertQueued("An unpaused body");
            AssertOnTime();
        });

        await server.WaitRunTicks(200);
        await server.WaitAssertion(() =>
        {
            AssertOnTime();
            entMan.DeleteEntity(human);
        });

        await server.WaitRunTicks(200);
        await server.WaitAssertion(() =>
            Assert.That(blood.WGIsQueued(stream) || breath.WGIsQueued(lungs), Is.False, "A deleted body stayed queued."));

        await pair.CleanReturnAsync();
        return;

        void AssertQueued(string what)
        {
            Assert.That(blood.WGIsQueued(stream), $"{what} has no place in the bloodstream queue.");
            Assert.That(breath.WGIsQueued(lungs), $"{what} has no place in the respirator queue.");
        }

        // An update that was missed leaves the next one in the past; one taken twice leaves it over an interval away.
        void AssertOnTime()
        {
            var tick = timing.TickPeriod;
            var now = timing.CurTime;
            Assert.That(stream.NextUpdate, Is.GreaterThan(now - tick).And.LessThanOrEqualTo(now + stream.UpdateInterval + tick));
            Assert.That(lungs.NextUpdate, Is.GreaterThan(now - tick).And.LessThanOrEqualTo(now + lungs.UpdateInterval + tick));
        }
    }
}
