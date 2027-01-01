#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Shared.Body.Organ;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>
/// Stomachs wait in a queue ordered by their next update instead of being walked every tick. A body's stomach joins it,
/// updates once an interval, sits out a pause, and leaves with the body.
/// </summary>
[TestFixture]
[TestOf(typeof(StomachSystem))]
public sealed class WGStomachQueueTest
{
    [Test]
    public async Task StomachsJoinTheQueueUpdateOnTimeAndLeaveWithTheBody()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var system = server.System<StomachSystem>();
        var map = await pair.CreateTestMap();
        var human = EntityUid.Invalid;
        var organ = EntityUid.Invalid;
        StomachComponent stomach = default!;
        var first = TimeSpan.Zero;

        await server.WaitPost(() => human = entMan.SpawnAttachedTo("MobHuman", map.GridCoords));
        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var found = new List<Entity<StomachComponent>>();
            var query = entMan.AllEntityQueryEnumerator<StomachComponent, OrganComponent>();
            while (query.MoveNext(out var uid, out var comp, out var part))
            {
                if (part.Body == human)
                    found.Add((uid, comp));
            }

            Assert.That(found, Has.Count.EqualTo(1), "A human should have a stomach.");
            (organ, stomach) = (found.Single().Owner, found.Single().Comp);
            Assert.That(system.WGIsQueued(stomach), "The stomach should be queued.");
            first = stomach.NextUpdate;
        });

        await pair.RunSeconds(5);
        await server.WaitAssertion(() =>
        {
            var updates = (stomach.NextUpdate - first) / stomach.UpdateInterval;
            Assert.That(updates, Is.InRange(4, 6), "The stomach should update once an interval.");
            // Between ticks CurTime is already the next tick's, which may be the one this stomach is due on.
            Assert.That(stomach.NextUpdate, Is.GreaterThan(server.Timing.CurTime - server.Timing.TickPeriod));
            entMan.System<MetaDataSystem>().SetEntityPaused(organ, true);
        });

        await pair.RunSeconds(3);
        var paused = TimeSpan.Zero;
        await server.WaitAssertion(() =>
        {
            Assert.That(system.WGIsQueued(stomach), Is.False, "A paused stomach stayed queued.");
            paused = stomach.NextUpdate;
            entMan.System<MetaDataSystem>().SetEntityPaused(organ, false);
            Assert.That(system.WGIsQueued(stomach), "An unpaused stomach wasn't queued again.");
        });

        await pair.RunSeconds(6);
        await server.WaitAssertion(() =>
        {
            Assert.That(stomach.NextUpdate, Is.GreaterThan(paused), "An unpaused stomach never updated again.");
            entMan.DeleteEntity(human);
        });

        await pair.RunSeconds(3);
        await server.WaitAssertion(() => Assert.That(system.WGIsQueued(stomach), Is.False, "A deleted body's stomach stayed queued."));
        await pair.CleanReturnAsync();
    }
}
