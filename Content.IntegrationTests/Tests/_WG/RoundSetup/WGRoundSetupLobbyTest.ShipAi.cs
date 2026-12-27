#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Cyborgs;
using Content.IntegrationTests.Tests._WG.ShipAccess;
using Content.Server._CorvaxNext.Silicons.Borgs;
using Content.Server._NF.SectorServices;
using Content.Server._WG.AiCoreCell;
using Content.Server._WG.Cyborgs;
using Content.Server._WG.RoundSetup;
using Content.Server._WG.ShipAi;
using Content.Server.GameTicking;
using Content.Server.Ghost;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Preferences.Managers;
using Content.Server.Shuttles.Components;
using Content.Server.Silicons.Borgs;
using Content.Server.Silicons.Laws;
using Content.Server.Station.Systems;
using Content.Server.Voting.Managers;
using Content.Shared._CorvaxNext.Silicons.Borgs.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Cyborgs;
using Content.Shared._WG.RoundSetup;
using Content.Shared._WG.ShipAccess;
using Content.Shared._WG.ShipAi;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.CCVar;
using Content.Shared.Doors.Components;
using Content.Shared.Mind;
using Content.Shared.Players;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Shuttles.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.Laws;
using Content.Shared.Silicons.Laws.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Verbs;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RoundSetup;

public sealed partial class WGRoundSetupLobbyTest
{
    private const string AiShip = "WGScarab";
    private const int AiBalance = 10000000;

    /// <summary>
    /// The leader picks the AI job, is offered only ships with a core, pays once and wakes up in the core as the ship's
    /// owner, with no laws. A law board and a subversion still give it some.
    /// </summary>
    [Test]
    public async Task AiLeaderBuysAShipAndWakesInItsCore()
    {
        await WithAiCrew(async (pair, id) =>
        {
            var server = pair.Server;
            var em = server.EntMan;
            var price = server.ProtoMan.Index<VesselPrototype>(AiShip).Price;
            await server.WaitAssertion(() =>
            {
                var (ai, core, ship) = AiOf(pair);
                Assert.That(em.HasComponent<WGShipAiBrainComponent>(ai), Is.True, "The player should be the ship's AI.");
                Assert.That(BrainsAboard(em, ship), Is.EqualTo(new[] { ai }), "The brain that waited in the core should be gone.");
                Assert.That(em.HasComponent<GhostRoleComponent>(ai), Is.False, "The core is still offered to ghosts.");
                Assert.That(AiBalanceOf(pair), Is.EqualTo(AiBalance - price), "The ship should be paid for once.");

                Assert.That(server.System<WGAiDeedSystem>().TryGetStored(core, out var card), Is.True, "The core holds no deed card.");
                var access = server.System<WGShipAccessSystem>();
                Assert.That(access.IsDeedFor(card, ship), Is.True, "The card in the core should hold the ship's deed.");
                Assert.That(access.IsOwner(ai, ship), Is.True, "The AI should own the ship it bought.");
                var locks = em.GetComponent<WGShipAccessComponent>(ship);
                Assert.That(locks.Locked, Is.True, "The ship should start locked, as any bought ship.");
                Assert.That(locks.Mode, Is.EqualTo(WGShipAccessMode.Crew));
                Assert.That(locks.CrewId, Is.EqualTo(id));

                var laws = server.System<SiliconLawSystem>();
                Assert.That(laws.GetLaws(ai).Laws, Is.Empty, "An AI that owns its ship has no laws.");
                Assert.That(em.GetComponent<WGAiBoughtShipComponent>(ship).Buyer, Is.EqualTo(pair.Player!.UserId), "An ID reissue would move the ship's deed.");
                var ui = server.System<SharedUserInterfaceSystem>();
                ui.OpenUi(ai, SiliconLawsUiKey.Key, pair.Player!);
                Assert.That(ui.IsUiOpen(ai, SiliconLawsUiKey.Key), Is.True, "The laws window didn't open.");
                var emag = new SiliconEmaggedEvent(ai);
                em.EventBus.RaiseLocalEvent(ai, ref emag);
                Assert.That(laws.GetLaws(ai).Laws, Has.Count.EqualTo(2), "Subverting an AI with no laws should give it the two emag laws.");
                laws.SetLaws(laws.GetLawset("Crewsimov").Laws, ai);
                Assert.That(laws.GetLaws(ai).Laws, Has.Count.EqualTo(3), "A law board should give it the board's laws.");
                Assert.That(ui.TryGetUiState<SiliconLawBuiState>(ai, SiliconLawsUiKey.Key, out var shown), Is.True);
                Assert.That(shown!.Laws, Has.Count.EqualTo(3), "The open laws window still shows the old laws.");
            });
        });
    }

    /// <summary>
    /// The AI goes by its character's cyborg name everywhere, its unnamed ship gets the name a shipyard would give it, and
    /// it can rename the ship. It leaves the core by a right-click.
    /// </summary>
    [Test]
    public async Task AiLeaderNamesItselfAndItsShip()
    {
        await WithAiRound(async pair =>
        {
            var server = pair.Server;
            var em = server.EntMan;
            var preferences = server.ResolveDependency<IServerPreferencesManager>();
            var player = pair.Player!;
            await server.WaitPost(() =>
            {
                var current = preferences.GetPreferences(player.UserId);
                var loadout = new RoleLoadout("JobBorg") { EntityName = "Patient Hull" };
                preferences.SetProfile(player.UserId, current.SelectedCharacterIndex,
                    ((HumanoidCharacterProfile) current.SelectedCharacter).WithLoadout(loadout)).Wait();
            });
            await LaunchAiCrew(pair);

            await server.WaitAssertion(() =>
            {
                var (ai, core, ship) = AiOf(pair);
                string Name(EntityUid uid) => em.GetComponent<MetaDataComponent>(uid).EntityName;
                var name = Name(ai);
                Assert.That(name, Does.StartWith("Patient Hull"), "The AI didn't take its character's cyborg name.");
                Assert.That(Name(core), Is.EqualTo(name));
                Assert.That(server.System<WGAiCoreCellSystem>().BoltsHold((core, em.GetComponent<WGAiCoreCellComponent>(core))), Is.True,
                    "The AI of a bought ship starts with its floor bolts off.");
                Assert.That(Name(em.GetComponent<StationAiCoreComponent>(core).RemoteEntity!.Value), Is.EqualTo(name));
                Assert.That(server.System<SharedMindSystem>().TryGetMind(ai, out _, out var mind), Is.True);
                Assert.That(mind!.CharacterName, Is.EqualTo(name));
                Assert.That(server.System<WGAiDeedSystem>().TryGetStored(core, out var card), Is.True);
                Assert.That(em.GetComponent<IdCardComponent>(card).FullName, Is.EqualTo(name));
                server.System<MetaDataSystem>().SetEntityName(core, "Restless Hull");
                Assert.That(em.GetComponent<IdCardComponent>(card).FullName, Is.EqualTo("Restless Hull"), "A staff rename missed the AI's card.");

                // The leader named no ship.
                Assert.That(Name(ship), Does.Match(@"^Scarab CIV\S+$"), "An unnamed ship should get the name a shipyard gives.");
                Assert.That(Name(ship), Does.StartWith(em.GetComponent<ShuttleDeedComponent>(card).ShuttleName!));

                var names = server.System<WGAiShipNameSystem>();
                Assert.That(names.TryRename(ai, "  ", out _), Is.False);
                Assert.That(names.TryRename(ai, new string('a', ShuttleDeedComponent.MaxNameLength + 1), out _), Is.False);
                Assert.That(names.TryRename(ai, " Second Wind ", out var answer), Is.True, answer);
                Assert.That(Name(ship), Does.StartWith("Second Wind"));
                Assert.That(em.GetComponent<ShuttleDeedComponent>(card).ShuttleName, Is.EqualTo("Second Wind"));
                Assert.That(Name(server.System<StationSystem>().GetOwningStation(ship)!.Value), Is.EqualTo(Name(ship)));

                Assert.That(WGAiTestHelpers.LeaveVerb(em, core, ai), Is.Not.Null, "A ship's own AI has no way out of its core.");
                Assert.That(server.System<WGAiCoreGhostRoleSystem>().RoleAfter(ai), Is.EqualTo(WGAiRoleAfter.None), "A ship's own AI is told that ghosts can take it.");
            });
        });
    }

    /// <summary>The AI has no hand to swipe its card with, and still unlocks and locks its own helm.</summary>
    [Test]
    public async Task AiLeaderUnlocksItsHelm()
    {
        await WithAiCrew(async (pair, crew) =>
        {
            var server = pair.Server;
            var em = server.EntMan;
            await server.WaitAssertion(() =>
            {
                var (ai, _, ship) = AiOf(pair);
                var helm = HelmOf(em, ship);
                Assert.That(em.GetComponent<ShipGridLockComponent>(ship).Locked, Is.True, "Precondition: a bought ship's helm is locked.");
                PressVerb(pair, helm, ai, "shuttle-console-verb-unlock");
                Assert.That(em.GetComponent<ShipGridLockComponent>(ship).Locked, Is.False, "The AI should unlock its own helm.");
                PressVerb(pair, helm, ai, "shuttle-console-verb-lock");
                Assert.That(em.GetComponent<ShipGridLockComponent>(ship).Locked, Is.True, "The AI should lock its own helm.");
            });
        });
    }

    /// <summary>
    /// Out in its cyborg, the AI still owns the ship: the locked doors open for it, its card works the helm lock once it is
    /// out, and the crew's ship page finds the deed left in the core.
    /// </summary>
    [Test]
    public async Task AiLeadersCyborgOpensTheShip()
    {
        await WithAiCrew(async (pair, crew) =>
        {
            var server = pair.Server;
            var em = server.EntMan;
            // The ship is listed by the leader's deed, and can't be picked because it is the crew's already.
            var current = new[] { server.ResolveDependency<ILocalizationManager>().GetString("wg-round-setup-assign-ship-current") };
            var state = await Request(pair, new(WGRoundSetupAction.Refresh));
            Assert.That(state.CrewShips.Select(ship => ship.Error), Is.EqualTo(current), "The AI's deed isn't found from its core.");

            EntityUid ai = default, ship = default, cyborg = default;
            await server.WaitAssertion(() =>
            {
                (ai, _, ship) = AiOf(pair);
                cyborg = SendToCyborg(pair, ai, ship);
                var doors = em.EntityQueryEnumerator<DoorComponent, TransformComponent>();
                var locked = 0;
                while (doors.MoveNext(out var door, out _, out var xform))
                {
                    if (xform.GridUid != ship || !ShipAccessTest.ReaderLocked(em, door))
                        continue;

                    locked++;
                    Assert.That(server.System<AccessReaderSystem>().IsAllowed(cyborg, door), Is.True, $"{em.ToPrettyString(door)} stays shut for the AI's cyborg.");
                }

                Assert.That(locked, Is.GreaterThan(0), "Precondition: the ship has locked doors.");

                // A module makes its tools, the ID card among them, the first time it is picked.
                var borgs = server.System<BorgSystem>();
                foreach (var module in em.GetComponent<BorgChassisComponent>(cyborg).ModuleContainer.ContainedEntities.ToArray())
                {
                    borgs.UnselectModule(cyborg);
                    borgs.SelectModule(cyborg, module);
                }
            });

            // The ship reads its owner's cards every two seconds.
            var access = server.System<WGShipAccessSystem>();
            await PoolManager.WaitUntil(server, () => access.IsOwner(cyborg, ship), maxTicks: 300);
            await server.WaitAssertion(() => Assert.That(access.IsOwner(cyborg, ship), Is.True, "The cyborg's card doesn't make it the owner."));

            state = await Request(pair, new(WGRoundSetupAction.Refresh));
            Assert.That(state.CrewShips.Select(ship => ship.Error), Is.EqualTo(current), "The AI's deed isn't found from its cyborg.");
        });
    }

    /// <summary>Once its player ghosts, the core isn't offered to anyone else for the rest of the round.</summary>
    [Test]
    public async Task AiLeadersCoreStaysEmptyOnceTheyGhost()
    {
        await WithAiCrew(async (pair, crew) =>
        {
            var server = pair.Server;
            var em = server.EntMan;
            EntityUid ai = default;
            await server.WaitAssertion(() =>
            {
                (ai, _, _) = AiOf(pair);
                Assert.That(server.System<SharedMindSystem>().TryGetMind(ai, out var mindId, out var mind), Is.True);
                Assert.That(server.System<GhostSystem>().OnGhostAttempt(mindId, false, mind: mind), Is.True, "The AI couldn't ghost.");
            });
            await pair.RunTicksSync(5);
            await server.WaitAssertion(() =>
            {
                server.System<WGAiCoreGhostRoleSystem>().Check();
                Assert.That(em.EntityExists(ai), Is.True);
                Assert.That(em.HasComponent<GhostRoleComponent>(ai), Is.False, "The abandoned core was offered to ghosts again.");
            });
        });
    }

    /// <summary>
    /// A human leader's AI opening keeps the core from ghosts, before and after the launch, until the opening is removed or
    /// the crew ends.
    /// </summary>
    [Test]
    public async Task AiOpeningKeepsTheCoreFromGhosts()
    {
        await WithAiRound(async pair =>
        {
            var server = pair.Server;
            var em = server.EntMan;
            var (id, opening) = await LaunchWithAiOpening(pair, WGLobbyAccess.Requests);

            EntityUid brain = default;
            await server.WaitAssertion(() =>
            {
                brain = WaitingBrain(pair, id);
                server.System<WGAiCoreGhostRoleSystem>().Check();
                Assert.That(em.HasComponent<GhostRoleComponent>(brain), Is.False, "Ghosts are offered a core the crew keeps.");
            });

            var state = await Request(pair, new(WGRoundSetupAction.UpsertRole) { LobbyId = id, Job = WGShipAiRules.Job, Capacity = 1 });
            Assert.That(OwnLobby(state).Roles.Count(role => role.Job == WGShipAiRules.Job), Is.EqualTo(1), "A ship has one core, so one opening.");

            state = await Request(pair, new(WGRoundSetupAction.RemoveRole) { LobbyId = id, RoleId = opening });
            Assert.That(OwnLobby(state).Roles, Is.Empty);
            await server.WaitAssertion(() => Assert.That(em.HasComponent<GhostRoleComponent>(brain), Is.True, "The core should be offered to ghosts again."));

            state = await Request(pair, new(WGRoundSetupAction.UpsertRole) { LobbyId = id, Job = WGShipAiRules.Job, Capacity = 1 });
            Assert.That(OwnLobby(state).Roles.Select(role => role.Job), Is.EqualTo(new[] { WGShipAiRules.Job }));
            await server.WaitAssertion(() => Assert.That(em.HasComponent<GhostRoleComponent>(brain), Is.False, "A new opening should keep the core again."));

            await Request(pair, new(WGRoundSetupAction.Leave) { LobbyId = id });
            await server.WaitAssertion(() => Assert.That(em.HasComponent<GhostRoleComponent>(brain), Is.True, "A crew that ended still keeps the core."));
        });
    }

    /// <summary>An AI opening needs a ship with a core: it isn't offered without one, and closes when the leader picks another ship.</summary>
    [Test]
    public async Task AiOpeningNeedsACore()
    {
        await WithAiRound(async pair =>
        {
            var state = await Request(pair, new(WGRoundSetupAction.Create) { Scenario = WGRoundScenario.Ship });
            var id = OwnLobby(state).Id;
            await Request(pair, new(WGRoundSetupAction.SelectJob) { LobbyId = id, Job = "Contractor" });
            state = await Request(pair, new(WGRoundSetupAction.SelectVessel) { LobbyId = id, Vessel = "Guppy" });
            Assert.That(state.RoleJobs.Select(job => job.Id), Does.Not.Contain(WGShipAiRules.Job));
            state = await Request(pair, new(WGRoundSetupAction.UpsertRole) { LobbyId = id, Job = WGShipAiRules.Job, Capacity = 1 });
            Assert.That(OwnLobby(state).Roles, Is.Empty, "A forged request opened an AI role without a core.");

            state = await Request(pair, new(WGRoundSetupAction.SelectVessel) { LobbyId = id, Vessel = AiShip });
            Assert.That(state.RoleJobs.Select(job => job.Id), Does.Contain(WGShipAiRules.Job));
            state = await Request(pair, new(WGRoundSetupAction.UpsertRole) { LobbyId = id, Job = WGShipAiRules.Job, Capacity = 2 });
            Assert.That(OwnLobby(state).Roles, Is.Empty, "One core can't hold two AIs.");
            state = await Request(pair, new(WGRoundSetupAction.UpsertRole) { LobbyId = id, Job = WGShipAiRules.Job, Capacity = 1 });
            Assert.That(OwnLobby(state).Roles, Has.Length.EqualTo(1));

            state = await Request(pair, new(WGRoundSetupAction.SelectVessel) { LobbyId = id, Vessel = "Guppy" });
            Assert.That(OwnLobby(state).Roles, Is.Empty, "The opening should close with no core left for it.");
        });
    }

    /// <summary>
    /// Someone who takes the opening wakes up in the kept core with the vessel laws and no deed: the ship is its leader's.
    /// Once they leave the crew, the opening closes and nobody else gets the core.
    /// </summary>
    [Test]
    public async Task CrewAiWakesInTheKeptCore()
    {
        await WithAiRound(async pair =>
        {
            var server = pair.Server;
            var em = server.EntMan;
            var minds = server.System<SharedMindSystem>();
            var leader = pair.Player!.Name;
            var (id, opening) = await LaunchWithAiOpening(pair, WGLobbyAccess.Public);
            await Reconnect(pair, "WGCrewAi");
            try
            {
                var state = await Request(pair, new(WGRoundSetupAction.Join) { LobbyId = id, RoleId = opening });
                Assert.That(state.OwnLobby, Is.EqualTo(id), state.Message);
                state = await Request(pair, new(WGRoundSetupAction.ConfirmJoin) { LobbyId = id });
                Assert.That(OwnLobby(state).Members.Single(member => member.UserId == pair.Player!.UserId).Spawned, Is.True, state.Message);

                EntityUid ai = default;
                await server.WaitAssertion(() =>
                {
                    (ai, var core, var ship) = AiOf(pair);
                    Assert.That(BrainsAboard(em, ship), Is.EqualTo(new[] { ai }));
                    Assert.That(server.System<WGAiDeedSystem>().TryGetStored(core, out _), Is.False, "The leader has the deed, not the crew's AI.");
                    Assert.That(server.System<WGShipAccessSystem>().IsOwner(ai, ship), Is.False);
                    Assert.That(server.System<SiliconLawSystem>().GetLaws(ai).Laws, Is.Not.Empty, "The AI of someone else's ship has the vessel laws.");
                });

                await Request(pair, new(WGRoundSetupAction.Leave) { LobbyId = id });
                await server.WaitAssertion(() =>
                {
                    minds.WipeMind(pair.Player!.ContentData()?.Mind);
                    server.System<WGAiCoreGhostRoleSystem>().Check();
                    Assert.That(em.HasComponent<GhostRoleComponent>(ai), Is.False, "A core that was played stays empty for the round.");
                });
            }
            finally
            {
                await server.WaitPost(() => minds.WipeMind(pair.Player?.ContentData()?.Mind));
                await pair.RunTicksSync(5);
                await Reconnect(pair, leader);
            }
        });
    }

    /// <summary>Launches a contractor's crew on a ship with a core and an opening for its AI.</summary>
    private static async Task<(int Crew, int Opening)> LaunchWithAiOpening(TestPair pair, WGLobbyAccess access)
    {
        var state = await Request(pair, new(WGRoundSetupAction.Create) { Scenario = WGRoundScenario.Ship });
        var id = OwnLobby(state).Id;
        await Request(pair, new(WGRoundSetupAction.Configure) { LobbyId = id, Access = access, AllowLateJoin = true });
        await Request(pair, new(WGRoundSetupAction.SelectJob) { LobbyId = id, Job = "Contractor" });
        await Request(pair, new(WGRoundSetupAction.SelectVessel) { LobbyId = id, Vessel = AiShip });
        state = await Request(pair, new(WGRoundSetupAction.UpsertRole) { LobbyId = id, Job = WGShipAiRules.Job, Capacity = 1 });
        Assert.That(OwnLobby(state).Roles.Select(role => role.Job), Is.EqualTo(new[] { WGShipAiRules.Job }), state.Message);
        var opening = OwnLobby(state).Roles.Single().Id;
        state = await Request(pair, new(WGRoundSetupAction.ConfirmJoin) { LobbyId = id });
        Assert.That(OwnLobby(state).Started, Is.True, state.Message);
        Assert.That(OwnLobby(state).Roles, Has.Length.EqualTo(1), "The opening should outlast the launch.");
        return (id, opening);
    }

    private static EntityUid WaitingBrain(TestPair pair, int crew)
    {
        Assert.That(pair.Server.System<WGShipScenarioSystem>().TryGetFreeCore(crew, out _, out var brain), Is.True, "The ship has no free core.");
        return brain;
    }

    /// <summary>Puts another player on the test's one client.</summary>
    private static async Task Reconnect(TestPair pair, string name)
    {
        var net = pair.Client.ResolveDependency<IClientNetManager>();
        await pair.Client.WaitPost(() => net.ClientDisconnect("Ship AI test"));
        await pair.RunTicksSync(10);
        pair.Client.SetConnectTarget(pair.Server);
        await pair.Client.WaitPost(() => net.ClientConnect(null!, 0, name));
        await pair.RunTicksSync(180);
    }

    /// <summary>A ship without a core can't be bought by an AI, whatever the client asks for, and choosing the AI job drops one already picked.</summary>
    [Test]
    public async Task AiLeaderCantTakeAShipWithoutACore()
    {
        await WithAiRound(async pair =>
        {
            var state = await Request(pair, new(WGRoundSetupAction.Create) { Scenario = WGRoundScenario.Ship });
            var id = OwnLobby(state).Id;
            Assert.That(state.Jobs.Select(job => job.Id), Does.Contain(WGShipAiRules.Job), "A ship crew should offer its leader the AI job.");
            Assert.That(state.RoleJobs.Select(job => job.Id), Does.Not.Contain(WGShipAiRules.Job));
            state = await Request(pair, new(WGRoundSetupAction.SelectVessel) { LobbyId = id, Vessel = "Guppy" });
            Assert.That(OwnLobby(state).Vessel, Is.EqualTo("Guppy"));
            state = await Request(pair, new(WGRoundSetupAction.SelectJob) { LobbyId = id, Job = WGShipAiRules.Job });
            Assert.That(OwnLobby(state).HostJob, Is.EqualTo(WGShipAiRules.Job));
            Assert.That(OwnLobby(state).Vessel, Is.Null, "A ship without a core should be dropped.");
            Assert.That(state.Vessels.Select(vessel => vessel.Id), Does.Contain(AiShip).And.Not.Contain("Guppy"));
            state = await Request(pair, new(WGRoundSetupAction.SelectVessel) { LobbyId = id, Vessel = "Guppy" });
            Assert.That(OwnLobby(state).Vessel, Is.Null, "A forged request picked a ship without a core.");
            state = await Request(pair, new(WGRoundSetupAction.ConfirmJoin) { LobbyId = id });
            Assert.That(OwnLobby(state).Started, Is.False);
            Assert.That(AiBalanceOf(pair), Is.EqualTo(AiBalance), "Nothing should be charged.");
        });
    }

    /// <summary>A crashlanded crew's leader isn't offered the ship AI job and can't ask for it.</summary>
    [Test]
    public async Task OtherCrewsHaveNoAiJob()
    {
        await WithAiRound(async pair =>
        {
            var enabled = pair.Server.CfgMan.GetCVar(PlanetCVars.PlanetNetworks);
            await pair.Server.WaitPost(() => pair.Server.CfgMan.SetCVar(PlanetCVars.PlanetNetworks, true));
            try
            {
                var state = await Request(pair, new(WGRoundSetupAction.Create) { Scenario = WGRoundScenario.Crashlanded });
                Assert.That(state.Jobs.Select(job => job.Id), Does.Not.Contain(WGShipAiRules.Job));
                state = await Request(pair, new(WGRoundSetupAction.SelectJob) { LobbyId = OwnLobby(state).Id, Job = WGShipAiRules.Job });
                Assert.That(OwnLobby(state).HostJob, Is.Null);
            }
            finally
            {
                await pair.Server.WaitPost(() => pair.Server.CfgMan.SetCVar(PlanetCVars.PlanetNetworks, enabled));
            }
        });
    }

    /// <summary>A launch that fails after the hull has loaded gives the money back and leaves no hull and no AI behind.</summary>
    [Test]
    public async Task FailedAiStartRefundsAndLeavesNothing()
    {
        await WithAiRound(async pair =>
        {
            var server = pair.Server;
            var em = server.EntMan;
            await server.WaitAssertion(() =>
            {
                var ships = server.System<WGShipScenarioSystem>();
                Assert.That(ships.TryPrepare(19260, AiShip, out _, out var reason, job: WGShipAiRules.Job), Is.True, reason);
                Assert.That(ships.TryGetFreeCore(19260, out var core, out _), Is.True, "The ship should have a free core.");
                var ship = em.GetComponent<TransformComponent>(core).GridUid!.Value;
                Assert.That(ships.TryCharge(19260, pair.Player!, out reason), Is.True, reason);
                Assert.That(AiBalanceOf(pair), Is.LessThan(AiBalance), "Precondition: the ship was charged.");
                ships.Rollback(19260);
                Assert.That(AiBalanceOf(pair), Is.EqualTo(AiBalance), "The whole price should come back.");
                Assert.That(em.EntityExists(ship) || em.EntityExists(core), Is.False, "The hull should be gone.");
            });
        });
    }

    /// <summary>The tag that lists a ship for AIs is on every ship a crew can buy with a core, and on none without.</summary>
    [Test]
    public async Task AiShipTagMatchesTheMaps()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var resources = server.ResolveDependency<IResourceManager>();
        await server.WaitAssertion(() =>
        {
            // Any kind of core counts, whatever it is called.
            var cores = server.ProtoMan.EnumeratePrototypes<EntityPrototype>()
                .Where(proto => proto.TryComp<StationAiCoreComponent>(out _, server.EntMan.ComponentFactory))
                .Select(proto => "- proto: " + proto.ID).ToHashSet();
            var ships = server.System<WGShipScenarioSystem>();
            var sold = Enum.GetValues<WGCrewFaction>().SelectMany(faction => ships.GetVessels(faction)).Select(vessel => vessel.Id).ToHashSet();
            var tsfCore = new HashSet<string> { "- proto: WGShipAiCoreTSFMC" };
            Assert.That(cores, Is.SupersetOf(tsfCore), "The TSFMC's ship core isn't known as an AI core.");
            Assert.Multiple(() =>
            {
                foreach (var id in new[] { "Luda", "Flyssa" })
                {
                    var vessel = server.ProtoMan.Index<VesselPrototype>(id);
                    Assert.That(MapHasCore(resources, vessel, tsfCore), Is.True, $"{id} has no TSFMC ship core to test with.");
                    Assert.That(WGShipAiRules.HasCore(vessel), Is.True, $"{id} isn't known as a ship with an AI core.");
                }

                foreach (var vessel in server.ProtoMan.EnumeratePrototypes<VesselPrototype>())
                {
                    if (vessel.Abstract || !sold.Contains(vessel.ID) && !WGShipAiRules.HasCore(vessel))
                        continue;

                    Assert.That(MapHasCore(resources, vessel, cores), Is.EqualTo(WGShipAiRules.HasCore(vessel)),
                        $"{vessel.ID}: the WGAiVessel tag should be there when, and only when, its map has an AI core.");
                }
            });
        });
        await pair.CleanReturnAsync();
    }

    private static bool MapHasCore(IResourceManager resources, VesselPrototype vessel, HashSet<string> cores)
    {
        using var reader = new StreamReader(resources.ContentFileRead(vessel.ShuttlePath));
        while (reader.ReadLine() is { } line)
        {
            if (cores.Contains(line.TrimEnd()))
                return true;
        }

        return false;
    }

    /// <summary>The player's AI, its core and its ship.</summary>
    private static (EntityUid Ai, EntityUid Core, EntityUid Ship) AiOf(TestPair pair)
    {
        var em = pair.Server.EntMan;
        var ai = pair.Player!.AttachedEntity!.Value;
        Assert.That(pair.Server.System<WGAiDeedSystem>().TryGetCore(ai, out var core), Is.True, "The player isn't in an AI core.");
        return (ai, core, em.GetComponent<TransformComponent>(core).GridUid!.Value);
    }

    private static EntityUid[] BrainsAboard(IEntityManager em, EntityUid ship)
    {
        var stationAi = em.System<SharedStationAiSystem>();
        var brains = new List<EntityUid>();
        var cores = em.EntityQueryEnumerator<StationAiCoreComponent, TransformComponent>();
        while (cores.MoveNext(out var uid, out var core, out var xform))
        {
            if (xform.GridUid == ship && stationAi.TryGetHeld(new Entity<StationAiCoreComponent?>(uid, core), out var brain))
                brains.Add(brain);
        }

        return brains.ToArray();
    }

    /// <summary>The cyborg a ship has for its AI.</summary>
    private static EntityUid CyborgOf(IEntityManager em, EntityUid ship)
    {
        var cyborg = EntityUid.Invalid;
        var cyborgs = em.EntityQueryEnumerator<AiRemoteControllerComponent, TransformComponent>();
        while (cyborgs.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid == ship)
                cyborg = uid;
        }

        Assert.That(cyborg.Valid, Is.True, "The ship has no cyborg for its AI.");
        return cyborg;
    }

    /// <summary>Sends the player's AI out in its ship's cyborg.</summary>
    private static EntityUid SendToCyborg(TestPair pair, EntityUid ai, EntityUid ship)
    {
        var cyborg = CyborgOf(pair.Server.EntMan, ship);
        pair.Server.System<AiRemoteControlSystem>().AiTakeControl(ai, cyborg);
        Assert.That(pair.Player!.AttachedEntity, Is.EqualTo(cyborg), "The AI never reached its cyborg.");
        return cyborg;
    }

    private static EntityUid HelmOf(IEntityManager em, EntityUid ship)
    {
        var helms = em.EntityQueryEnumerator<ShuttleConsoleComponent, TransformComponent>();
        while (helms.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid == ship)
                return uid;
        }

        Assert.Fail("The ship has no helm.");
        return default;
    }

    private static int AiBalanceOf(TestPair pair) =>
        ((HumanoidCharacterProfile) pair.Server.ResolveDependency<IServerPreferencesManager>().GetPreferences(pair.Player!.UserId).SelectedCharacter!).BankBalance;

    private static void PressVerb(TestPair pair, EntityUid target, EntityUid user, string text)
    {
        var name = pair.Server.ResolveDependency<ILocalizationManager>().GetString(text);
        var verb = pair.Server.System<SharedVerbSystem>().GetLocalVerbs(target, user, typeof(AlternativeVerb), force: true).FirstOrDefault(candidate => candidate.Text == name);
        Assert.That(verb?.Act, Is.Not.Null, $"No verb called {name}.");
        verb!.Act!();
    }

    /// <summary>Launches a crew led by the AI of a ship it buys, and runs the test on it.</summary>
    private static Task WithAiCrew(Func<TestPair, int, Task> test) => WithAiRound(async pair => await test(pair, await LaunchAiCrew(pair)));

    /// <summary>Launches a crew led by the AI of a ship it buys, and returns the crew's id.</summary>
    private static async Task<int> LaunchAiCrew(TestPair pair)
    {
        var state = await Request(pair, new(WGRoundSetupAction.Create) { Scenario = WGRoundScenario.Ship });
        var id = OwnLobby(state).Id;
        await Request(pair, new(WGRoundSetupAction.SelectJob) { LobbyId = id, Job = WGShipAiRules.Job });
        await Request(pair, new(WGRoundSetupAction.SelectVessel) { LobbyId = id, Vessel = AiShip });
        state = await Request(pair, new(WGRoundSetupAction.ConfirmJoin) { LobbyId = id });
        Assert.That(OwnLobby(state).Started, Is.True, state.Message);
        return id;
    }

    /// <summary>Starts a round with role timers off and a rich character, and puts everything back afterwards.</summary>
    private static async Task WithAiRound(Func<TestPair, Task> test)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var server = pair.Server;
        var em = server.EntMan;
        var owner = pair.Player!;
        var ticker = server.System<GameTicker>();
        var preferences = server.ResolveDependency<IServerPreferencesManager>();
        var original = preferences.GetPreferences(owner.UserId);
        var slot = original.SelectedCharacterIndex;
        var profile = (HumanoidCharacterProfile) original.Characters[slot];
        var timers = server.CfgMan.GetCVar(CCVars.GameRoleTimers);
        var autoVote = server.CfgMan.GetCVar(CCVars.AutoVoteEnabled);
        var preset = ticker.Preset;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(CCVars.AutoVoteEnabled, false);
            server.CfgMan.SetCVar(CCVars.GameRoleTimers, false);
            foreach (var vote in server.ResolveDependency<IVoteManager>().ActiveVotes.ToArray())
                vote.Cancel();
        });
        await pair.RunTicksSync(2);
        try
        {
            await server.WaitPost(() =>
            {
                preferences.SetProfile(owner.UserId, slot,
                    HumanoidCharacterProfile.DefaultWithSpecies("Human").WithoutAllTraitPreferences().WithName("Ship Owner").WithBankBalance(AiBalance)).Wait();
                ticker.SetGamePreset("Sandbox");
                ticker.StartRound(force: true);
                if (!server.System<SectorServiceSystem>().GetServiceEntity().Valid)
                    em.AddComponent<StationSectorServiceHostComponent>(em.Spawn(null, MapCoordinates.Nullspace));
            });
            await test(pair);
        }
        finally
        {
            await server.WaitPost(() =>
            {
                // A client still attached to a silicon throws while the round's cleanup deletes it.
                server.System<SharedMindSystem>().WipeMind(owner.ContentData()?.Mind);
            });
            await pair.RunTicksSync(5);
            await server.WaitPost(() =>
            {
                ticker.RestartRound();
                ticker.SetGamePreset(preset);
                server.CfgMan.SetCVar(CCVars.GameRoleTimers, timers);
                preferences.SetProfile(owner.UserId, slot, profile).Wait();
                server.CfgMan.SetCVar(CCVars.AutoVoteEnabled, autoVote);
            });
        }
        await pair.RunTicksSync(2);
        await pair.CleanReturnAsync();
    }
}
