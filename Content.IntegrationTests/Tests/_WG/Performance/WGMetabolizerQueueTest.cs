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
/// Metabolizers wait in a queue ordered by their next update instead of being walked every tick. A body's organs
/// join it and still metabolize on time, and a deleted body's organs leave it.
/// </summary>
[TestFixture]
[TestOf(typeof(MetabolizerSystem))]
public sealed class WGMetabolizerQueueTest
{
    [Test]
    public async Task OrgansJoinTheQueueUpdateOnTimeAndLeaveWithTheBody()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var metabolizers = server.System<MetabolizerSystem>();
        var map = await pair.CreateTestMap();
        EntityUid human = default;
        var organs = new List<MetabolizerComponent>();
        var firstUpdates = new List<TimeSpan>();

        await server.WaitPost(() => human = entMan.SpawnAttachedTo("MobHuman", map.GridCoords));
        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var query = entMan.AllEntityQueryEnumerator<MetabolizerComponent, OrganComponent>();
            while (query.MoveNext(out _, out var comp, out var organ))
            {
                if (organ.Body == human)
                    organs.Add(comp);
            }

            Assert.That(organs, Is.Not.Empty, "A human should have metabolizing organs.");
            Assert.That(organs.All(metabolizers.WGIsQueued), "Every organ should be queued.");
            Assert.That(organs.Max(c => c.UpdateInterval), Is.LessThan(TimeSpan.FromSeconds(5)),
                "The wait below assumes short intervals.");
            firstUpdates.AddRange(organs.Select(c => c.NextUpdate));
        });

        // Six seconds: every organ comes due at least once and is moved on.
        await server.WaitRunTicks(180);

        await server.WaitAssertion(() =>
        {
            for (var i = 0; i < organs.Count; i++)
            {
                Assert.That(organs[i].NextUpdate, Is.GreaterThan(firstUpdates[i]), "An organ was never updated.");
                Assert.That(metabolizers.WGIsQueued(organs[i]), "An updated organ left the queue.");
            }

            entMan.DeleteEntity(human);
        });

        await server.WaitRunTicks(180);

        await server.WaitAssertion(() =>
        {
            Assert.That(organs.Any(metabolizers.WGIsQueued), Is.False, "A deleted body's organs stayed queued.");
        });

        await pair.CleanReturnAsync();
    }
}
