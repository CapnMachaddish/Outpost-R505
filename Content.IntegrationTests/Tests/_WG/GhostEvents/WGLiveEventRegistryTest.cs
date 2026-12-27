using System.Linq;
using Content.Server._WG.Ghost;
using Content.Server._WG.GhostEvents;
using Content.Shared._WG.Ghost;
using Content.Shared._WG.GhostEvents;
using Content.Shared.Stealth;
using Content.Shared.Stealth.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.GhostEvents;

/// <summary>What the registry of live events keeps, for how long, in what order and for whom.</summary>
[TestFixture]
[TestOf(typeof(WGLiveEventSystem))]
public sealed class WGLiveEventRegistryTest
{
    [Test]
    public async Task RenewingKeepsTheStartAndAnEventLapses()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var events = server.System<WGLiveEventSystem>();
        var map = await pair.CreateTestMap();
        EntityUid target = default;
        TimeSpan started = default;

        await server.WaitAssertion(() =>
        {
            target = server.EntMan.SpawnAttachedTo(null, map.GridCoords);
            started = server.Timing.CurTime;
            events.Report("renew:1", Event(target, "first", started), TimeSpan.FromSeconds(5));
            Assert.That(Mine(events, target), Has.Length.EqualTo(1));
        });

        await pair.RunSeconds(3);
        await server.WaitAssertion(() =>
        {
            events.Report("renew:1", Event(target, "second", server.Timing.CurTime, WGLiveEventUrgency.Urgent), TimeSpan.FromSeconds(5));
            var row = Mine(events, target).Single();
            Assert.Multiple(() =>
            {
                Assert.That(row.Started, Is.EqualTo(started), "Renewing an event started it anew.");
                Assert.That(row.Detail, Is.EqualTo("second"), "The renewed event still reads as it did at first.");
                Assert.That(row.Urgency, Is.EqualTo(WGLiveEventUrgency.Urgent));
            });
        });

        await pair.RunSeconds(3);
        await server.WaitAssertion(() => Assert.That(Mine(events, target), Has.Length.EqualTo(1), "A renewed event lapsed at its first end."));

        await pair.RunSeconds(4);
        await server.WaitAssertion(() =>
        {
            Assert.That(Mine(events, target), Is.Empty, "An event nobody renews is still listed.");
            events.Report("renew:1", Event(target, "third", server.Timing.CurTime), TimeSpan.FromSeconds(5));
            Assert.That(Mine(events, target).Single().Started, Is.GreaterThan(started), "An event that had lapsed kept its old start.");
            events.End("renew:1");
            Assert.That(Mine(events, target), Is.Empty, "An ended event is still listed.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AnEventEndsWithItsTarget()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var events = server.System<WGLiveEventSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var target = server.EntMan.SpawnAttachedTo(null, map.GridCoords);
            events.Report("gone:1", Event(target, "here", server.Timing.CurTime), TimeSpan.FromMinutes(5));
            server.EntMan.DeleteEntity(target);
            Assert.That(Mine(events, target), Is.Empty, "An event outlived what it is about.");

            events.Report("gone:1", Event(target, "here", server.Timing.CurTime), TimeSpan.FromMinutes(5));
            Assert.That(Mine(events, target), Is.Empty, "An event about something deleted was taken.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheMostUrgentComeFirstAndEachKindIsCapped()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var events = server.System<WGLiveEventSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var target = server.EntMan.SpawnAttachedTo(null, map.GridCoords);
            var now = server.Timing.CurTime;
            var minute = TimeSpan.FromMinutes(1);
            events.Report("a:1", Event(target, "quiet, old", now - minute), minute);
            events.Report("b:1", Event(target, "quiet, new", now), minute);
            events.Report("c:1", Event(target, "urgent, old", now - minute, WGLiveEventUrgency.Urgent), minute);
            events.Report("d:1", Event(target, "notable", now, WGLiveEventUrgency.Notable), minute);
            Assert.That(Mine(events, target).Select(ev => ev.Detail), Is.EqualTo(new[] { "urgent, old", "notable", "quiet, new", "quiet, old" }),
                "Events come the most urgent first, then the newest, and two about one target are two rows.");

            foreach (var key in new[] { "a:1", "b:1", "c:1", "d:1" })
                events.End(key);

            for (var i = 0; i < events.PerKind + 2; i++)
                events.Report($"many:{i}", Event(target, $"{i}", now + TimeSpan.FromSeconds(i)), minute);

            Assert.That(Mine(events, target), Has.Length.EqualTo(events.PerKind), "One kind of event crowds the list.");

            var max = server.CfgMan.GetCVar(WGLiveEventCVars.Max);
            try
            {
                server.CfgMan.SetCVar(WGLiveEventCVars.Max, 1);
                events.Report("other:1", Event(target, "urgent", now, WGLiveEventUrgency.Urgent), minute);
                Assert.That(events.Active(false).Single().Detail, Is.EqualTo("urgent"), "The cap on the whole list drops the least urgent.");
            }
            finally
            {
                server.CfgMan.SetCVar(WGLiveEventCVars.Max, max);
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AdminOnlyEventsAreForAdmins()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var events = server.System<WGLiveEventSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var target = server.EntMan.SpawnAttachedTo(null, map.GridCoords);
            events.Report("secret:1", Event(target, "secret", server.Timing.CurTime) with { AdminOnly = true }, TimeSpan.FromMinutes(1));
            Assert.Multiple(() =>
            {
                Assert.That(Mine(events, target), Is.Empty, "An ordinary ghost is shown an admin-only event.");
                Assert.That(events.Active(true).Count(ev => ev.Target == target), Is.EqualTo(1));
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Something that hides after it was reported is off the list at once, and leaves its place to the rest.</summary>
    [Test]
    public async Task WhatHasHiddenSinceItsReportIsNotListed()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var events = server.System<WGLiveEventSystem>();
        var stealth = entMan.System<SharedStealthSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var hider = entMan.SpawnAttachedTo(null, map.GridCoords);
            var seen = entMan.SpawnAttachedTo(null, map.GridCoords);
            var now = server.Timing.CurTime;
            var minute = TimeSpan.FromMinutes(1);
            for (var i = 0; i < events.PerKind; i++)
                events.Report($"hide:{i}", Event(hider, "hider", now, WGLiveEventUrgency.Urgent), minute);

            events.Report("hide:seen", Event(seen, "seen", now), minute);
            events.Report("names:1", Event(seen, "names the hider", now) with { Other = hider }, minute);
            Assert.Multiple(() =>
            {
                Assert.That(Mine(events, hider), Has.Length.EqualTo(events.PerKind));
                Assert.That(Mine(events, seen).Select(ev => ev.Detail), Is.EqualTo(new[] { "names the hider" }));
            });

            entMan.EnsureComponent<StealthComponent>(hider);
            stealth.SetVisibility(hider, -1f);
            Assert.Multiple(() =>
            {
                Assert.That(Mine(events, hider), Is.Empty, "A ghost is led to somebody who has hidden.");
                Assert.That(Mine(events, seen).Select(ev => ev.Detail), Is.EqualTo(new[] { "seen" }),
                    "A line still names somebody who has hidden, or their rows crowd out one in plain sight.");
            });

            stealth.SetVisibility(hider, 1f);
            Assert.That(Mine(events, hider), Has.Length.EqualTo(events.PerKind), "Back in sight, an event that goes on is listed again.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NothingIsListedWhileSwitchedOff()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var events = server.System<WGLiveEventSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var target = server.EntMan.SpawnAttachedTo(null, map.GridCoords);
            events.Report("off:1", Event(target, "on", server.Timing.CurTime), TimeSpan.FromMinutes(1));
            try
            {
                server.CfgMan.SetCVar(WGLiveEventCVars.Enabled, false);
                Assert.That(events.Active(true), Is.Empty);
                events.Report("off:1", Event(target, "off", server.Timing.CurTime), TimeSpan.FromMinutes(1));
                Assert.That(events.Active(true), Is.Empty);
            }
            finally
            {
                server.CfgMan.SetCVar(WGLiveEventCVars.Enabled, true);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The rows of the auto-observers are shared for a moment, but what hides meanwhile is left out of the next answer.</summary>
    [Test]
    public async Task WhatHidesIsLeftOutOfSharedRows()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var events = server.System<WGLiveEventSystem>();
        var orbit = server.System<GhostOrbitSystem>();
        var stealth = entMan.System<SharedStealthSystem>();
        var map = await pair.CreateTestMap();

        // Whatever another test's rows were shared for is over by then.
        await pair.RunSeconds(3);
        await server.WaitAssertion(() =>
        {
            var hider = entMan.SpawnAttachedTo(null, map.GridCoords);
            var seen = entMan.SpawnAttachedTo(null, map.GridCoords);
            var shown = entMan.SpawnAttachedTo(null, map.GridCoords);
            entMan.EnsureComponent<GhostInterestComponent>(shown);
            var now = server.Timing.CurTime;
            var minute = TimeSpan.FromMinutes(1);
            events.Report("shared-about:1", Event(hider, "about the hider", now), minute);
            events.Report("shared-names:1", Event(seen, "names the hider", now) with { Other = hider }, minute);
            events.Report("shared-seen:1", Event(seen, "seen", now), minute);
            Assert.That(Keys(), Is.EquivalentTo(new[] { "shared-about:1", "shared-names:1", "shared-seen:1" }));

            entMan.EnsureComponent<StealthComponent>(hider);
            stealth.SetVisibility(hider, -1f);
            Assert.That(Keys(), Is.EqualTo(new[] { "shared-seen:1" }), "Shared rows give away somebody who has hidden.");

            // The same goes for what is listed by its component.
            var interest = orbit.WatchRows(false).Count(row => row.Entity == entMan.GetNetEntity(shown));
            Assert.That(interest, Is.EqualTo(1));
            entMan.EnsureComponent<StealthComponent>(shown);
            stealth.SetVisibility(shown, -1f);
            Assert.That(orbit.WatchRows(false).Any(row => row.Entity == entMan.GetNetEntity(shown)), Is.False, "It gives away an interest that has hidden.");

            string[] Keys() => orbit.WatchRows(false).Select(row => row.Key).Where(key => key.StartsWith("shared-")).ToArray();
        });

        await pair.CleanReturnAsync();
    }

    private static WGLiveEvent Event(EntityUid target, string detail, TimeSpan started, WGLiveEventUrgency urgency = WGLiveEventUrgency.Quiet)
    {
        return new WGLiveEvent(target, "wg-live-event-ship-fight", detail, urgency, started);
    }

    /// <summary>What an ordinary ghost is shown about one target.</summary>
    private static WGLiveEvent[] Mine(WGLiveEventSystem events, EntityUid target)
    {
        return events.Active(false).Where(ev => ev.Target == target).ToArray();
    }
}
