#nullable enable
using Content.IntegrationTests.Tests._WG.EngineCompat;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.NpcCrew.Components;
using Content.Server.KillTracking;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Encounters;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Encounters;

public sealed partial class WGEncounterTest
{
    private static ProtoId<WGEncounterPrototype> WGTestEncounterSkirmishProto => "WGTestEncounterSkirmish";

    /// <summary>A resolved ship due to jump out stays for the grace period after the last player steps off it.</summary>
    [Test]
    public async Task ResolvedShipWaitsOutTheGraceAfterPlayersLeave()
    {
        EntityUid encounter = default, ship = default;
        var config = Server.ResolveDependency<IConfigurationManager>();
        await Server.WaitAssertion(() =>
        {
            config.SetCVar(EncountersCVars.CleanupGrace, 12f);
            var prototype = Server.ResolveDependency<IPrototypeManager>().Index<WGEncounterPrototype>(Convoy);
            Assert.That(Server.System<WGEncounterSystem>().TrySpawn(prototype, new MapCoordinates(new Vector2(-47000, 47000), MapData.MapId), out encounter), Is.True);
            var comp = SEntMan.GetComponent<WGEncounterComponent>(encounter);
            ship = comp.Ships["lead"].Grid;
            Server.System<WGEncounterSystem>().Resolve(encounter, WGEncounterResolution.Completed);
            comp.JumpAt = Server.ResolveDependency<IGameTiming>().CurTime;
            Server.System<SharedTransformSystem>().SetCoordinates(SEntMan.GetEntity(Player), new EntityCoordinates(ship, Vector2.Zero));
        });
        // A poll sees the player aboard.
        await RunSeconds(6);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(ship), Is.True, "The ship waits while a player is aboard.");
            Server.System<SharedTransformSystem>().SetCoordinates(SEntMan.GetEntity(Player), new EntityCoordinates(MapData.MapUid, Vector2.Zero));
        });
        await RunSeconds(6);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(ship) && !SEntMan.IsQueuedForDeletion(ship), Is.True, "The ship is not removed the moment the player steps off.");
        });
        await RunSeconds(16);
        await Server.WaitAssertion(() =>
        {
            Assert.That(!SEntMan.EntityExists(ship) || SEntMan.IsQueuedForDeletion(ship), Is.True, "Past the grace it jumps out.");
            if (SEntMan.EntityExists(encounter))
                Server.System<WGEncounterSystem>().End(encounter);
            config.SetCVar(EncountersCVars.CleanupGrace, EncountersCVars.CleanupGrace.DefaultValue);
        });
        await RunTicks(10);
    }

    /// <summary>
    /// A ship players have just fought neither runs out of time, nor jumps out, nor is cleaned up, until the combat
    /// grace has passed.
    /// </summary>
    [Test]
    public async Task FoughtShipStaysThroughTheCombatGrace()
    {
        EntityUid encounter = default, ship = default, attacker = default;
        EntityCoordinates playerWas = default;
        var config = Server.ResolveDependency<IConfigurationManager>();
        var timing = Server.ResolveDependency<IGameTiming>();
        await Server.WaitAssertion(() =>
        {
            var prototype = Server.ResolveDependency<IPrototypeManager>().Index<WGEncounterPrototype>(Convoy);
            Assert.That(Server.System<WGEncounterSystem>().TrySpawn(prototype, new MapCoordinates(new Vector2(-45000, 45000), MapData.MapId), out encounter), Is.True);
            var comp = SEntMan.GetComponent<WGEncounterComponent>(encounter);
            ship = comp.Ships["lead"].Grid;
            attacker = Server.System<SharedMapSystem>().CreateGridEntity(MapData.MapId).Owner;

            var rewards = Server.System<WGEncounterRewardSystem>();
            rewards.RecordHit(ship, attacker);
            Assert.That(comp.Ships["lead"].LastFought, Is.Null, "A hit from a ship with no player aboard is no fight with players.");

            var player = SEntMan.GetEntity(Player);
            playerWas = SEntMan.GetComponent<TransformComponent>(player).Coordinates;
            Server.System<SharedTransformSystem>().SetCoordinates(player, new EntityCoordinates(attacker, Vector2.Zero));
            rewards.RecordHit(ship, attacker);
            Assert.That(comp.Ships["lead"].LastFought, Is.EqualTo(timing.CurTime), "A player ship's hit is a fight.");
            comp.Expires = timing.CurTime;
        });
        await RunSeconds(6);
        await Server.WaitAssertion(() =>
        {
            var comp = SEntMan.GetComponent<WGEncounterComponent>(encounter);
            Assert.That(comp.Resolution, Is.Null, "The clock doesn't end an encounter in the middle of a fight.");
            Server.System<WGEncounterSystem>().Resolve(encounter, WGEncounterResolution.Completed);
            comp.JumpAt = timing.CurTime;
        });
        await RunSeconds(6);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(ship) && !SEntMan.IsQueuedForDeletion(ship), Is.True,
                "A ship just fought doesn't jump out, with nobody aboard or near.");
            config.SetCVar(EncountersCVars.CombatGrace, 1f);
        });
        await RunSeconds(6);
        await Server.WaitAssertion(() =>
        {
            Assert.That(!SEntMan.EntityExists(ship) || SEntMan.IsQueuedForDeletion(ship), Is.True, "Past the grace it jumps out.");
            if (SEntMan.EntityExists(encounter))
                Server.System<WGEncounterSystem>().End(encounter);
            Server.System<SharedTransformSystem>().SetCoordinates(SEntMan.GetEntity(Player), playerWas);
            SEntMan.DeleteEntity(attacker);
            config.SetCVar(EncountersCVars.CombatGrace, EncountersCVars.CombatGrace.DefaultValue);
        });
        await RunTicks(10);
    }

    /// <summary>
    /// A finished encounter's ships linger from the last visit to, or fight with, any one of them, so whoever is
    /// working through the wrecks doesn't lose the rest (feedback 2132).
    /// </summary>
    [Test]
    public async Task VisitingOneShipKeepsTheWholeGroup()
    {
        EntityUid encounter = default, lead = default, escort = default;
        var timing = Server.ResolveDependency<IGameTiming>();
        var linger = TimeSpan.FromSeconds(Server.ResolveDependency<IConfigurationManager>().GetCVar(EncountersCVars.CleanupLinger));
        var fightGrace = TimeSpan.FromSeconds(Server.ResolveDependency<IConfigurationManager>().GetCVar(EncountersCVars.CombatGrace));
        Assert.That(linger, Is.GreaterThan(fightGrace), "A fight alone keeps its ship as long as the linger, so the test proves nothing.");
        await Server.WaitAssertion(() =>
        {
            var prototype = Server.ResolveDependency<IPrototypeManager>().Index<WGEncounterPrototype>(Convoy);
            Assert.That(Server.System<WGEncounterSystem>().TrySpawn(prototype, new MapCoordinates(new Vector2(-43000, 43000), MapData.MapId), out encounter), Is.True);
            var comp = SEntMan.GetComponent<WGEncounterComponent>(encounter);
            lead = comp.Ships["lead"].Grid;
            escort = comp.Ships["escort"].Grid;
            Server.System<WGEncounterSystem>().Resolve(encounter, WGEncounterResolution.Completed);
            comp.JumpAt = null;
            comp.ResolvedAt = timing.CurTime - linger * 2;
            comp.Ships["lead"].LastVisited = timing.CurTime - linger / 2;
        });
        await RunSeconds(6);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Gone(lead), Is.False);
            Assert.That(Gone(escort), Is.False, "The escort was removed while players were still working on the lead ship.");

            // Past the grace that keeps the fought ship itself, but not yet past the linger.
            var comp = SEntMan.GetComponent<WGEncounterComponent>(encounter);
            comp.Ships["lead"].LastVisited = timing.CurTime - linger * 2;
            comp.Ships["lead"].LastFought = timing.CurTime - (linger + fightGrace) / 2;
        });
        await RunSeconds(6);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Gone(lead) || Gone(escort), Is.False, "A fight with one ship counts for the whole group.");
            SEntMan.GetComponent<WGEncounterComponent>(encounter).Ships["lead"].LastFought = timing.CurTime - linger * 2;
        });
        // A poll, and then time for both hulls to be deleted piece by piece.
        await RunSeconds(12);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Gone(lead) && Gone(escort), Is.True, "Left alone past the linger, the whole group goes.");
            if (SEntMan.EntityExists(encounter))
                Server.System<WGEncounterSystem>().End(encounter);
        });
        await RunTicks(10);
        return;

        bool Gone(EntityUid ship) => !SEntMan.EntityExists(ship) || SEntMan.IsQueuedForDeletion(ship);
    }

    /// <summary>
    /// A beaten ship due to jump out waits while a player's ship is close to it, until that ship leaves or the linger
    /// runs out. A ship that can still fly doesn't wait (feedback 2479).
    /// </summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task WreckWaitsForAPlayerShipNearby(bool leaves)
    {
        EntityUid encounter = default, wreck = default, visitor = default;
        WGEncounterShipState lead = default!, escort = default!;
        var timing = Server.ResolveDependency<IGameTiming>();
        var linger = TimeSpan.FromSeconds(Server.ResolveDependency<IConfigurationManager>().GetCVar(EncountersCVars.CleanupLinger));
        await Server.WaitAssertion(() =>
        {
            var system = Server.System<WGEncounterSystem>();
            var prototype = Server.ResolveDependency<IPrototypeManager>().Index<WGEncounterPrototype>(Convoy);
            Assert.That(system.TrySpawn(prototype, new MapCoordinates(new Vector2(-41000, 41000), MapData.MapId), out encounter), Is.True);
            var comp = SEntMan.GetComponent<WGEncounterComponent>(encounter);
            lead = comp.Ships["lead"];
            escort = comp.Ships["escort"];
            wreck = lead.Grid;
            lead.Surrendered = true;
            Assert.That(system.InFight(lead), Is.False);
            Assert.That(system.InFight(escort), Is.True);

            var grid = Server.System<SharedMapSystem>().CreateGridEntity(MapData.MapId);
            Server.System<SharedMapSystem>().SetTile(grid, Vector2i.Zero, new Tile(1));
            visitor = grid.Owner;
            SEntMan.EnsureComponent<ShuttleDeedComponent>(visitor);
            Move(-300f);

            system.Resolve(encounter, WGEncounterResolution.Completed);
            comp.JumpAt = timing.CurTime;
        });
        await RunSeconds(6);
        await Server.WaitAssertion(() =>
        {
            Assert.That(lead.Removed, Is.False, "The wreck was removed beside a player's ship.");
            Assert.That(escort.Removed, Is.True, "A ship that can still fly was held back.");
            if (leaves)
                Move(-3000f);
            else
                SEntMan.GetComponent<WGEncounterComponent>(encounter).ResolvedAt = timing.CurTime - linger * 2;
        });
        await RunSeconds(6);
        await Server.WaitAssertion(() =>
        {
            Assert.That(lead.Removed, Is.True, leaves ? "The wreck stayed with nobody near it." : "The wreck outstayed the linger.");
            if (SEntMan.EntityExists(encounter))
                Server.System<WGEncounterSystem>().End(encounter);
            SEntMan.DeleteEntity(visitor);
        });
        await RunTicks(10);
        return;

        void Move(float offset)
        {
            var transform = Server.System<SharedTransformSystem>();
            transform.SetWorldPosition(visitor, transform.GetWorldPosition(wreck) + new Vector2(offset, 0f));
        }
    }

    /// <summary>A player who downs a side's crewman in person shares that side's defeat like one whose ship hit it.</summary>
    [Test]
    public async Task DowningACrewmanCountsTowardTheReward()
    {
        await Server.WaitAssertion(() =>
        {
            var prototype = Server.ResolveDependency<IPrototypeManager>().Index<WGEncounterPrototype>(WGTestEncounterSkirmishProto);
            Assert.That(Server.System<WGEncounterSystem>().TrySpawn(prototype, new MapCoordinates(new Vector2(-49000, 49000), MapData.MapId), out var encounter), Is.True);
            var comp = SEntMan.GetComponent<WGEncounterComponent>(encounter);
            var foe = comp.Ships["foe"];
            var friend = comp.Ships["friend"];
            var crewman = SEntMan.EntityQuery<WGCrewComponent>(true).First(member => member.Group == foe.Group).Uid();
            Assert.That(SEntMan.HasComponent<KillTrackerComponent>(crewman), Is.True, "Crews report who downs them.");

            var rewards = Server.System<WGEncounterRewardSystem>();
            Assert.That(rewards.GetHelpers(comp, new HashSet<string> { "bad" }), Is.Empty, "Nobody has helped yet.");

            var ev = new KillReportedEvent(crewman, new KillPlayerSource(ServerSession.UserId), null, false);
            SEntMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
            Assert.That(comp.Kills[ServerSession.UserId][foe.Side], Is.EqualTo(1));
            Assert.That(rewards.GetHelpers(comp, new HashSet<string> { foe.Side }).Select(helper => helper.Session),
                Does.Contain(ServerSession), "Downing one of theirs is help against them.");

            var other = SEntMan.EntityQuery<WGCrewComponent>(true).First(member => member.Group == friend.Group).Uid();
            var turn = new KillReportedEvent(other, new KillPlayerSource(ServerSession.UserId), null, false);
            SEntMan.EventBus.RaiseEvent(EventSource.Local, ref turn);
            Assert.That(rewards.GetHelpers(comp, new HashSet<string> { foe.Side }), Is.Empty, "Downing the other side's crew too forfeits the share.");

            Server.System<WGEncounterSystem>().End(encounter);
        });
        await RunTicks(10);
    }
}
