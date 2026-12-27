#nullable enable
using System;
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Ghost;
using Content.Server._WG.GhostEvents;
using Content.Server._WG.TradeGoods.Components;
using Content.Server.Administration.Managers;
using Content.Server.Administration.Systems;
using Content.Shared._WG.Ghost;
using Content.Shared._WG.GhostEvents;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._WG.GhostEvents;

/// <summary>Who may ping, what, how often, and who sees it.</summary>
[TestFixture]
[TestOf(typeof(WGGhostPingSystem))]
public sealed class WGGhostPingTest
{
    private static PoolSettings Settings => new() { Connected = true, Dirty = true };

    [Test]
    public async Task APingIsListedForGhostsAndLimited()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var sessions = await server.AddDummySessions(4);

        await server.WaitAssertion(() =>
        {
            var pings = server.System<WGGhostPingSystem>();
            var victim = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            foreach (var session in sessions)
            {
                Ghost(pair, session, map.GridCoords, false);
            }

            Assert.That(pings.TryPing(sessions[0], victim).Result, Is.EqualTo(WGGhostPingResult.Sent));
            var row = Rows(pair, false).Single();
            Assert.Multiple(() =>
            {
                Assert.That(row.Target, Is.EqualTo(victim));
                Assert.That(row.Detail, Does.Contain(entMan.GetComponent<MetaDataComponent>(sessions[0].AttachedEntity!.Value).EntityName));
                Assert.That(row.Detail, Does.Not.Contain(sessions[0].Name), "Other ghosts are told whose account it is.");
            });

            var orbit = server.System<GhostOrbitSystem>();
            Assert.That(orbit.BuildTargets(EntityUid.Invalid, false).Single(target => target.Kind == WGLiveEventKind.Ping).Username, Is.Null);
            Assert.That(orbit.BuildTargets(EntityUid.Invalid, true).Single(target => target.Kind == WGLiveEventKind.Ping).Username, Is.EqualTo(sessions[0].Name),
                "Staff can't see who pinged.");

            var (again, wait) = pings.TryPing(sessions[0], victim);
            Assert.That(again, Is.EqualTo(WGGhostPingResult.TooSoon));
            Assert.That(wait, Is.GreaterThan(TimeSpan.FromSeconds(5)));

            // With nothing named and nothing followed, it is the spot.
            Assert.That(pings.TryPing(sessions[1], null).Result, Is.EqualTo(WGGhostPingResult.Sent));
            Assert.That(pings.TryPing(sessions[2], victim).Result, Is.EqualTo(WGGhostPingResult.Sent));
            Assert.That(Rows(pair, false), Has.Length.EqualTo(3));
            Assert.That(pings.TryPing(sessions[3], victim).Result, Is.EqualTo(WGGhostPingResult.TooMany));

            entMan.DeleteEntity(victim);
            Assert.That(Rows(pair, false), Has.Length.EqualTo(1), "A ping outlived its target.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OnlyAnUnmutedGhostPingsAndNothingThatIsForStaff()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var sessions = await server.AddDummySessions(3);

        await server.WaitAssertion(() =>
        {
            var pings = server.System<WGGhostPingSystem>();
            entMan.EnsureComponent<WGTradeStationComponent>(map.Grid.Owner).Id = "NorthPole";
            var hidden = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);

            server.PlayerMan.SetAttachedEntity(sessions[0], hidden);
            Assert.That(pings.TryPing(sessions[0], hidden).Result, Is.EqualTo(WGGhostPingResult.NotAllowed), "The living can ping.");

            var muted = Ghost(pair, sessions[1], map.GridCoords, false);
            entMan.System<AdminFrozenSystem>().FreezeAndMute(muted);
            Assert.That(pings.TryPing(sessions[1], hidden).Result, Is.EqualTo(WGGhostPingResult.Muted));

            Ghost(pair, sessions[2], map.GridCoords, false);
            Assert.That(pings.TryPing(sessions[2], hidden).Result, Is.EqualTo(WGGhostPingResult.NotAllowed), "It gives a hidden place away.");

            Ghost(pair, pair.Player!, map.GridCoords, true);
            Assert.That(pings.TryPing(pair.Player!, hidden).Result, Is.EqualTo(WGGhostPingResult.Sent));
            Assert.Multiple(() =>
            {
                Assert.That(Rows(pair, false), Is.Empty, "Staff's ping gives a hidden place away.");
                Assert.That(Rows(pair, true), Has.Length.EqualTo(1));
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A ghost that was pinged is staff's own business once its player is staff.</summary>
    [Test]
    public async Task APingEndsWhenItsTargetIsAnAdminsGhost()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var sessions = await server.AddDummySessions(1);

        await server.WaitAssertion(() =>
        {
            var target = Ghost(pair, pair.Player!, map.GridCoords, false);
            Ghost(pair, sessions[0], map.GridCoords, false);
            Assert.That(server.System<WGGhostPingSystem>().TryPing(sessions[0], target).Result, Is.EqualTo(WGGhostPingResult.Sent));
            server.System<WGLivePeopleSystem>().Sample();
            Assert.That(Rows(pair, false), Has.Length.EqualTo(1));

            server.ResolveDependency<IAdminManager>().ReAdmin(pair.Player!);
            server.System<WGLivePeopleSystem>().Sample();
            Assert.That(Rows(pair, false), Is.Empty, "The ping gives an admin's ghost away.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>With live events switched off every ping is over, and takes no place once they are back on.</summary>
    [Test]
    public async Task SwitchingEventsOffEndsEveryPing()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var sessions = await server.AddDummySessions(4);
        var spots = Array.Empty<EntityUid>();

        await server.WaitAssertion(() =>
        {
            var pings = server.System<WGGhostPingSystem>();
            foreach (var session in sessions)
            {
                Ghost(pair, session, map.GridCoords, false);
            }

            foreach (var session in sessions.Take(3))
            {
                Assert.That(pings.TryPing(session, null).Result, Is.EqualTo(WGGhostPingResult.Sent));
            }

            spots = Rows(pair, false).Select(row => row.Target).ToArray();
            Assert.That(spots, Has.Length.EqualTo(3));
            server.CfgMan.SetCVar(WGLiveEventCVars.Enabled, false);
            server.CfgMan.SetCVar(WGLiveEventCVars.Enabled, true);
            Assert.That(Rows(pair, false), Is.Empty);
            Assert.That(pings.TryPing(sessions[3], null).Result, Is.EqualTo(WGGhostPingResult.Sent), "Pings that are over still take up places.");
        });

        await pair.RunTicksSync(2);
        await server.WaitAssertion(() => Assert.That(spots.Any(entMan.EntityExists), Is.False, "The spots of the pings were left behind."));
        await pair.CleanReturnAsync();
    }

    private static WGLiveEvent[] Rows(TestPair pair, bool admin)
    {
        return pair.Server.System<WGLiveEventSystem>().Active(admin).Where(ev => ev.Kind == WGLiveEventKind.Ping).ToArray();
    }

    private static EntityUid Ghost(TestPair pair, ICommonSession session, EntityCoordinates at, bool staff)
    {
        var admins = pair.Server.ResolveDependency<IAdminManager>();
        if (!staff && admins.IsAdmin(session))
            admins.DeAdmin(session);

        Assert.That(admins.IsAdmin(session), Is.EqualTo(staff));
        var ghost = pair.Server.EntMan.SpawnAttachedTo("MobObserver", at);
        pair.Server.PlayerMan.SetAttachedEntity(session, ghost);
        return ghost;
    }
}
