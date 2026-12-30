#nullable enable
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.IntegrationTests.Pair;
using Content.Server._NF.BountyContracts;
using Content.Server._NF.SectorServices;
using Content.Server._WG.PlanetComms;
using Content.Server._WG.PlanetSignals;
using Content.Server._WG.PlanetWarrants;
using Content.Server._WG.Planets;
using Content.Server._WG.RoundSetup;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Presets;
using Content.Server.Preferences.Managers;
using Content.Shared._NF.Bank.Components;
using Content.Shared._WG.Planets;
using Content.Shared._WG.PlanetSignals;
using Content.Shared._WG.PlanetWarrants;
using Content.Shared.Construction.Prototypes;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Shared.CCVar;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._WG.PlanetWarrants;

[TestFixture]
public sealed class PlanetWarrantTest
{
    private const string TestWorld = "WGTestWarrantWorld";
    private const string TestTarget = "WGTestWarrantMouse";
    private static readonly ProtoId<DamageTypePrototype> BluntProto = "Blunt";
    private const int Bounty = 1000;
    private const int CrewId = 90412;

    [TestPrototypes]
    private const string Prototypes = @"
- type: wgPlanetWarrantWorld
  id: WGTestWarrantWorld
  minWarrants: 2
  maxWarrants: 2

- type: wgPlanetWarrantTarget
  id: WGTestWarrantMouse
  name: wg-planet-warrant-goliath-alpha
  description: wg-planet-warrant-goliath-alpha-desc
  worlds: [ WGTestWarrantWorld ]
  entities: [ MobMouse ]
  minBounty: 1000
  maxBounty: 1000
  standing: 0
";

    private sealed record Tester(ICommonSession Session, EntityUid Body, int Slot);

    /// <summary>A world posts no more warrants than its cap, however many targets it has.</summary>
    [Test]
    public async Task WorldPostsNoMoreThanItsCap()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var warrants = server.System<WGPlanetWarrantSystem>();
        var board = server.System<BountyContractSystem>();
        await server.WaitAssertion(() =>
        {
            EnsureBoard(server);
            for (var i = 0; i < 4; i++)
                server.EntMan.SpawnAttachedTo("MobMouse", map.GridCoords);

            Assert.That(warrants.PostWarrants(map.MapUid, TestWorld), Is.EqualTo(2), "The world posts up to its cap.");
            Assert.That(warrants.PostWarrants(map.MapUid, TestWorld), Is.Zero, "A world at its cap posts nothing more.");

            var posted = 0;
            var query = server.EntMan.EntityQueryEnumerator<WGPlanetWarrantTargetComponent>();
            while (query.MoveNext(out _, out var warrant))
            {
                if (warrant.Ground != map.MapUid)
                    continue;

                posted++;
                Assert.That(warrant.Bounty, Is.EqualTo(Bounty));
                Assert.That(warrant.Contract, Is.Not.Null, "Each warrant is on the board.");
                Assert.That(board.CollectionOf(warrant.Contract!.Value), Is.EqualTo(BountyContractSystem.WarrantCollection));
            }

            Assert.That(posted, Is.EqualTo(2));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Killing a wanted target pays the player who hurt it and their crewmate an even share, once, and takes the warrant
    /// off the board; a player from no crew standing beside the kill gets nothing.
    /// </summary>
    [Test]
    public async Task KillPaysTheDamagerAndTheirCrewOnce()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var server = pair.Server;
        var ticker = server.System<GameTicker>();
        var preset = ticker.Preset;
        var autoVote = server.CfgMan.GetCVar(CCVars.AutoVoteEnabled);
        var lobbies = Lobbies(server.System<WGRoundSetupSystem>());
        var (map, players) = await StartRound(pair, 3);
        var (fighter, mate, bystander) = (players[0], players[1], players[2]);
        var warrants = server.System<WGPlanetWarrantSystem>();
        var board = server.System<BountyContractSystem>();
        EntityUid target = default;
        try
        {
            await server.WaitAssertion(() =>
            {
                target = server.EntMan.SpawnAttachedTo("MobMouse", map.GridCoords);
                Assert.That(warrants.TryPostWarrant(target, TestTarget, map.MapUid), Is.True);
                var contract = server.EntMan.GetComponent<WGPlanetWarrantTargetComponent>(target).Contract;
                Assert.That(contract, Is.Not.Null, "The warrant is on the board.");

                // The fighter and the mate are one crew in the round; the bystander, beside the kill, is in none.
                lobbies[CrewId] = Crew((fighter.Session.UserId, fighter.Body), (mate.Session.UserId, mate.Body));
                try
                {
                    Kill(server, target, fighter.Body);
                }
                finally
                {
                    lobbies.Remove(CrewId);
                }

                Assert.That(Balance(server, fighter), Is.EqualTo(Bounty / 2), "The player who hurt it is paid a share.");
                Assert.That(Balance(server, mate), Is.EqualTo(Bounty / 2), "Their crewmate is paid the other share.");
                Assert.That(Balance(server, bystander), Is.Zero, "A bystander gets nothing.");
                Assert.That(board.CollectionOf(contract!.Value), Is.Null, "The warrant is off the board.");
            });
            await pair.RunTicksSync(5);
            await server.WaitAssertion(() =>
            {
                Assert.That(server.EntMan.HasComponent<WGPlanetWarrantTargetComponent>(target), Is.False);
                var blunt = server.ResolveDependency<IPrototypeManager>().Index(BluntProto);
                server.System<DamageableSystem>().TryChangeDamage(target, new DamageSpecifier(blunt, 20), true, origin: fighter.Body);
                Assert.That(Balance(server, fighter), Is.EqualTo(Bounty / 2), "A warrant pays only once.");
                Assert.That(Balance(server, mate), Is.EqualTo(Bounty / 2), "A warrant pays only once.");
            });
        }
        finally
        {
            await EndRound(pair, preset, autoVote);
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>A player who only stood near the kill gets nothing, and the warrant still comes off the board.</summary>
    [Test]
    public async Task StandingNearTheKillPaysNothing()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var server = pair.Server;
        var ticker = server.System<GameTicker>();
        var preset = ticker.Preset;
        var autoVote = server.CfgMan.GetCVar(CCVars.AutoVoteEnabled);
        var (map, players) = await StartRound(pair, 1);
        var bystander = players[0];
        var warrants = server.System<WGPlanetWarrantSystem>();
        var board = server.System<BountyContractSystem>();
        try
        {
            await server.WaitAssertion(() =>
            {
                var target = server.EntMan.SpawnAttachedTo("MobMouse", map.GridCoords);
                Assert.That(warrants.TryPostWarrant(target, TestTarget, map.MapUid), Is.True);
                var contract = server.EntMan.GetComponent<WGPlanetWarrantTargetComponent>(target).Contract;
                Assert.That(contract, Is.Not.Null);

                // Someone nobody plays kills it, right beside the player.
                var killer = server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
                Kill(server, target, killer);

                Assert.That(Balance(server, bystander), Is.Zero, "Standing near the kill pays nothing.");
                Assert.That(board.CollectionOf(contract!.Value), Is.Null, "The warrant is off the board.");
            });
        }
        finally
        {
            await EndRound(pair, preset, autoVote);
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Repairing a world's wrecked comms mast pays the repairer and their crew an even share once, marks the world's open
    /// warrants on its signal list, and a second repair inside the cooldown pays nothing.
    /// </summary>
    [Test]
    public async Task CommsRepairPaysOnceAndRevealsWarrants()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        await PlanetFixture.EnableFeature(pair);
        var server = pair.Server;
        var entMan = server.EntMan;
        var ticker = server.System<GameTicker>();
        var preset = ticker.Preset;
        var autoVote = server.CfgMan.GetCVar(CCVars.AutoVoteEnabled);
        var lobbies = Lobbies(server.System<WGRoundSetupSystem>());
        var (_, players) = await StartRound(pair, 3);
        var (repairer, mate, bystander) = (players[0], players[1], players[2]);
        var (layers, body, _) = await PlanetFixture.BuildOwnedStack(pair);
        var comms = server.System<WGPlanetCommsSystem>();
        var warrants = server.System<WGPlanetWarrantSystem>();
        var bounty = server.ResolveDependency<IPrototypeManager>()
            .Index<WGPlanetWarrantWorldPrototype>(PlanetFixture.SurfaceProto).RestorationBounty;
        EntityUid ground = default, target = default, wreck = default;
        try
        {
            await server.WaitPost(() => ground = entMan.GetComponent<WGPlanetNetworkComponent>(
                entMan.GetComponent<WGPlanetLayerComponent>(layers[0]).Network is { } net ? entMan.GetEntity(net) : default).GroundMap);
            await PlanetFixture.LayTiles(pair, ground, new Vector2i(-2, -2), new Vector2i(6, 4));
            await server.WaitAssertion(() =>
            {
                target = entMan.SpawnAttachedTo("MobMouse", new EntityCoordinates(ground, 3.5f, 1.5f));
                Assert.That(warrants.TryPostWarrant(target, TestTarget, ground), Is.True);
                wreck = entMan.SpawnAttachedTo("WGMassTransceiverBroken", new EntityCoordinates(ground, 0.5f, 0.5f));

                lobbies[CrewId] = Crew((repairer.Session.UserId, repairer.Body), (mate.Session.UserId, mate.Body));
                try
                {
                    comms.Repaired(wreck, repairer.Body);
                    var paid = Balance(server, repairer);
                    Assert.That(paid, Is.InRange(bounty.X / 2, bounty.Y / 2), "The repairer is paid a share.");
                    Assert.That(Balance(server, mate), Is.EqualTo(paid), "Their crewmate is paid the same share.");
                    Assert.That(Balance(server, bystander), Is.Zero, "A bystander gets nothing.");

                    // Wrecked and repaired again inside the cooldown, it pays nothing more.
                    comms.Repaired(wreck, repairer.Body);
                    Assert.That(Balance(server, repairer), Is.EqualTo(paid), "A second repair inside the cooldown paid.");
                    Assert.That(Balance(server, mate), Is.EqualTo(paid), "A second repair inside the cooldown paid.");
                }
                finally
                {
                    lobbies.Remove(CrewId);
                }

                Assert.That(entMan.GetComponent<WGPlanetSignalRevealedComponent>(target).Name,
                    Is.EqualTo(entMan.GetComponent<WGPlanetWarrantTargetComponent>(target).Name), "The warrant target was not revealed.");
            });

            // The signal list is rebuilt every two seconds.
            await pair.RunTicksSync(150);
            await server.WaitAssertion(() =>
            {
                var signals = entMan.GetComponent<WGPlanetSignalsComponent>(body).Signals;
                Assert.That(signals.Any(signal => signal.Kind == WGPlanetSignalKind.Revealed
                        && signal.Position == new Vector2i(3, 1) && signal.Layer == WGPlanetSignalLayer.Ground),
                    Is.True, "The world's signals do not mark the warrant target.");
                Kill(server, target, repairer.Body);
            });
            await pair.RunTicksSync(5);
            await server.WaitAssertion(() =>
            {
                Assert.That(entMan.HasComponent<WGPlanetSignalRevealedComponent>(target), Is.False,
                    "A taken warrant is still marked on the world's radars.");
            });
        }
        finally
        {
            await PlanetFixture.Teardown(pair, layers);
            await EndRound(pair, preset, autoVote);
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>The repair step of the comms mast's graph raises the restoration.</summary>
    [Test]
    public async Task TransceiverRepairStepRaisesTheRestoration()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var graph = server.ResolveDependency<IPrototypeManager>().Index<ConstructionGraphPrototype>("WGMassTransceiverGraph");
            Assert.That(graph.Nodes["broken"].Edges.Single().Completed.OfType<WGTransceiverRepaired>().Count(), Is.EqualTo(1));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Starts a sandbox round with a bounty board and puts some dummy players in it, in bodies with accounts.</summary>
    private static async Task<(TestMapData Map, List<Tester> Players)> StartRound(TestPair pair, int count)
    {
        var server = pair.Server;
        var em = server.EntMan;
        var ticker = server.System<GameTicker>();
        var preferences = server.ResolveDependency<IServerPreferencesManager>();
        var sessions = await server.AddDummySessions(count);
        await PoolManager.WaitUntil(server, () => sessions.All(session => preferences.HavePreferencesLoaded(session)));
        var slots = new int[count];
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(CCVars.AutoVoteEnabled, false);
            for (var i = 0; i < count; i++)
            {
                var prefs = preferences.GetPreferences(sessions[i].UserId);
                slots[i] = prefs.SelectedCharacterIndex;
                preferences.SetProfile(sessions[i].UserId, slots[i],
                    ((HumanoidCharacterProfile) prefs.SelectedCharacter).WithBankBalance(0)).Wait();
            }

            ticker.SetGamePreset("Sandbox");
            ticker.StartRound(force: true);
            EnsureBoard(server);
        });
        await pair.RunTicksSync(5);
        var map = await pair.CreateTestMap();

        var players = new List<Tester>();
        await server.WaitPost(() =>
        {
            var minds = server.System<SharedMindSystem>();
            for (var i = 0; i < count; i++)
            {
                ticker.PlayerJoinGame(sessions[i], silent: true);
                var body = em.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(i, 0)));
                em.EnsureComponent<BankAccountComponent>(body);
                minds.TransferTo(minds.CreateMind(sessions[i].UserId, $"Warrant Tester {i}"), body);
                players.Add(new Tester(sessions[i], body, slots[i]));
            }
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            foreach (var player in players)
            {
                Assert.That(player.Session.AttachedEntity, Is.EqualTo(player.Body), "The player plays their body.");
            }
        });
        return (map, players);
    }

    private static async Task EndRound(TestPair pair, GamePresetPrototype? preset, bool autoVote)
    {
        var server = pair.Server;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(CCVars.AutoVoteEnabled, autoVote);
            var ticker = server.System<GameTicker>();
            // A null preset is restored too: Sandbox left on the pair starts later lobby tests with its rule.
            ticker.SetGamePreset(preset);
            ticker.RestartRound();
        });
        await pair.RunTicksSync(5);
    }

    private static void EnsureBoard(RobustIntegrationTest.ServerIntegrationInstance server)
    {
        if (!server.System<SectorServiceSystem>().GetServiceEntity().Valid)
            server.EntMan.AddComponent<StationSectorServiceHostComponent>(server.EntMan.Spawn(null, MapCoordinates.Nullspace));
    }

    /// <summary>Beats a mob to death, each blow dealt by <paramref name="killer"/>.</summary>
    private static void Kill(RobustIntegrationTest.ServerIntegrationInstance server, EntityUid target, EntityUid killer)
    {
        var blunt = server.ResolveDependency<IPrototypeManager>().Index(BluntProto);
        var mobs = server.System<MobStateSystem>();
        for (var i = 0; i < 50 && !mobs.IsDead(target); i++)
            server.System<DamageableSystem>().TryChangeDamage(target, new DamageSpecifier(blunt, 20), true, origin: killer);

        Assert.That(mobs.IsDead(target), "The target dies.");
    }

    private static int Balance(RobustIntegrationTest.ServerIntegrationInstance server, Tester player)
    {
        var prefs = server.ResolveDependency<IServerPreferencesManager>().GetPreferences(player.Session.UserId);
        return ((HumanoidCharacterProfile) prefs.Characters[player.Slot]).BankBalance;
    }

    /// <summary>The round setup's crews, by id; a crew put in here counts as one in the round.</summary>
    private static IDictionary Lobbies(WGRoundSetupSystem setup)
    {
        return (IDictionary) typeof(WGRoundSetupSystem)
            .GetField("_lobbies", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(setup)!;
    }

    /// <summary>A started crew whose members are spawned in the given bodies.</summary>
    private static object Crew(params (NetUserId User, EntityUid Body)[] members)
    {
        var lobbyType = typeof(WGRoundSetupSystem).GetNestedType("Lobby", BindingFlags.NonPublic)!;
        var memberType = typeof(WGRoundSetupSystem).GetNestedType("Member", BindingFlags.NonPublic)!;
        var lobby = Activator.CreateInstance(lobbyType, nonPublic: true)!;
        lobbyType.GetField("Id")!.SetValue(lobby, CrewId);
        lobbyType.GetField("Started")!.SetValue(lobby, true);
        var roster = (IDictionary) lobbyType.GetField("Members")!.GetValue(lobby)!;
        foreach (var (user, body) in members)
        {
            var member = Activator.CreateInstance(memberType, nonPublic: true)!;
            memberType.GetField("Spawned")!.SetValue(member, true);
            memberType.GetField("Body")!.SetValue(member, (EntityUid?) body);
            roster[user] = member;
        }

        return lobby;
    }
}
