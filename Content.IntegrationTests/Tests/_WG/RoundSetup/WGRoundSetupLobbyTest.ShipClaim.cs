using System.Linq;
using System.Reflection;
using Content.Server._NF.SectorServices;
using Content.Server._NF.Shipyard.Systems;
using Content.Server._WG.RoundSetup;
using Content.Server._WG.Shipyard;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server.Preferences.Managers;
using Content.Server.Shuttles.Components;
using Content.Server.Voting.Managers;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.RoundSetup;
using Content.Shared._WG.ShipAccess;
using Content.Shared.CCVar;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._WG.RoundSetup;

public sealed partial class WGRoundSetupLobbyTest
{
    /// <summary>Report 2190: a ship's owner who leaves a crew can make it their next crew's ship, which the old crew then loses, and unassigning it takes it from that one too.</summary>
    [Test]
    public async Task OwnerTakesTheirShipToANewCrew()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var server = pair.Server;
        var em = server.EntMan;
        var owner = pair.Player!;
        var ticker = server.System<GameTicker>();
        var setup = server.System<WGRoundSetupSystem>();
        var ships = server.System<WGShipScenarioSystem>();
        var preferences = server.ResolveDependency<IServerPreferencesManager>();
        var timers = server.CfgMan.GetCVar(CCVars.GameRoleTimers);
        var autoVote = server.CfgMan.GetCVar(CCVars.AutoVoteEnabled);
        var preset = ticker.Preset;
        var onRequest = typeof(WGRoundSetupSystem).GetMethod("OnRequest", BindingFlags.Instance | BindingFlags.NonPublic)!;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(CCVars.AutoVoteEnabled, false);
            server.CfgMan.SetCVar(CCVars.GameRoleTimers, false);
            foreach (var vote in server.ResolveDependency<IVoteManager>().ActiveVotes.ToArray())
                vote.Cancel();
        });
        await pair.RunTicksSync(2);
        var mate = (await server.AddDummySessions(1)).Single();
        try
        {
            var loaded = false;
            for (var attempt = 0; attempt < 300 && !loaded; attempt++)
            {
                await server.WaitPost(() => loaded = mate.Status == SessionStatus.InGame &&
                    preferences.HavePreferencesLoaded(mate) && server.ResolveDependency<UserDbDataManager>().IsLoadComplete(mate));
                if (!loaded)
                {
                    await pair.RunTicksSync(1);
                    await Task.Delay(10);
                }
            }
            Assert.That(loaded, Is.True);
            await server.WaitPost(() =>
            {
                ticker.SetGamePreset("Sandbox");
                ticker.StartRound(force: true);
                // Deeds are recorded with the sector's services.
                if (!server.System<SectorServiceSystem>().GetServiceEntity().Valid)
                    em.AddComponent<StationSectorServiceHostComponent>(em.Spawn(null, MapCoordinates.Nullspace));
            });
            var map = await pair.CreateTestMap();
            var grid = map.Grid.Owner;
            NetEntity ship = default;
            await server.WaitAssertion(() =>
            {
                for (var x = -1; x <= 1; x++)
                {
                    for (var y = -1; y <= 1; y++)
                        server.System<SharedMapSystem>().SetTile(grid, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
                }
                em.EnsureComponent<ShuttleComponent>(grid);
                ship = em.GetNetEntity(grid);
                var minds = server.System<SharedMindSystem>();
                foreach (var player in new[] { owner, mate })
                {
                    ticker.PlayerJoinGame(player, silent: true);
                    var body = em.SpawnAttachedTo("MobHuman", map.GridCoords);
                    minds.TransferTo(minds.CreateMind(player.UserId, player == owner ? "Ship Owner" : "Old Mate"), body);
                }
                var card = em.SpawnAttachedTo("PassengerIDCard", map.GridCoords);
                Assert.That(server.System<InventorySystem>().TryEquip(owner.AttachedEntity!.Value, card, "id", silent: true, force: true), Is.True);
                Assert.That(server.System<ShipyardSystem>().TryAssignDeed(grid, card, owner, null, "Contested"), Is.True);
            });
            await pair.RunTicksSync(5);

            var state = await Request(pair, new(WGRoundSetupAction.Create) { Scenario = WGRoundScenario.Formed, Title = "Old Crew" });
            var old = OwnLobby(state).Id;
            await Request(pair, new(WGRoundSetupAction.Configure) { LobbyId = old, Access = WGLobbyAccess.Public, AllowLateJoin = true });
            state = await Request(pair, new(WGRoundSetupAction.UpsertRole) { LobbyId = old, Job = "Contractor", RoleName = "Deckhand", Capacity = 2 });
            await RequestAs(mate, new(WGRoundSetupAction.Join) { LobbyId = old, RoleId = OwnLobby(state).Roles.Single().Id });
            state = await Request(pair, new(WGRoundSetupAction.AssignShip) { LobbyId = old, Target = owner.UserId, Ship = ship });
            Assert.That(OwnLobby(state).MemberCount, Is.EqualTo(2));
            Assert.That(OwnLobby(state).CurrentShip?.Entity, Is.EqualTo(ship), state.Message);

            await Request(pair, new(WGRoundSetupAction.Leave) { LobbyId = old });
            state = await Request(pair, new(WGRoundSetupAction.Create) { Scenario = WGRoundScenario.Formed, Title = "New Crew" });
            var next = OwnLobby(state).Id;
            Assert.That(next, Is.Not.EqualTo(old));
            await server.WaitAssertion(() => Assert.That(ships.GetActiveGrids(old), Does.Contain(grid), "Precondition: the old crew still claims the ship."));

            // Someone with another player's deed card, taken or lent, can't move the ship.
            await server.WaitPost(() => server.System<ShipOwnershipSystem>().RegisterShipOwnership(grid, mate));
            state = await Request(pair, new(WGRoundSetupAction.AssignShip) { LobbyId = next, Target = owner.UserId, Ship = ship });
            Assert.That(OwnLobby(state).CurrentShip, Is.Null, "A deed card that isn't its wearer's took another crew's ship.");
            await server.WaitPost(() => server.System<ShipOwnershipSystem>().RegisterShipOwnership(grid, owner));

            state = await Request(pair, new(WGRoundSetupAction.AssignShip) { LobbyId = next, Target = owner.UserId, Ship = ship });
            Assert.That(OwnLobby(state).CurrentShip?.Entity, Is.EqualTo(ship), state.Message);
            await server.WaitAssertion(() =>
            {
                Assert.That(ships.GetActiveGrids(old), Is.Empty, "The old crew still claims a ship its owner took.");
                Assert.That(em.GetComponent<WGShipAccessComponent>(grid).CrewId, Is.EqualTo(next), "The ship still opens for the old crew.");
            });

            // Report 2206: only its owner unassigning it takes it from the crew.
            await server.WaitAssertion(() =>
            {
                var stranger = new ShipDeedUnassignedEvent(grid, mate.AttachedEntity!.Value);
                em.EventBus.RaiseEvent(EventSource.Local, ref stranger);
                Assert.That(ships.GetActiveGrids(next), Does.Contain(grid), "Someone who doesn't own the ship took it from its crew.");

                Assert.That(server.System<InventorySystem>().TryGetSlotEntity(owner.AttachedEntity!.Value, "id", out var worn), Is.True);
                em.RemoveComponent<ShuttleDeedComponent>(worn!.Value);
                var unassigned = new ShipDeedUnassignedEvent(grid, owner.AttachedEntity!.Value);
                em.EventBus.RaiseEvent(EventSource.Local, ref unassigned);
                Assert.That(ships.GetActiveGrids(next), Is.Empty, "The crew still claims a ship its owner unassigned.");
                Assert.That(em.GetComponent<WGShipAccessComponent>(grid).CrewId, Is.Null, "The unassigned ship still opens for the crew.");
            });
        }
        finally
        {
            await server.WaitPost(() =>
            {
                ticker.RestartRound();
                ticker.SetGamePreset(preset);
                server.CfgMan.SetCVar(CCVars.GameRoleTimers, timers);
            });
            await server.RemoveAllDummySessions();
            await server.WaitPost(() => server.CfgMan.SetCVar(CCVars.AutoVoteEnabled, autoVote));
        }
        await pair.RunTicksSync(2);
        await pair.CleanReturnAsync();

        async Task RequestAs(ICommonSession player, WGRoundSetupRequest request)
        {
            await pair.RunTicksSync(pair.SecondsToTicks(0.25f));
            await server.WaitPost(() => onRequest.Invoke(setup, new object[] { request, new EntitySessionEventArgs(player) }));
            await pair.RunTicksSync(pair.SecondsToTicks(0.5f));
        }
    }
}
