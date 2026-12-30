#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Drydock;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.Ghost;
using Content.Server._WG.GhostEvents;
using Content.Server._WG.NpcCrew;
using Content.Server._WG.PlanetPois;
using Content.Server._WG.SandMaw;
using Content.Server._WG.TradeGoods.Components;
using Content.Server.Atmos;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._FarHorizons.Power.Generation.FissionGenerator;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._Shitmed.Medical.Surgery;
using Content.Shared._WG.Ghost;
using Content.Shared._WG.GhostEvents;
using Content.Shared.Anomaly;
using Content.Shared.Anomaly.Components;
using Content.Shared.Body.Systems;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.DoAfter;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Content.Shared.Stealth;
using Content.Shared.Stealth.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.GhostEvents;

/// <summary>
/// Each source of live events, from what happens in the world to the row a ghost gets. Players are attached and looked
/// at in one go, since a dummy session is given a body of its own some ticks after it joins.
/// </summary>
[TestFixture]
[TestOf(typeof(WGLivePeopleSystem))]
public sealed class WGLiveEventSourcesTest
{
    /// <summary>A pair with a player to attach.</summary>
    private static PoolSettings Settings => new() { Connected = true };

    /// <summary>The same for a test that adds sessions or minds of its own.</summary>
    private static PoolSettings CrowdSettings => new() { Connected = true, Dirty = true };

    [Test]
    public async Task ShipsFiringOnEachOtherAreOneFight()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid sparrow = default, hawk = default;

        await server.WaitAssertion(() =>
        {
            sparrow = Ship(pair, map.MapId, new Vector2(100f, 0f), "Sparrow");
            hawk = Ship(pair, map.MapId, new Vector2(200f, 0f), "Hawk");
            var rock = Ship(pair, map.MapId, new Vector2(300f, 0f), "Rock", deed: false);
            Body(pair, pair.Player!, new EntityCoordinates(sparrow, 1.5f, 1.5f));

            Shoot(entMan, hawk, sparrow);
            Shoot(entMan, sparrow, hawk);
            Sample(pair);
            Assert.That(Rows(pair, "wg-live-event-ship-fight"), Is.Empty, "A stray shot or two is no fight.");

            Shoot(entMan, hawk, sparrow);
            for (var i = 0; i < 5; i++)
                Shoot(entMan, rock, hawk);

            Sample(pair);
            var row = Rows(pair, "wg-live-event-ship-fight").Single();
            Assert.Multiple(() =>
            {
                Assert.That(row.Target, Is.EqualTo(sparrow), "The ship with a player aboard is the one to watch.");
                Assert.That(row.Stakes.Ships, Is.EqualTo(2));
                Assert.That(row.Urgency, Is.EqualTo(WGLiveEventUrgency.Urgent));
                Assert.That(row.Detail, Does.Contain("Sparrow").And.Contain("Hawk").And.Not.Contain("Rock"), "Shooting at a rock is no part of the fight.");
            });

            // Cloaked, the Sparrow is neither named nor orbited.
            entMan.System<SharedShuttleSystem>().AddIFFFlag(sparrow, IFFFlags.Hide);
            Sample(pair);
            row = Rows(pair, "wg-live-event-ship-fight").Single();
            Assert.Multiple(() =>
            {
                Assert.That(row.Target, Is.EqualTo(hawk), "A ghost is led to a cloaked ship.");
                Assert.That(row.Detail, Does.Not.Contain("Sparrow"), "A cloaked ship is named.");
                Assert.That(row.Stakes.Ships, Is.EqualTo(1), "A cloaked ship adds to the interest of the fight.");
            });

            // Neither does it count among the ships in the line.
            var crow = Ship(pair, map.MapId, new Vector2(400f, 0f), "Crow");
            Shoot(entMan, hawk, crow);
            Sample(pair);
            Assert.That(Rows(pair, "wg-live-event-ship-fight").Single().Detail, Does.Contain("Crow").And.Not.Contain("more"), "A cloaked ship is counted.");

            // With no ship in plain sight left the row ends, so that one uncloaking brings back no stale line.
            Cloak(entMan, hawk);
            Cloak(entMan, crow);
            Sample(pair);
            Cloak(entMan, hawk, false);
            Assert.That(Rows(pair, "wg-live-event-ship-fight"), Is.Empty, "The row of a fight between cloaked ships was left standing.");
            Sample(pair);
            Assert.That(Rows(pair, "wg-live-event-ship-fight").Single().Target, Is.EqualTo(hawk));

            server.CfgMan.SetCVar(WGLiveEventCVars.ShipFightSeconds, 1f);
        });

        await pair.RunSeconds(3);
        await server.WaitAssertion(() =>
        {
            Sample(pair);
            Assert.That(Rows(pair, "wg-live-event-ship-fight"), Is.Empty, "The fight goes on long after the last hit.");
            server.CfgMan.SetCVar(WGLiveEventCVars.ShipFightSeconds, WGLiveEventCVars.ShipFightSeconds.DefaultValue);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AShipThatOnlyTakesHitsIsUnderFire()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var sparrow = Ship(pair, map.MapId, new Vector2(100f, 0f), "Sparrow");
            var hawk = Ship(pair, map.MapId, new Vector2(200f, 0f), "Hawk");
            for (var i = 0; i < 3; i++)
                Shoot(server.EntMan, sparrow, hawk);

            Sample(pair);
            var row = Rows(pair, "wg-live-event-ship-under-fire").Single();
            Assert.Multiple(() =>
            {
                Assert.That(row.Target, Is.EqualTo(sparrow));
                Assert.That(row.Urgency, Is.EqualTo(WGLiveEventUrgency.Notable), "Nobody's life is at stake with no player aboard.");
                Assert.That(Rows(pair, "wg-live-event-ship-fight"), Is.Empty);
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ASiteIsListedWithThePeopleAtIt()
    {
        await using var pair = await PoolManager.GetServerClient(CrowdSettings);
        var server = pair.Server;
        var entMan = server.EntMan;
        var ground = await pair.CreateTestMap();
        var orbit = await pair.CreateTestMap();
        var other = await server.AddDummySession();

        await server.WaitAssertion(() =>
        {
            var signal = entMan.SpawnAttachedTo("WGPoiSignal", orbit.GridCoords);
            var comp = entMan.EnsureComponent<WGPoiSignalComponent>(signal);
            comp.Ground = ground.MapUid;
            comp.Origin = new Vector2i(50, 50);
            comp.Name = "wg-poi-carcinoma-fountain-of-life";
            entMan.EnsureComponent<WGPlanetPoiComponent>(ground.MapUid).Sites.Add(new WGPlanetPoiSite
            {
                Name = comp.Name,
                Origin = comp.Origin,
                Bounds = new Box2i(45, 45, 55, 55),
                Signal = signal,
            });

            Sample(pair);
            Assert.That(Rows(pair, "wg-live-event-site"), Is.Empty, "A site with nobody at it is listed.");

            Body(pair, pair.Player!, new EntityCoordinates(ground.MapUid, 50.5f, 50.5f));
            var passerBy = Body(pair, other, new EntityCoordinates(ground.MapUid, 80.5f, 50.5f));
            Sample(pair);
            var row = Rows(pair, "wg-live-event-site").Single();
            Assert.Multiple(() =>
            {
                Assert.That(row.Target, Is.EqualTo(signal), "The row should warp to the site, as the site's own does.");
                Assert.That(row.Detail, Does.Contain("Fountain of Life").And.Contain("1 person"), "Somebody outside the site was counted.");
            });

            entMan.System<SharedTransformSystem>().SetCoordinates(passerBy, new EntityCoordinates(ground.MapUid, 48.5f, 50.5f));
            Sample(pair);
            Assert.That(Rows(pair, "wg-live-event-site").Single().Detail, Does.Contain("2 people"));

            entMan.System<MobStateSystem>().ChangeMobState(passerBy, MobState.Dead);
            Sample(pair);
            Assert.That(Rows(pair, "wg-live-event-site").Single().Detail, Does.Contain("1 person"), "The dead are counted.");
            entMan.RemoveComponent<WGPlanetPoiComponent>(ground.MapUid);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A station ordinary ghosts have no warp to gives them nothing, and one row stands for a place.</summary>
    [Test]
    public async Task AStationIsListedUnlessItsWarpIsForAdmins()
    {
        await using var pair = await PoolManager.GetServerClient(CrowdSettings);
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var others = await server.AddDummySessions(2);
        var gathering = server.CfgMan.GetCVar(WGLiveEventCVars.GatheringPeople);

        await server.WaitAssertion(() =>
        {
            var station = Ship(pair, map.MapId, new Vector2(100f, 0f), "Outpost", deed: false);
            var poi = entMan.EnsureComponent<WGTradeStationComponent>(station);
            foreach (var session in others.Append(pair.Player!))
                Body(pair, session, new EntityCoordinates(station, 1.5f, 1.5f));

            Sample(pair);
            Assert.That(Rows(pair, "wg-live-event-station").Single().Detail, Does.Contain("Outpost").And.Contain("3 people"));

            // Caelestinus Central always has people on it.
            var id = poi.Id;
            poi.Id = "Frontier";
            Sample(pair);
            Assert.That(Rows(pair, "wg-live-event-station"), Is.Empty, "Caelestinus Central is listed as busy.");
            poi.Id = id;

            try
            {
                server.CfgMan.SetCVar(WGLiveEventCVars.GatheringPeople, 3);
                Sample(pair);
                Assert.That(Rows(pair, "wg-live-event-gathering"), Has.Count.EqualTo(1));
                Assert.That(Rows(pair, "wg-live-event-station"), Is.Empty, "One place has two rows.");

                poi.Id = "NorthPole";
                Sample(pair);
                Assert.Multiple(() =>
                {
                    Assert.That(Rows(pair, "wg-live-event-gathering"), Is.Empty, "A hidden point of interest is given away.");
                    var row = Rows(pair, "wg-live-event-gathering", admin: true).Single();
                    Assert.That(row.AdminOnly, Is.True);
                    Assert.That(row.Detail, Does.Contain("3 people"));

                    var list = server.System<GhostOrbitSystem>().BuildTargets(EntityUid.Invalid, isAdmin: false);
                    Assert.That(list.Where(target => target.AdminOnly), Is.Empty, "An ordinary ghost's list holds something for admins only.");
                });
            }
            finally
            {
                server.CfgMan.SetCVar(WGLiveEventCVars.GatheringPeople, gathering);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>With room for one of a kind, neither a cloaked ship nor an admins' station takes it from what all may see.</summary>
    [Test]
    public async Task HiddenPlacesCrowdOutNothing()
    {
        await using var pair = await PoolManager.GetServerClient(CrowdSettings);
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var others = await server.AddDummySessions(2);
        var perKind = server.CfgMan.GetCVar(WGLiveEventCVars.PerKind);
        var stationPeople = server.CfgMan.GetCVar(WGLiveEventCVars.StationPeople);

        await server.WaitAssertion(() =>
        {
            var secret = Ship(pair, map.MapId, new Vector2(100f, 0f), "Secret Outpost", deed: false);
            entMan.EnsureComponent<WGTradeStationComponent>(secret).Id = "NorthPole";
            var open = Ship(pair, map.MapId, new Vector2(200f, 0f), "Outpost", deed: false);
            entMan.EnsureComponent<WGTradeStationComponent>(open);
            var cloaked = Ship(pair, map.MapId, new Vector2(300f, 0f), "Sparrow");
            Cloak(entMan, cloaked);

            foreach (var session in others)
                Body(pair, session, new EntityCoordinates(secret, 1.5f, 1.5f));

            Body(pair, pair.Player!, new EntityCoordinates(open, 1.5f, 1.5f));
            Anomaly(cloaked, 0.9f);
            Anomaly(secret, 0.8f);
            var mild = Anomaly(open, 0.3f);

            try
            {
                server.CfgMan.SetCVar(WGLiveEventCVars.PerKind, 1);
                server.CfgMan.SetCVar(WGLiveEventCVars.StationPeople, 1);
                Sample(pair);
                Assert.Multiple(() =>
                {
                    Assert.That(Rows(pair, "wg-live-event-station").Select(row => row.Target), Is.EqualTo(new[] { open }),
                        "A busier station for admins only took the place of the one all may see.");
                    Assert.That(Rows(pair, "wg-live-event-anomaly").Select(row => row.Target), Is.EqualTo(new[] { mild }),
                        "Worse anomalies out of sight took the place of the one all may see.");
                });
            }
            finally
            {
                server.CfgMan.SetCVar(WGLiveEventCVars.PerKind, perKind);
                server.CfgMan.SetCVar(WGLiveEventCVars.StationPeople, stationPeople);
            }
        });

        await pair.CleanReturnAsync();
        return;

        EntityUid Anomaly(EntityUid grid, float severity)
        {
            var anomaly = entMan.SpawnAttachedTo("AnomalyPyroclastic", new EntityCoordinates(grid, 3.5f, 3.5f));
            entMan.System<SharedAnomalySystem>().ChangeAnomalySeverity(anomaly, severity - entMan.GetComponent<AnomalyComponent>(anomaly).Severity);
            return anomaly;
        }
    }

    [Test]
    public async Task HurtingPlayersIsCloseCombatButSurgeryIsNot()
    {
        await using var pair = await PoolManager.GetServerClient(CrowdSettings);
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var other = await server.AddDummySession();
        EntityUid ship = default, victim = default, attacker = default;

        await server.WaitPost(() =>
        {
            ship = Ship(pair, map.MapId, new Vector2(100f, 0f), "Sparrow");
            victim = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(ship, 1.5f, 1.5f));
            attacker = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(ship, 2.5f, 1.5f));
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            server.PlayerMan.SetAttachedEntity(pair.Player!, victim);
            server.PlayerMan.SetAttachedEntity(other, attacker);
            var modes = entMan.System<SharedCombatModeSystem>();

            modes.SetInCombatMode(attacker, false);
            Hurt();
            Sample(pair);
            Assert.That(Rows(pair, "wg-live-event-combat"), Is.Empty, "Someone hurt by a hand not raised against them is not a fight.");

            modes.SetInCombatMode(attacker, true);
            Hurt();
            Sample(pair);
            var row = Rows(pair, "wg-live-event-combat").Single();
            Assert.Multiple(() =>
            {
                Assert.That(new[] { victim, attacker }, Does.Contain(row.Target));
                Assert.That(row.Detail, Does.StartWith("2 ").And.Contain("Sparrow"));
            });

            // Whoever ducks into a cloaked ship is out of the count, which leaves nobody to fight.
            var cloaked = Ship(pair, map.MapId, new Vector2(110f, 0f), "Hawk");
            Cloak(entMan, cloaked);
            entMan.System<SharedTransformSystem>().SetCoordinates(attacker, new EntityCoordinates(cloaked, 1.5f, 1.5f));
            Sample(pair);
            Assert.That(Rows(pair, "wg-live-event-combat"), Is.Empty, "A fighter aboard a cloaked ship is counted.");
            Cloak(entMan, cloaked, false);
            Sample(pair);
            Assert.That(Rows(pair, "wg-live-event-combat"), Has.Count.EqualTo(1));
        });

        await pair.CleanReturnAsync();
        return;

        void Hurt()
        {
            var blunt = server.ProtoMan.Index<DamageTypePrototype>("Blunt");
            for (var i = 0; i < 8; i++)
                entMan.System<DamageableSystem>().TryChangeDamage(victim, new DamageSpecifier(blunt, 2), ignoreResistances: true, origin: attacker);
        }
    }

    [Test]
    public async Task ACrewsAlarmOverAPlayerAboardIsABoarding()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var ship = Ship(pair, map.MapId, new Vector2(100f, 0f), "Sparrow");
            var hostileShip = Ship(pair, map.MapId, new Vector2(200f, 0f), "Hawk");
            var boarder = Body(pair, pair.Player!, new EntityCoordinates(ship, 1.5f, 1.5f));
            Sample(pair);

            var ships = new WGCrewAlertEvent(ship, "test", new[] { hostileShip });
            entMan.EventBus.RaiseLocalEvent(ship, ref ships, true);
            Sample(pair);
            Assert.That(Rows(pair, "wg-live-event-boarding"), Is.Empty, "A hostile ship outside is no boarding.");

            var alarm = new WGCrewAlertEvent(ship, "test", new[] { boarder });
            entMan.EventBus.RaiseLocalEvent(ship, ref alarm, true);
            Sample(pair);
            var row = Rows(pair, "wg-live-event-boarding").Single();
            Assert.Multiple(() =>
            {
                Assert.That(row.Target, Is.EqualTo(ship));
                Assert.That(row.Detail, Does.Contain("1 boarder"));
            });

            // The crew raises no second alarm over a boarder, so one who hides has to be remembered.
            Hide(entMan, boarder);
            Sample(pair);
            Assert.That(Rows(pair, "wg-live-event-boarding"), Is.Empty, "A stealthed boarder is counted.");
            Hide(entMan, boarder, false);
            Sample(pair);
            Assert.That(Rows(pair, "wg-live-event-boarding").Single().Detail, Does.Contain("1 boarder"), "A boarder who hid for a while was forgotten.");

            var cleared = new WGCrewAlertClearedEvent(ship, "test");
            entMan.EventBus.RaiseLocalEvent(ship, ref cleared, true);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A raid is listed while a raider lives aboard, and not on the raid's clock alone, which nothing resets.</summary>
    [Test]
    public async Task ARaidIsOverOnceItsShipGivesUpOrItsBoardersAreDead()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var prey = Ship(pair, map.MapId, new Vector2(100f, 0f), "Sparrow");
            var raider = Ship(pair, map.MapId, new Vector2(200f, 0f), "Hawk");
            var boarder = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(prey, 1.5f, 1.5f));
            var encounter = entMan.Spawn(null, MapCoordinates.Nullspace);
            var state = new WGEncounterShipState { Grid = raider, Boarded = prey, RaidEnds = TimeSpan.MaxValue };
            state.BoardingParty[boarder] = null;
            entMan.AddComponent<WGEncounterComponent>(encounter).Ships["raider"] = state;

            Sample(pair);
            var row = Rows(pair, "wg-live-event-boarding").Single();
            Assert.Multiple(() =>
            {
                Assert.That(row.Target, Is.EqualTo(prey));
                Assert.That(row.Detail, Does.Contain("Sparrow").And.Contain("Hawk"));
            });

            state.Surrendered = true;
            Sample(pair);
            Assert.That(Rows(pair, "wg-live-event-boarding"), Is.Empty, "A raider that surrendered is still boarding.");
            state.Surrendered = false;

            state.Removed = true;
            Sample(pair);
            Assert.That(Rows(pair, "wg-live-event-boarding"), Is.Empty, "A raider taken out of its encounter is still boarding.");
            state.Removed = false;

            Sample(pair);
            Assert.That(Rows(pair, "wg-live-event-boarding"), Has.Count.EqualTo(1));
            entMan.System<MobStateSystem>().ChangeMobState(boarder, MobState.Dead);
            Sample(pair);
            Assert.That(Rows(pair, "wg-live-event-boarding"), Is.Empty, "Cast off with its boarders dead, the raid still goes on.");
            entMan.DeleteEntity(encounter);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The name of a point of interest without a warp for ghosts stays with admins, whichever ship the row is about.</summary>
    [Test]
    public async Task AHiddenStationIsNotNamedInAFightOrACrash()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var sparrow = Ship(pair, map.MapId, new Vector2(100f, 0f), "Sparrow");
            var hidden = Ship(pair, map.MapId, new Vector2(200f, 0f), "Secret Outpost", deed: false);
            entMan.EnsureComponent<WGTradeStationComponent>(hidden).Id = "NorthPole";
            Body(pair, pair.Player!, new EntityCoordinates(sparrow, 1.5f, 1.5f));
            Sample(pair);

            var ev = new WGShipCollisionEvent(sparrow, hidden, 40f, 0f, 40f);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
            for (var i = 0; i < 3; i++)
                Shoot(entMan, sparrow, hidden);

            Sample(pair);
            foreach (var title in new[] { "wg-live-event-crash", "wg-live-event-ship-under-fire" })
            {
                var row = Rows(pair, title, admin: true).Single();
                Assert.Multiple(() =>
                {
                    Assert.That(row.Target, Is.EqualTo(sparrow));
                    Assert.That(row.Detail, Does.Contain("Secret Outpost"));
                    Assert.That(Rows(pair, title), Is.Empty, $"{title} names a hidden point of interest to every ghost.");
                });
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A ship of a hidden encounter is for admins, as in the ghost list, until the encounter is revealed.</summary>
    [Test]
    public async Task AHiddenEncountersFightIsForAdminsUntilItIsRevealed()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var sparrow = Ship(pair, map.MapId, new Vector2(100f, 0f), "Sparrow");
            var hawk = Ship(pair, map.MapId, new Vector2(200f, 0f), "Hawk", deed: false);
            var crow = Ship(pair, map.MapId, new Vector2(300f, 0f), "Crow");
            var encounter = entMan.Spawn(null, MapCoordinates.Nullspace);
            var comp = entMan.AddComponent<WGEncounterComponent>(encounter);
            comp.Hidden = true;
            entMan.EnsureComponent<WGEncounterGridComponent>(hawk).Encounter = encounter;

            for (var i = 0; i < 3; i++)
                Shoot(entMan, sparrow, hawk);

            Sample(pair);
            Assert.Multiple(() =>
            {
                Assert.That(Rows(pair, "wg-live-event-ship-under-fire"), Is.Empty, "A hidden encounter is given away.");
                Assert.That(Rows(pair, "wg-live-event-ship-under-fire", admin: true).Single().Detail, Does.Contain("Hawk"));
            });

            // With another ship in the fight there is a row for all, which leaves the hidden one out.
            Shoot(entMan, sparrow, crow);
            Sample(pair);
            Assert.That(Rows(pair, "wg-live-event-ship-under-fire").Single().Detail,
                Does.Contain("Crow").And.Not.Contain("Hawk").And.Not.Contain("more"));

            comp.Hidden = false;
            Sample(pair);
            Assert.That(Rows(pair, "wg-live-event-ship-under-fire").Single().Detail, Does.Contain("Hawk"), "A revealed encounter is still held back.");
            entMan.DeleteEntity(encounter);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheLastOneAliveAboardIsListed()
    {
        await using var pair = await PoolManager.GetServerClient(CrowdSettings);
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var others = await server.AddDummySessions(2);
        var absent = await server.AddDummySession();

        await server.WaitAssertion(() =>
        {
            var minds = entMan.System<SharedMindSystem>();
            var mobs = entMan.System<MobStateSystem>();
            var ship = Ship(pair, map.MapId, new Vector2(100f, 0f), "Sparrow");
            Body(pair, pair.Player!, new EntityCoordinates(ship, 1.5f, 1.5f));
            var dead = new List<EntityUid>();
            for (var i = 0; i < others.Length; i++)
            {
                var body = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(ship, 2.5f, 1.5f));
                dead.Add(body);
                minds.TransferTo(minds.CreateMind(others[i].UserId), body);
                mobs.ChangeMobState(body, MobState.Dead);
                Sample(pair);
                Assert.That(Rows(pair, "wg-live-event-last-alive"), Has.Count.EqualTo(i), "One death alone makes nobody the last one.");
            }

            var row = Rows(pair, "wg-live-event-last-alive").Single();
            Assert.Multiple(() =>
            {
                Assert.That(row.Target, Is.EqualTo(ship));
                Assert.That(row.Detail, Does.Contain("Sparrow").And.Contain("2 dead"));
            });

            Hide(entMan, dead[0]);
            Sample(pair);
            Assert.That(Rows(pair, "wg-live-event-last-alive"), Is.Empty, "A stealthed body is counted among the dead.");
            Hide(entMan, dead[0], false);
            Sample(pair);
            Assert.That(Rows(pair, "wg-live-event-last-alive").Single().Detail, Does.Contain("2 dead"), "A body back in sight no longer counts.");
            server.System<WGLiveEventSystem>().End($"last-alive:{ship}");

            // Alive with nobody at the keys, they are still a survivor.
            var asleep = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(ship, 3.5f, 1.5f));
            minds.TransferTo(minds.CreateMind(absent.UserId), asleep);
            server.PlayerMan.SetAttachedEntity(absent, null);
            Sample(pair);
            Assert.That(Rows(pair, "wg-live-event-last-alive"), Is.Empty, "A disconnected survivor aboard was left out.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SurgeryOnADyingPlayerIsListed()
    {
        await using var pair = await PoolManager.GetServerClient(CrowdSettings);
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid patient = default, surgeon = default;

        await server.WaitPost(() =>
        {
            patient = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            surgeon = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            var minds = entMan.System<SharedMindSystem>();
            minds.TransferTo(minds.CreateMind(pair.Client.User!.Value), patient);
            var part = entMan.System<SharedBodySystem>().GetBodyChildren(patient).First().Id;
            var step = new SurgeryDoAfterEvent("WGSurgeryStopBleeding", "WGSurgeryStepSutureBleeding");
            var args = new DoAfterArgs(entMan, surgeon, TimeSpan.FromSeconds(60), step, patient, part);
            Assert.That(entMan.System<SharedDoAfterSystem>().TryStartDoAfter(args, out var id), Is.True);

            entMan.System<MobStateSystem>().ChangeMobState(patient, MobState.Alive);
            Sample(pair);
            Assert.That(Rows(pair, "wg-live-event-operation"), Is.Empty, "A patient in no danger is no event.");

            entMan.System<MobStateSystem>().ChangeMobState(patient, MobState.Critical);
            Sample(pair);
            Assert.That(Rows(pair, "wg-live-event-operation").Single().Target, Is.EqualTo(patient));

            entMan.System<MobStateSystem>().ChangeMobState(patient, MobState.Alive);
            Sample(pair);
            Assert.That(Rows(pair, "wg-live-event-operation"), Is.Empty, "A patient who has recovered is still listed as critical.");
            entMan.System<SharedDoAfterSystem>().Cancel(id);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AnAnomalyIsMoreUrgentTheNearerItIsToSupercritical()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var anomaly = entMan.SpawnAttachedTo("AnomalyPyroclastic", map.GridCoords);
            var system = entMan.System<SharedAnomalySystem>();
            foreach (var (severity, urgency) in new[] { (0.2f, WGLiveEventUrgency.Quiet), (0.6f, WGLiveEventUrgency.Notable), (0.95f, WGLiveEventUrgency.Urgent) })
            {
                system.ChangeAnomalySeverity(anomaly, severity - entMan.GetComponent<AnomalyComponent>(anomaly).Severity);
                Sample(pair);
                var row = Rows(pair, "wg-live-event-anomaly").Single(ev => ev.Target == anomaly);
                Assert.That(row.Urgency, Is.EqualTo(urgency), $"At severity {severity}.");
                Assert.That(row.Detail, Does.Contain("%"));
            }

            // In today's menu it is a row like any other point of interest, with how urgent it is and since when.
            var target = server.System<GhostOrbitSystem>().BuildTargets(EntityUid.Invalid, isAdmin: false)
                .Single(row => row.Entity == entMan.GetNetEntity(anomaly));
            Assert.Multiple(() =>
            {
                Assert.That(target.Category, Is.EqualTo(GhostOrbitCategory.Interest));
                Assert.That(target.Urgency, Is.EqualTo(WGLiveEventUrgency.Urgent));
                Assert.That(target.StartedAt, Is.EqualTo(server.Timing.CurTime));
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AReactorIsListedWhileHotAndOnceItMelts()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var ship = Ship(pair, map.MapId, new Vector2(100f, 0f), "Sparrow");
            var uid = entMan.SpawnAttachedTo("NuclearReactorSmall", new EntityCoordinates(ship, 2.5f, 2.5f));
            var reactor = entMan.GetComponent<NuclearReactorComponent>(uid);

            reactor.Melted = true;
            Sample(pair);
            Assert.That(Rows(pair, "wg-live-event-meltdown"), Is.Empty, "A reactor that was slag from the start is no news.");
            reactor.Melted = false;

            reactor.Temperature = reactor.ReactorOverheatTemp + 10;
            Sample(pair);
            var row = Rows(pair, "wg-live-event-reactor").Single();
            Assert.Multiple(() =>
            {
                Assert.That(row.Target, Is.EqualTo(uid));
                Assert.That(row.Urgency, Is.EqualTo(WGLiveEventUrgency.Notable));
                Assert.That(row.Detail, Does.Contain("Sparrow"));
            });

            reactor.Temperature = reactor.ReactorFireTemp + 10;
            Sample(pair);
            Assert.That(Rows(pair, "wg-live-event-reactor").Single().Urgency, Is.EqualTo(WGLiveEventUrgency.Urgent));

            reactor.Melted = true;
            Sample(pair);
            Assert.That(Rows(pair, "wg-live-event-meltdown"), Has.Count.EqualTo(1));
            entMan.DeleteEntity(uid);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ARoomVentingWithSomebodyAboardIsListed()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var server = pair.Server;
        var entMan = server.EntMan;
        var atmos = server.System<AtmosphereSystem>();
        var map = await pair.CreateTestMap();
        EntityUid ship = default;

        await server.WaitPost(() =>
        {
            ship = Ship(pair, map.MapId, new Vector2(100f, 0f), "Sparrow");
            entMan.EnsureComponent<GridAtmosphereComponent>(ship);
        });
        await server.WaitRunTicks(30);

        // No air to vent, so the calls below are the only venting: open floor all round is one room beside space.
        await server.WaitPost(() => atmos.WGBreachLooping(ship, Tile()));
        await pair.RunSeconds(2);
        await server.WaitAssertion(() =>
        {
            atmos.WGBreachLooping(ship, Tile());
            Sample(pair);
            Assert.That(Rows(pair, "wg-live-event-breach"), Is.Empty, "An empty ship losing its air is no event.");

            Body(pair, pair.Player!, new EntityCoordinates(ship, 1.5f, 1.5f));
            Sample(pair);
            var row = Rows(pair, "wg-live-event-breach").Single();
            Assert.Multiple(() =>
            {
                Assert.That(row.Target, Is.EqualTo(ship));
                Assert.That(row.Detail, Does.Contain("Sparrow").And.Contain("1 aboard"));
            });
        });

        await pair.CleanReturnAsync();
        return;

        TileAtmosphere Tile()
        {
#pragma warning disable RA0002
            return entMan.GetComponent<GridAtmosphereComponent>(ship).Tiles[new Vector2i(2, 2)];
#pragma warning restore RA0002
        }
    }

    [Test]
    public async Task ASandMawsCatchIsListed()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var maw = entMan.SpawnAttachedTo(null, map.GridCoords);
            var grip = entMan.EnsureComponent<WGSandMawGripComponent>(entMan.SpawnAttachedTo(null, map.GridCoords));
            grip.Maw = maw;
            grip.Victim = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            Sample(pair);
            Assert.That(Rows(pair, "wg-live-event-sand-maw"), Is.Empty, "A maw eating wildlife is no event.");

            server.PlayerMan.SetAttachedEntity(pair.Player!, grip.Victim);
            Sample(pair);
            Assert.That(Rows(pair, "wg-live-event-sand-maw").Single().Target, Is.EqualTo(maw));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ACrashAtSpeedAndAShipbreakingAreListed()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var sparrow = Ship(pair, map.MapId, new Vector2(100f, 0f), "Sparrow");
            var hawk = Ship(pair, map.MapId, new Vector2(200f, 0f), "Hawk");
            Body(pair, pair.Player!, new EntityCoordinates(sparrow, 1.5f, 1.5f));
            Sample(pair);

            Collide(sparrow, hawk, 3f);
            Assert.That(Rows(pair, "wg-live-event-crash"), Is.Empty, "A bump is no crash.");

            Collide(sparrow, hawk, 40f);
            Collide(hawk, sparrow, 40f);
            var crash = Rows(pair, "wg-live-event-crash").Single();
            Assert.Multiple(() =>
            {
                Assert.That(crash.Target, Is.EqualTo(sparrow), "The ship with somebody aboard is the one to watch.");
                Assert.That(crash.Detail, Does.Contain("Sparrow").And.Contain("Hawk"));
            });

            // A crash stays up for a minute, and the other ship can cloak in the meantime.
            Cloak(entMan, hawk);
            Assert.That(Rows(pair, "wg-live-event-crash"), Is.Empty, "A ship that has cloaked is still named in the crash.");
            Cloak(entMan, hawk, false);

            var console = entMan.SpawnAttachedTo(null, map.GridCoords);
            var job = entMan.EnsureComponent<WGDrydockJobComponent>(console);
            job.Ship = hawk;
            job.Started = true;
            job.Total = 4;
            job.Done = 1;
            Sample(pair);
            Assert.That(Rows(pair, "wg-live-event-shipbreaking"), Is.Empty, "A repair is no shipbreaking.");

            job.Break = true;
            Sample(pair);
            Assert.That(Rows(pair, "wg-live-event-shipbreaking").Single().Detail, Does.Contain("25%"));
            entMan.DeleteEntity(console);
        });

        await pair.CleanReturnAsync();
        return;

        void Collide(EntityUid ship, EntityUid other, float speed)
        {
            var ev = new WGShipCollisionEvent(ship, other, speed, 0f, speed);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
        }
    }

    /// <summary>Whoever an event is about keeps their own row: a gathering doesn't take a player off the list.</summary>
    [Test]
    public async Task APlayerAnEventIsAboutIsStillListed()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var body = Body(pair, pair.Player!, map.GridCoords);
            server.System<WGLiveEventSystem>().Report("test:1",
                new WGLiveEvent(body, "wg-live-event-gathering", null, WGLiveEventUrgency.Quiet, server.Timing.CurTime), TimeSpan.FromMinutes(1));
            var rows = server.System<GhostOrbitSystem>().BuildTargets(EntityUid.Invalid, isAdmin: false)
                .Where(target => target.Entity == entMan.GetNetEntity(body))
                .Select(target => target.Category);
            Assert.That(rows, Is.EquivalentTo(new[] { GhostOrbitCategory.Interest, GhostOrbitCategory.Alive }));
        });

        await pair.CleanReturnAsync();
    }

    private static void Sample(TestPair pair)
    {
        pair.Server.System<WGLivePeopleSystem>().Sample();
    }

    private static List<WGLiveEvent> Rows(TestPair pair, string title, bool admin = false)
    {
        return pair.Server.System<WGLiveEventSystem>().Active(admin).Where(ev => ev.Title.Id == title).ToList();
    }

    private static EntityUid Body(TestPair pair, ICommonSession session, EntityCoordinates at)
    {
        var body = pair.Server.EntMan.SpawnAttachedTo("MobHuman", at);
        pair.Server.PlayerMan.SetAttachedEntity(session, body);
        return body;
    }

    /// <summary>A 5 by 5 deck with a name, and a deed unless it is to be nobody's.</summary>
    private static EntityUid Ship(TestPair pair, MapId map, Vector2 at, string name, bool deed = true)
    {
        var entMan = pair.Server.EntMan;
        var maps = entMan.System<SharedMapSystem>();
        var grid = maps.CreateGridEntity(map);
        var plating = pair.Server.ResolveDependency<ITileDefinitionManager>()["Plating"];
        var tiles = new List<(Vector2i, Tile)>();
        for (var x = 0; x < 5; x++)
        {
            for (var y = 0; y < 5; y++)
                tiles.Add((new Vector2i(x, y), new Tile(plating.TileId)));
        }

        maps.SetTiles(grid.Owner, grid.Comp, tiles);
        entMan.System<SharedTransformSystem>().SetWorldPosition(grid.Owner, at);
        entMan.System<MetaDataSystem>().SetEntityName(grid.Owner, name);
        if (deed)
            entMan.EnsureComponent<ShuttleDeedComponent>(grid.Owner);

        return grid.Owner;
    }

    private static void Cloak(IEntityManager entMan, EntityUid ship, bool cloaked = true)
    {
        var shuttles = entMan.System<SharedShuttleSystem>();
        if (cloaked)
            shuttles.AddIFFFlag(ship, IFFFlags.Hide);
        else
            shuttles.RemoveIFFFlag(ship, IFFFlags.Hide);
    }

    private static void Hide(IEntityManager entMan, EntityUid body, bool hidden = true)
    {
        entMan.EnsureComponent<StealthComponent>(body);
        entMan.System<SharedStealthSystem>().SetVisibility(body, hidden ? -1f : 1f);
    }

    private static void Shoot(IEntityManager entMan, EntityUid victim, EntityUid attacker)
    {
        var hit = new WGCrewHullHitEvent(victim, attacker, 20f);
        entMan.EventBus.RaiseLocalEvent(victim, ref hit, true);
    }
}
