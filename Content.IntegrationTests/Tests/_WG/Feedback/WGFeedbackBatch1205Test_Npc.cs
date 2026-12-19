#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.AdsIncursion;
using Content.Server._NF.Station.Components;
using Content.Server._WG.AdsIncursion.Systems;
using Content.Server._WG.BattleLoad;
using Content.Server._WG.CodaSites;
using Content.Server._WG.Cyborgs;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.LogInvestigator;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.Planets;
using Content.Server._WG.PunkGraffiti;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Server.NPC.HTN;
using Content.Server.Shuttles.Components;
using Content.Server.Spawners.Components;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.NpcCrew;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Follower;
using Content.Shared.Follower.Components;
using Content.Shared.Mind;
using Content.Shared.Mobs.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Station.Components;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Events;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Feedback;

/// <summary>Bug reports from the 2026-12-05 feedback export: NPC crews, Coda sites, ghosts and logs.</summary>
[TestFixture]
public sealed class WGFeedbackBatch1205NpcTest
{
    /// <summary>#1619: a pilot who is Downed (conscious, on the floor) no longer holds the helm.</summary>
    [Test]
    public async Task DownedPilotLetsGoOfHelmTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        EntityUid pilot = default, helm = default;
        await server.WaitPost(() =>
        {
            var em = server.EntMan;
            var grid = map.Grid;
            var mapSystem = server.System<SharedMapSystem>();
            for (var x = 0; x < 5; x++)
            {
                mapSystem.SetTile(grid.Owner, grid.Comp, new Vector2i(x, 0), map.Tile.Tile);
            }

            em.EnsureComponent<ShuttleComponent>(grid.Owner);
            helm = em.SpawnAtPosition("WGTestHelm", new EntityCoordinates(grid.Owner, new Vector2(2.5f, 0.5f)));
            pilot = server.System<WGCrewSystem>().SpawnCrewman(WGCrewRoles.Pilot,
                new EntityCoordinates(grid.Owner, new Vector2(1.5f, 0.5f)), "test")!.Value;
            em.GetComponent<HTNComponent>(pilot).Enabled = false;
        });

        // The power net solves every half second, so a helm just spawned isn't powered, and so not usable, at once.
        var usable = false;
        for (var waited = 0; waited < 120 && !usable; waited += 5)
        {
            await server.WaitRunTicks(5);
            await server.WaitPost(() => usable = server.System<WGPilotDutySystem>().TryFindHelm(pilot, out var found) && found == helm);
        }

        Assert.That(usable, Is.True, "the test helm never became usable to the pilot.");

        await server.WaitAssertion(() =>
        {
            var pilots = server.System<WGPilotDutySystem>();
            Assert.That(pilots.TryTakeHelm(pilot, helm), Is.True, "the pilot can't take the test helm, so this test checks nothing");
            Assert.That(pilots.CanHoldHelm(pilot), Is.True);

            server.EntMan.AddComponent<WolfmedDownedComponent>(pilot);
            Assert.That(pilots.CanHoldHelm(pilot), Is.False, "a Downed pilot keeps flying his ship.");

            pilots.ReleaseHelm(pilot);
            Assert.That(pilots.TryTakeHelm(pilot, helm), Is.False, "a Downed pilot takes the helm again.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// #1694 and #1702: a round-start faction ship (no deed, its station a vessel's) is a player ship; a station and
    /// unclaimed debris are not.
    /// </summary>
    [Test]
    public async Task PlayerShipHelperTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var ships = server.System<WGPlayerShipSystem>();
            var mapSystem = server.System<SharedMapSystem>();

            var loose = mapSystem.CreateGridEntity(map.MapId).Owner;
            var debris = mapSystem.CreateGridEntity(map.MapId).Owner;
            em.AddComponent<WGLooseDebrisComponent>(debris);

            var outpost = em.Spawn(null, MapCoordinates.Nullspace);
            var stationGrid = mapSystem.CreateGridEntity(map.MapId).Owner;
            em.AddComponent<StationMemberComponent>(stationGrid).Station = outpost;

            var vessel = em.Spawn(null, MapCoordinates.Nullspace);
            em.AddComponent<ExtraShuttleInformationComponent>(vessel);
            var roundStartShip = mapSystem.CreateGridEntity(map.MapId).Owner;
            em.AddComponent<StationMemberComponent>(roundStartShip).Station = vessel;

            var encounter = mapSystem.CreateGridEntity(map.MapId).Owner;
            em.AddComponent<WGEncounterGridComponent>(encounter);

            Assert.Multiple(() =>
            {
                Assert.That(ships.IsPlayerShip(loose), Is.True, "a plain hull isn't a player ship.");
                Assert.That(ships.IsPlayerShip(debris), Is.False, "#1702: unclaimed debris counts as a player ship.");
                Assert.That(ships.IsStation(stationGrid), Is.True);
                Assert.That(ships.IsPlayerShip(stationGrid), Is.False, "a station counts as a player ship.");
                Assert.That(ships.IsStation(roundStartShip), Is.False, "#1694: a round-start faction ship counts as a station.");
                Assert.That(ships.IsPlayerShip(roundStartShip), Is.True, "#1694: a round-start faction ship isn't a player ship.");
                Assert.That(ships.IsPlayerShip(encounter), Is.False, "an encounter's own hull counts as a player ship.");
            });

            em.DeleteEntity(outpost);
            em.DeleteEntity(vessel);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// #1781: an NPC ship's AI core is no ghost role once the ship is set up; the abandoned-core reopener leaves it shut,
    /// and a core rebuilt there (as a ship repair does) is never a ghost role, not even in the tick it spawns.
    /// </summary>
    [Test]
    public async Task EncounterHullLosesGhostRolesTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        EntityUid core = default, brain = default;
        await server.WaitPost(() =>
        {
            core = server.EntMan.SpawnAttachedTo("PlayerStationAiTSFMC", map.GridCoords);
            Assert.That(server.System<SharedStationAiSystem>().TryGetHeld(new Entity<StationAiCoreComponent?>(core, null), out brain),
                "The core spawned empty.");
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var reopener = server.System<WGAiCoreGhostRoleSystem>();
            Assert.That(em.HasComponent<GhostRoleComponent>(brain), Is.True, "the AI brain is no ghost role, so this test checks nothing");

            server.System<WGEncounterSystem>().StripGhostRoles(map.Grid.Owner);
            Assert.That(em.HasComponent<GhostRoleComponent>(brain), Is.False, "the AI core on an NPC ship is still a ghost role.");
            Assert.That(em.HasComponent<GhostTakeoverAvailableComponent>(brain), Is.False);

            reopener.Check();
            Assert.That(em.HasComponent<GhostRoleComponent>(brain), Is.False, "the abandoned-core reopener gave the NPC core its role back.");

            // A core rebuilt there, as a ship repair does, is no ghost role from the tick it spawns: no reopener check runs.
            var roles = server.System<GhostRoleSystem>();
            var listed = roles.GetGhostRoleCount();
            var rebuilt = em.SpawnAttachedTo("PlayerStationAiVessel", map.GridCoords);
            Assert.That(server.System<SharedStationAiSystem>().TryGetHeld(new Entity<StationAiCoreComponent?>(rebuilt, null), out var rebuiltBrain),
                "The rebuilt core spawned empty.");
            Assert.That(Running<GhostRoleComponent>(rebuiltBrain), Is.False, "a core rebuilt on an NPC ship is a ghost role when it spawns.");
            Assert.That(Running<GhostTakeoverAvailableComponent>(rebuiltBrain), Is.False);
            Assert.That(roles.GetGhostRoleCount(), Is.EqualTo(listed), "a core rebuilt on an NPC ship is on the ghost role list.");

            bool Running<T>(EntityUid uid) where T : IComponent
            {
                return em.TryGetComponent<T>(uid, out var comp) && comp.LifeStage <= ComponentLifeStage.Running;
            }

            em.DeleteEntity(rebuilt);
            em.DeleteEntity(core);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>#1760: a punk tags a spot once; a second tag there spawns no more holo graffiti.</summary>
    [Test]
    public async Task VandalTagsSpotOnceTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var proto = server.ProtoMan.Index<EntityPrototype>("MobPunkGangerMeleeT1");
            Assert.That(proto.TryComp<TimedSpawnerComponent>(out var timed, em.ComponentFactory), Is.True);
            Assert.That(timed!.Prototypes, Does.Contain(new EntProtoId("WGSpawnerHoloGraffitiVandal")),
                "punks still spawn the unchecked graffiti spawner.");

            em.SpawnAtPosition("WGSpawnerHoloGraffitiVandal", map.GridCoords);
            Assert.That(CountGraffiti(), Is.EqualTo(1), "the first tag on a clear spot spawned no graffiti.");

            em.SpawnAtPosition("WGSpawnerHoloGraffitiVandal", map.GridCoords);
            em.SpawnAtPosition("WGSpawnerHoloGraffitiVandal", map.GridCoords);
            Assert.That(CountGraffiti(), Is.EqualTo(1), "punks stack holo graffiti on a spot already tagged.");

            int CountGraffiti()
            {
                return server.System<EntityLookupSystem>().GetEntitiesInRange(map.GridCoords, 2f)
                    .Count(uid => em.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID is { } id
                                  && (id.StartsWith("HoloGraffitiSimple") || id.StartsWith("HoloGraffitiHighlighted")));
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>#1705: preparing the Hospice clears out the hospital map's punk gang and its leader's ghost role.</summary>
    [Test]
    public async Task HospiceClearsPunkGangTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        EntityUid punk = default, leader = default;
        await server.WaitPost(() =>
        {
            var em = server.EntMan;
            punk = em.SpawnAtPosition("MobPunkGangerMeleeT1", map.GridCoords);
            leader = em.SpawnAtPosition("MobPunkGangerLeader", map.GridCoords);
            server.System<WGCodaSiteSystem>().PrepareHospice(map.Grid.Owner);
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(server.EntMan.Deleted(punk), Is.True, "a punk is still squatting in the Hospice.");
            Assert.That(server.EntMan.Deleted(leader), Is.True, "the Punk Leader ghost role is still in the Hospice.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>#1823: Logs on a player's ghost or body resolve to that player.</summary>
    [Test]
    public async Task LogsResolveEntityToPlayerTest()
    {
        // A real player: a mind can only be given to a user the server knows. Dirty, as his mind is moved.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var user = pair.Player!.UserId;

        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var minds = server.System<SharedMindSystem>();
            var body = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            var ghost = em.SpawnAttachedTo("MobObserver", map.GridCoords);
            var thing = em.SpawnAttachedTo(null, map.GridCoords);
            var mind = minds.CreateMind(user);
            minds.TransferTo(mind, body);
            minds.Visit(mind, ghost);

            Assert.Multiple(() =>
            {
                // The player is in the ghost; the body he left is found through its mind.
                Assert.That(em.HasComponent<ActorComponent>(body), Is.False, "the player is still in his body, so the mind path is untested");
                Assert.That(LogInvestigatorEui.PlayerOf(em, ghost), Is.EqualTo(user.UserId), "Logs on a ghost don't find its player.");
                Assert.That(LogInvestigatorEui.PlayerOf(em, body), Is.EqualTo(user.UserId), "Logs on a body don't find its player.");
                Assert.That(LogInvestigatorEui.PlayerOf(em, thing), Is.Null);
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>#1741: saving one entity leaves a ghost orbiting something else on the map alone.</summary>
    [Test]
    public async Task SaveKeepsUnrelatedOrbitTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var follower = server.System<FollowerSystem>();
            var saved = em.SpawnAttachedTo("Crowbar", map.GridCoords);
            var orbited = em.SpawnAttachedTo("Crowbar", map.GridCoords);
            var ghost = em.SpawnAttachedTo("MobObserver", map.GridCoords);
            Assert.That(em.GetComponent<MetaDataComponent>(ghost).EntityPrototype!.MapSavable, Is.False,
                "ghosts are map-savable, so this test checks nothing");

            follower.StartFollowingEntity(ghost, orbited);
            em.EventBus.RaiseEvent(EventSource.Local,
                new BeforeSerializationEvent(new HashSet<EntityUid> { saved }, new HashSet<MapId> { map.MapId }));
            Assert.That(em.TryGetComponent<FollowerComponent>(ghost, out var orbit) && orbit.Following == orbited, Is.True,
                "saving an unrelated item on the map knocked the ghost off its orbit.");

            em.EventBus.RaiseEvent(EventSource.Local,
                new BeforeSerializationEvent(new HashSet<EntityUid> { orbited }, new HashSet<MapId> { map.MapId }));
            Assert.That(em.HasComponent<FollowerComponent>(ghost), Is.False,
                "a ghost orbiting a saved entity still follows it into the save.");

            em.DeleteEntity(ghost);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Prototype fixes: #1659, #1705 (attendants) and #1597.</summary>
    [Test]
    public async Task PrototypeFixesTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var proto = server.ProtoMan;
            Assert.Multiple(() =>
            {
                foreach (var id in new[] { "WGEchoFigure", "WGHospiceAttendantSister", "WGHospiceAttendantOrderly" })
                {
                    var components = proto.Index<EntityPrototype>(id).Components;
                    foreach (var immunity in new[] { "PressureImmunity", "BreathingImmunity", "TemperatureImmunity" })
                    {
                        Assert.That(components.ContainsKey(immunity), Is.True, $"#1659/#1705: {id} has no {immunity}.");
                    }
                }

                Assert.That(proto.Index<EntityPrototype>("BorgChassisGeneric").Components.ContainsKey("StatusIcon"), Is.True,
                    "#1597: cyborgs draw no status icons, so the Choir mark never shows.");
            });
        });

        await pair.CleanReturnAsync();
    }
}

/// <summary>#1704: the ADS answering an attack on a node.</summary>
[TestOf(typeof(WGAdsCampaignSystem))]
public sealed class WGFeedbackBatch1205NpcAdsTest : WGAdsTestBase
{
    /// <summary>
    /// A node attacked in a fight hot enough to hold spawns back still gets a sweep: launched 3 to 5 km out, where the
    /// encounter system lets it spawn, rather than beside the node inside the fight, where it was refused.
    /// </summary>
    [Test]
    public async Task EmergencyLaunchesClearOfHotBattle()
    {
        await StartAds();
        var config = Server.ResolveDependency<IConfigurationManager>();
        try
        {
            await Server.WaitAssertion(() =>
            {
                var ads = Server.System<WGAdsCampaignSystem>();
                var transform = Server.System<SharedTransformSystem>();
                var node = FoundNode(AdsHome);
                ads.SetTier(1);
                Assert.That(ads.Sweeps(), Is.Empty, "Precondition: no sweep is out to answer, so one has to launch.");
                var hull = LeadOf(node);
                var nodeAt = CentreOf(AdsHome);
                var theirs = SpawnGrid(nodeAt + new Vector2(800f, 200f), "Test Hauler");
                SEntMan.EnsureComponent<ShuttleComponent>(theirs);

                // A fight raging round the node: enough blasts there to hold spawns back within 2 km of it.
                config.SetCVar(BattleLoadCVars.HotExplosions, 5);
                var heat = Server.System<WGBattleHeatSystem>();
                for (var i = 0; i < 5; i++)
                {
                    heat.Record(new MapCoordinates(nodeAt, MapData.MapId));
                }

                Assert.That(heat.IsHot(new MapCoordinates(nodeAt + new Vector2(800f, 0f), MapData.MapId)), Is.True,
                    "Precondition: the node's surroundings count as a hot battle.");

                Board(hull);
                var player = SEntMan.GetEntity(Player);
                SEntMan.EnsureComponent<MobStateComponent>(player);
                var fitting = SEntMan.EntityQuery<TransformComponent>()
                    .First(xform => xform.GridUid == hull && xform.Anchored && !SEntMan.HasComponent<MobStateComponent>(xform.Owner)).Owner;
                Server.System<WGCrewRallySystem>().Tampered(fitting, player);

                var hunters = ads.Sweeps().Where(entry => entry.Comp1.Hunting).ToList();
                Assert.That(hunters, Is.Not.Empty, "No sweep answered an attack on a node in a hot fight.");
                var target = transform.GetWorldPosition(theirs);
                foreach (var (_, comp, _) in hunters)
                {
                    Assert.That(comp.Interdicting, Is.EqualTo(theirs), "The sweep goes after the boarders' ship.");
                    Assert.That(Vector2.Distance(comp.Home, target), Is.InRange(2990f, 5010f),
                        "The sweep starts 3 to 5 km from the fight and flies in.");
                }
            });
        }
        finally
        {
            await Server.WaitPost(() => config.SetCVar(BattleLoadCVars.HotExplosions, BattleLoadCVars.HotExplosions.DefaultValue));
        }
    }
}
