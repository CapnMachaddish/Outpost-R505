#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.Ghost;
using Content.IntegrationTests.Tests._WG.Contracts;
using Content.IntegrationTests.Tests._WG.Cyborgs;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server.Preferences.Managers;
using Content.Server.Station.Systems;
using Content.Shared._CorvaxNext.Silicons.Borgs.Components;
using Content.Shared._Mono.Company;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Silicons.Borgs;
using Content.Shared._WG.Ghost;
using Content.Shared._WG.NpcCrew;
using Content.Shared.CCVar;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using ClientOrbit = Content.Client._WG.Ghost.GhostOrbitSystem;
using GhostOrbitSystem = Content.Server._WG.Ghost.GhostOrbitSystem;

namespace Content.IntegrationTests.Tests._WG.Ghost;

/// <summary>Whose somebody is in the ghost menu, and that the Faction filter has everybody who is there.</summary>
[TestFixture]
[TestOf(typeof(GhostOrbitSystem))]
public sealed class GhostOrbitFactionTest
{
    private const string MmcCard = "MieyoEmployeeIDCard";

    /// <summary>
    /// Report 2904. For every faction that has a job: somebody who joins the round with one, a ship that flies for it and a
    /// station that offers it carry the faction's tag, and its entry in the filter of their tab leaves them and nobody else's.
    /// With nobody there it has the same entry with a 0, which holds when it is picked. The factions come from the job
    /// prototypes, so a new one is checked without an entry here.
    /// </summary>
    [Test]
    public async Task EveryFactionWithAJobIsInTheFilter()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, DummyTicker = false, Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var ticker = server.System<GameTicker>();
        var preferences = server.ResolveDependency<IServerPreferencesManager>();
        var users = server.ResolveDependency<UserDbDataManager>();
        var preset = ticker.Preset;
        var voting = server.CfgMan.GetCVar(CCVars.AutoVoteEnabled);
        var timers = server.CfgMan.GetCVar(CCVars.GameRoleTimers);

        // A job with a body of its own, such as a cyborg's, only for a faction that has no other.
        var jobs = server.ProtoMan.EnumeratePrototypes<JobPrototype>()
            .Where(job => WGCompanyFamily.Of(job.AssignedCompany.Id).Length > 0)
            .GroupBy(job => WGCompanyFamily.Of(job.AssignedCompany.Id))
            .ToDictionary(family => family.Key, family => family.OrderBy(job => job.JobEntity != null).ThenBy(job => job.ID, StringComparer.Ordinal).First());
        Assert.That(jobs.Keys, Is.SupersetOf(new[] { "MMC", "TSF", "PDV", "USSP" }), "The jobs aren't found, so this tests nothing.");
        var families = jobs.Keys.Order(StringComparer.Ordinal).ToArray();

        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(CCVars.AutoVoteEnabled, false);
            server.CfgMan.SetCVar(CCVars.GameRoleTimers, false);
        });
        var players = await server.AddDummySessions(families.Length);
        try
        {
            await PoolManager.WaitUntil(server, () => players.All(player => player.Status == SessionStatus.InGame
                && preferences.HavePreferencesLoaded(player) && users.IsLoadComplete(player)), maxTicks: 600);
            await server.WaitPost(() =>
            {
                foreach (var player in players)
                {
                    preferences.SetProfile(player.UserId, preferences.GetPreferences(player.UserId).SelectedCharacterIndex,
                        HumanoidCharacterProfile.DefaultWithSpecies("Human").WithoutAllTraitPreferences()).Wait();
                }

                ticker.SetGamePreset("Sandbox");
                ticker.StartRound(force: true);
            });

            var map = await pair.CreateTestMap();
            var ships = new Dictionary<string, EntityUid>();
            var stations = new Dictionary<string, EntityUid>();
            var hokkaido = NetEntity.Invalid;
            await server.WaitPost(() =>
            {
                // One station takes everybody in, so a person's faction can only come from the job. It is MMC's own.
                var host = ContractFlowTest.Station(server, map, new Vector2(0f, 500f), "Hokkaido");
                var hostGrid = ContractFlowTest.Largest(server, host);
                hokkaido = entities.GetNetEntity(hostGrid);
                entities.SpawnAttachedTo("SpawnPointLatejoin", new EntityCoordinates(hostGrid, 2.5f, 2.5f));
                for (var i = 0; i < families.Length; i++)
                {
                    var family = families[i];
                    var job = jobs[family];
                    ships[family] = Hull($"Ship {family}", new Vector2(200f * (i + 1), 0f));
                    entities.EnsureComponent<ShuttleDeedComponent>(ships[family]);
                    entities.EnsureComponent<CompanyComponent>(ships[family]).CompanyName = job.AssignedCompany;

                    // The Anomalous Lab offers no job of its own, so the one given it here says whose it is.
                    var station = ContractFlowTest.Station(server, map, new Vector2(200f * (i + 1), 1000f), "AnomalousLab");
                    entities.System<StationSystem>().RenameStation(station, $"Station {family}", false);
                    stations[family] = ContractFlowTest.Largest(server, station);
                    Assert.That(server.System<StationJobsSystem>().TrySetJobSlot(station, job, 2, createSlot: true), Is.True);
                    entities.SpawnAttachedTo("WarpPoint", new EntityCoordinates(stations[family], 0.5f, 0.5f));
                    ticker.MakeJoinGame(players[i], host, job.ID);
                }
            });
            await PoolManager.WaitUntil(server, () => players.All(player => ticker.UserHasJoinedGame(player) && player.AttachedEntity != null), maxTicks: 600);

            var targets = new List<GhostOrbitTarget>();
            var people = new Dictionary<string, NetEntity>();
            await server.WaitAssertion(() =>
            {
                targets = server.System<GhostOrbitSystem>().BuildTargets(EntityUid.Invalid, isAdmin: false, npcs: false);
                Assert.Multiple(() =>
                {
                    for (var i = 0; i < families.Length; i++)
                    {
                        var family = families[i];
                        people[family] = entities.GetNetEntity(players[i].AttachedEntity!.Value);
                        var tags = new[] { people[family], entities.GetNetEntity(ships[family]), entities.GetNetEntity(stations[family]) }
                            .Select(entity => targets.Where(target => target.Entity == entity && target.Category != GhostOrbitCategory.Interest)
                                .Select(target => target.FactionTag).SingleOrDefault() ?? "none").ToArray();
                        Assert.That(tags[0], Is.Not.EqualTo("none"), $"Somebody who joined as {jobs[family].ID} is of no faction.");
                        Assert.That(tags, Is.All.EqualTo(tags[0]), $"The person, the ship and the station of {family} don't agree.");
                    }
                });

                Assert.That(Tag(people["MMC"]), Is.EqualTo("MMC"));
                Assert.That(Tag(hokkaido), Is.EqualTo("MMC"), "MMC Hokkaido isn't MMC's.");
                Assert.That(families.Select(family => Tag(people[family])), Is.Unique, "Two factions share an entry of the filter.");
            });

            await pair.Client.WaitAssertion(() =>
            {
                var model = new GhostOrbitModel
                {
                    Grouping = GhostMenuGrouping.Faction,
                    Sections = Sections(),
                    Factions = pair.Client.System<ClientOrbit>().Model.Factions,
                };
                var tags = families.Select(family => Tag(people[family])).ToArray();
                Assert.That(model.Factions.Select(faction => faction.Tag), Is.EquivalentTo(tags), "The client lists other factions than there are jobs for.");

                // Nobody is there yet but somebody of no faction.
                model.Set(new GhostOrbitTargetsEvent(new List<GhostOrbitTarget> { new() { Entity = new NetEntity(999999), Name = "Nobody", Category = GhostOrbitCategory.Alive } }));
                var before = new Dictionary<GhostMenuTab, Dictionary<string, GhostOrbitOption>>();
                foreach (var tab in Enum.GetValues<GhostMenuTab>())
                {
                    model.Tab = tab;
                    before[tab] = model.Options(GhostOrbitFilterKind.Faction).Where(option => tags.Contains(option.Key)).ToDictionary(option => option.Key);
                    Assert.That(before[tab].Keys, Is.EquivalentTo(tags), $"{tab} leaves out factions with nobody in them.");
                    Assert.That(before[tab].Values.All(option => option is { Count: 0, Dimmed: true, Picked: false }), Is.True);
                }

                Assert.That(model.Build(GhostMenuTab.People).SelectMany(group => group.Rows).Count(), Is.EqualTo(1), "A faction with nobody in it is a group.");
                Assert.That(model.Build(GhostMenuTab.People), Has.Count.EqualTo(1));

                // An empty one can be picked, and fills by itself.
                model.Tab = GhostMenuTab.People;
                model.Filter.Toggle(GhostOrbitFilterKind.Faction, "MMC");
                Assert.That(model.Build(), Is.Empty);
                Assert.That(model.AbsentFactions(), Is.EqualTo("MMC"));
                Assert.That(model.Options(GhostOrbitFilterKind.Faction).Single(option => option.Key == "MMC"), Is.EqualTo(before[GhostMenuTab.People]["MMC"] with { Picked = true }));

                model.Set(new GhostOrbitTargetsEvent(targets));
                Assert.That(model.Filter.Factions, Is.EqualTo(new[] { "MMC" }), "The pick was lost when somebody came.");
                Assert.That(model.People().Select(person => person.Entity), Is.EqualTo(new[] { people["MMC"] }));
                Assert.That(model.AbsentFactions(), Is.Null);
                model.Filter.Clear();
                var ours = people.Values.Append(hokkaido).Concat(ships.Values.Concat(stations.Values).Select(uid => entities.GetNetEntity(uid))).ToHashSet();
                Assert.Multiple(() =>
                {
                    foreach (var family in families)
                    {
                        Check(GhostMenuTab.People, family, people[family], entities.GetNetEntity(ships[family]));
                        var station = entities.GetNetEntity(stations[family]);
                        Check(GhostMenuTab.Places, family, family == "MMC" ? new[] { station, hokkaido } : new[] { station });
                    }
                });
                return;

                void Check(GhostMenuTab tab, string family, params NetEntity[] expected)
                {
                    var tag = Tag(people[family]);
                    model.Tab = tab;
                    var entry = model.Options(GhostOrbitFilterKind.Faction).Single(option => option.Key == tag);
                    Assert.That(entry.Count, Is.GreaterThanOrEqualTo(expected.Length), $"{tab} doesn't count all of {family}.");
                    Assert.That(entry with { Count = 0, Dimmed = true }, Is.EqualTo(before[tab][tag]), $"The entry of {family} changed when somebody joined.");
                    model.Filter.Toggle(GhostOrbitFilterKind.Faction, tag);
                    var rows = model.Build().SelectMany(group => group.Rows).Where(row => row.Category != GhostOrbitCategory.Interest).ToList();
                    Assert.That(rows.Select(row => row.Entity).Where(ours.Contains), Is.EquivalentTo(expected), $"The pick of {family} in {tab} leaves the wrong ones.");
                    Assert.That(rows.Select(row => row.FactionTag), Is.All.EqualTo(tag), $"The pick of {family} in {tab} leaves somebody else's.");
                    model.Filter.Clear();
                }
            });

            string Tag(NetEntity entity) => targets.First(target => target.Entity == entity && target.Category != GhostOrbitCategory.Interest).FactionTag!;

            IReadOnlyList<WGGhostPlacesPrototype> Sections() => server.ProtoMan.EnumeratePrototypes<WGGhostPlacesPrototype>().OrderBy(section => section.Order).ToList();

            EntityUid Hull(string name, Vector2 position)
            {
                var maps = entities.System<SharedMapSystem>();
                var grid = maps.CreateGridEntity(map.MapId);
                maps.SetTile(grid.Owner, grid.Comp, Vector2i.Zero, map.Tile.Tile);
                entities.System<SharedTransformSystem>().SetLocalPosition(grid.Owner, position);
                entities.System<MetaDataSystem>().SetEntityName(grid.Owner, name);
                return grid.Owner;
            }
        }
        finally
        {
            await server.WaitPost(() =>
            {
                ticker.RestartRound();
                // A null preset is restored too: Sandbox left on the pair starts later lobby tests with its rule.
                ticker.SetGamePreset(preset);
                server.CfgMan.SetCVar(CCVars.AutoVoteEnabled, voting);
                server.CfgMan.SetCVar(CCVars.GameRoleTimers, timers);
            });
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>Somebody with no faction of their own goes by the card in their ID slot. One in the hand, or on a member of another faction, counts for nothing.</summary>
    [Test]
    public async Task AWornCardSaysWhoseSomebodyIs()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        var players = await server.AddDummySessions(3);
        await server.WaitAssertion(() =>
        {
            var bodies = players.Select(player => Body(pair, player, "MobHuman", map.GridCoords)).ToArray();
            var (worn, held, own) = (bodies[0], bodies[1], bodies[2]);
            var inventory = server.System<InventorySystem>();
            Assert.That(inventory.TryEquip(worn, entities.SpawnAttachedTo(MmcCard, map.GridCoords), "id", silent: true, force: true), Is.True);
            Assert.That(server.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>()
                .TryPickupAnyHand(held, entities.SpawnAttachedTo(MmcCard, map.GridCoords)), Is.True);
            entities.EnsureComponent<CompanyComponent>(own).CompanyName = "TSF";
            Assert.That(inventory.TryEquip(own, entities.SpawnAttachedTo(MmcCard, map.GridCoords), "id", silent: true, force: true), Is.True);

            Assert.Multiple(() =>
            {
                Assert.That(Tag(server, worn), Is.EqualTo("MMC"), "The card in the ID slot isn't read.");
                Assert.That(Tag(server, held), Is.Null, "A card in the hand sorts somebody.");
                Assert.That(Tag(server, own), Is.EqualTo("TSF"), "Another's card changes a faction.");
            });
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A cyborg that was built has no job and so no faction: it goes by a card it carries, and one an AI is out in by the ship of
    /// the AI's core, as the AI itself does.
    /// </summary>
    [Test]
    public async Task ABuiltCyborgAndAnAiAreSomebodys()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        var players = await server.AddDummySessions(3);
        await server.WaitAssertion(() =>
        {
            var ship = map.Grid.Owner;
            entities.EnsureComponent<ShuttleDeedComponent>(ship);
            entities.EnsureComponent<CompanyComponent>(ship).CompanyName = "MMC";

            var brain = WGAiTestHelpers.SpawnAi(entities, map.GridCoords);
            server.PlayerMan.SetAttachedEntity(players[0], brain);
            Assert.That(Tag(server, brain), Is.EqualTo("MMC"), "An AI isn't of its ship's faction.");

            var driven = Body(pair, players[1], "BorgChassisEngineer", map.GridCoords);
            Assert.That(Tag(server, driven), Is.Null, "A cyborg is of whatever ship it stands on.");
            var remote = entities.EnsureComponent<AiRemoteControllerComponent>(driven);
            remote.AiHolder = brain;
            Assert.That(Tag(server, driven), Is.EqualTo("MMC"), "The cyborg an AI is out in isn't of the AI's ship.");

            var carrier = Body(pair, players[2], "BorgChassisEngineer", map.GridCoords);
            Assert.That(Tag(server, carrier), Is.Null);
            var containers = server.System<SharedContainerSystem>();
            var card = entities.SpawnAttachedTo(MmcCard, map.GridCoords);
            var module = entities.GetComponent<BorgChassisComponent>(carrier).ModuleContainer.ContainedEntities
                .First(uid => entities.HasComponent<DroppableBorgModuleComponent>(uid));
            var stowed = containers.EnsureContainer<Container>(module, entities.GetComponent<DroppableBorgModuleComponent>(module).ContainerId);
            Assert.That(containers.Insert(card, stowed, force: true), Is.True);
            Assert.That(Tag(server, carrier), Is.EqualTo("MMC"), "The card a cyborg carries isn't read.");

            // With a card of its own it no longer goes by the AI.
            entities.GetComponent<CompanyComponent>(ship).CompanyName = "TSF";
            entities.GetComponent<AiRemoteControllerComponent>(driven).AiHolder = null;
            entities.EnsureComponent<AiRemoteControllerComponent>(carrier).AiHolder = brain;
            Assert.That(Tag(server, carrier), Is.EqualTo("MMC"), "The AI's ship comes before the cyborg's own card.");
            entities.GetComponent<AiRemoteControllerComponent>(carrier).AiHolder = null;
        });
        await pair.CleanReturnAsync();
    }

    private static string? Tag(Robust.UnitTesting.RobustIntegrationTest.ServerIntegrationInstance server, EntityUid uid)
    {
        var target = server.System<GhostOrbitSystem>().BuildTarget(uid, isAdmin: false);
        Assert.That(target, Is.Not.Null, "It isn't listed at all.");
        return target!.Value.FactionTag;
    }

    private static EntityUid Body(Content.IntegrationTests.Pair.TestPair pair, ICommonSession player, string prototype, EntityCoordinates at)
    {
        var body = pair.Server.EntMan.SpawnAttachedTo(prototype, at);
        pair.Server.PlayerMan.SetAttachedEntity(player, body);
        return body;
    }
}
