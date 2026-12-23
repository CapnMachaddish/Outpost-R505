using System.Linq;
using System.Collections.Generic;
using System.Numerics;
using System.Reflection;
using Content.Client._WG.CrewTalk;
using Content.Client._WG.RoundSetup;
using Content.Server._NF.SectorServices;
using Content.Server._WG.CrewTalk;
using Content.Server._WG.RoundSetup;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server.Preferences.Managers;
using Content.Server.Radio.EntitySystems;
using Content.Server.Station.Components;
using Content.Server.Voting.Managers;
using Content.Shared.Bed.Sleep;
using Content.Shared.CCVar;
using Content.Shared.Preferences;
using Content.Shared.Radio.Components;
using Content.Shared._WG.CrewTalk;
using Content.Shared._WG.RoundSetup;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Localization;

using Content.Server.Medical.SuitSensors;
using Content.Shared.Inventory;
using Content.Shared.Medical.SuitSensor;

namespace Content.IntegrationTests.Tests._WG.RoundSetup;

public sealed partial class WGRoundSetupLobbyTest
{
    /// <summary>Approval cards preserve typing; radio and leader signals follow authoritative membership across respawn.</summary>
    [Test]
    public async Task CrewSignalsAndCaptainRequestsFollowMembership()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var server = pair.Server;
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var host = pair.Player!;
        var slot = prefs.GetPreferences(host.UserId).SelectedCharacterIndex;
        var original = (HumanoidCharacterProfile) prefs.GetPreferences(host.UserId).SelectedCharacter!;
        var ticker = server.System<GameTicker>();
        var setup = server.System<WGRoundSetupSystem>();
        var spy = server.System<WGCrewRadioTestSystem>();
        var onRequest = typeof(WGRoundSetupSystem).GetMethod("OnRequest", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var onSelect = typeof(WGRoundSetupSystem).GetMethod("OnTrackSelect", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var timers = server.CfgMan.GetCVar(CCVars.GameRoleTimers);
        var voting = server.CfgMan.GetCVar(CCVars.AutoVoteEnabled);
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(CCVars.AutoVoteEnabled, false);
            server.CfgMan.SetCVar(CCVars.GameRoleTimers, false);
            foreach (var vote in server.ResolveDependency<IVoteManager>().ActiveVotes.ToArray()) vote.Cancel();
        });
        await pair.RunTicksSync(2);
        var guests = await server.AddDummySessions(2);
        var crew = guests[0];
        var outsider = guests[1];
        LineEdit typing = null!;
        try
        {
            var loaded = false;
            for (var i = 0; i < 300 && !loaded; i++)
            {
                await server.WaitPost(() => loaded = guests.All(player => player.Status == SessionStatus.InGame &&
                    prefs.HavePreferencesLoaded(player) && server.ResolveDependency<UserDbDataManager>().IsLoadComplete(player)));
                if (!loaded) { await pair.RunTicksSync(1); await Task.Delay(10); }
            }
            Assert.That(loaded, Is.True);
            await server.WaitPost(() =>
            {
                prefs.SetProfile(host.UserId, slot, HumanoidCharacterProfile.DefaultWithSpecies("Human")
                    .WithoutAllTraitPreferences().WithName("Crew Captain").WithBankBalance(1000000)).Wait();
                prefs.SetProfile(crew.UserId, prefs.GetPreferences(crew.UserId).SelectedCharacterIndex,
                    HumanoidCharacterProfile.DefaultWithSpecies("Human").WithoutAllTraitPreferences().WithName("Crew Scout")).Wait();
                ticker.StartRound(force: true);
                if (!server.System<SectorServiceSystem>().GetServiceEntity().Valid)
                    server.EntMan.AddComponent<StationSectorServiceHostComponent>(server.EntMan.Spawn(null, MapCoordinates.Nullspace));
            });
            var state = await Request(pair, new(WGRoundSetupAction.Create) { Scenario = WGRoundScenario.Ship, Title = "Quiet Crew" });
            var id = state.OwnLobby!.Value;
            await Request(pair, new(WGRoundSetupAction.SelectJob) { LobbyId = id, Job = "Contractor" });
            await Request(pair, new(WGRoundSetupAction.SelectVessel) { LobbyId = id, Vessel = "Guppy" });
            state = await Request(pair, new(WGRoundSetupAction.UpsertRole) { LobbyId = id, Job = "Contractor", RoleName = "Scout", Capacity = 2 });
            var role = OwnLobby(state).Roles.Single().Id;
            await pair.Client.WaitPost(() =>
            {
                typing = new LineEdit { SetWidth = 120, SetHeight = 30 };
                pair.Client.ResolveDependency<IUserInterfaceManager>().PopupRoot.AddChild(typing);
                typing.GrabKeyboardFocus();
            });
            // Before joining, a player can ask the host something; the host can only answer who wrote to them.
            await server.WaitAssertion(() =>
            {
                var talks = server.System<WGCrewTalkSystem>();
                Assert.That(talks.Send(host, id, crew.UserId, "Hello?"), Is.EqualTo(WGCrewTalkRefusal.CantAsk), "A host wrote first.");
                Assert.That(talks.Send(crew, id, null, "Where are you headed?"), Is.EqualTo(WGCrewTalkRefusal.None));
                Assert.That(talks.Send(outsider, id, crew.UserId, "Forged answer"), Is.EqualTo(WGCrewTalkRefusal.CantAsk));
                Assert.That(talks.Send(host, id, crew.UserId, "Out to the belt."), Is.EqualTo(WGCrewTalkRefusal.None));
                Assert.That(talks.Send(crew, id, null, new string('a', 201)), Is.EqualTo(WGCrewTalkRefusal.Text));
                Assert.That(talks.Send(crew, id + 100, null, "Anyone?"), Is.EqualTo(WGCrewTalkRefusal.NoHost));
            });
            await pair.RunTicksSync(5);
            await pair.Client.WaitAssertion(() =>
            {
                var talk = pair.Client.System<WGCrewTalkClientSystem>().TalksAsHost(id).Single();
                Assert.That(talk.Other, Is.EqualTo("Crew Scout"));
                Assert.That(talk.Lines, Is.EqualTo(new[] { (false, "Where are you headed?"), (true, "Out to the belt.") }));
                Assert.That(talk.Unread, Is.EqualTo(1));
            });
            await AsGuest(crew, new(WGRoundSetupAction.Join) { LobbyId = id, RoleId = role });
            Button deny = null!;
            await pair.Client.WaitAssertion(() =>
            {
                var ui = pair.Client.ResolveDependency<IUserInterfaceManager>();
                Assert.That(pair.Client.System<WGCrewHudSystem>().RequestVisible, Is.True);
                Assert.That(ui.KeyboardFocused, Is.SameAs(typing), "Request cards must not take focus from typing.");
                deny = CrewControls(ui.PopupRoot).OfType<Button>().Single(button => button.VisibleInTree && button.Text == Loc.GetString("wg-round-setup-request-popup-reject"));
            });
            state = await Request(pair, new(WGRoundSetupAction.AcceptRequest) { LobbyId = id, Target = crew.UserId, RoleId = role + 100 });
            Assert.That(OwnLobby(state).Members.Length, Is.EqualTo(1), "Stale approval cards must not admit a different role.");
            Assert.That(OwnLobby(state).Requests.Length, Is.EqualTo(1));
            await RoundSetupUiTest.Click(pair, deny);
            state = await Request(pair, new(WGRoundSetupAction.Refresh));
            Assert.That(OwnLobby(state).Requests, Is.Empty);
            await AsGuest(crew, new(WGRoundSetupAction.Join) { LobbyId = id, RoleId = role });
            Button accept = null!;
            await pair.Client.WaitPost(() => accept = CrewControls(pair.Client.ResolveDependency<IUserInterfaceManager>().PopupRoot)
                .OfType<Button>().Single(button => button.VisibleInTree && button.Text == Loc.GetString("wg-round-setup-request-popup-accept")));
            await RoundSetupUiTest.Click(pair, accept);
            state = await Request(pair, new(WGRoundSetupAction.Refresh));
            Assert.That(OwnLobby(state).Members.Length, Is.EqualTo(2));
            await pair.Client.WaitAssertion(() => { Assert.That(pair.Client.System<WGCrewHudSystem>().RequestVisible, Is.False); typing.Orphan(); });
            await AsGuest(crew, new(WGRoundSetupAction.ConfirmJoin) { LobbyId = id });
            state = await Request(pair, new(WGRoundSetupAction.ConfirmJoin) { LobbyId = id });
            Assert.That(OwnLobby(state).Members.All(member => member.Spawned), Is.True, state.Message);
            await pair.RunTicksSync(pair.SecondsToTicks(0.5f));
            var hostBody = host.AttachedEntity!.Value;
            var crewBody = crew.AttachedEntity!.Value;
            EntityUid outsiderBody = default;
            await server.WaitAssertion(() =>
            {
                outsiderBody = server.EntMan.SpawnAttachedTo("MobHuman", server.EntMan.GetComponent<TransformComponent>(hostBody).Coordinates);
                server.PlayerMan.SetAttachedEntity(outsider, outsiderBody);
                server.EntMan.EnsureComponent<ActiveRadioComponent>(outsiderBody).ReceiveAllChannels = true;
                server.EntMan.EnsureComponent<IntrinsicRadioReceiverComponent>(outsiderBody);
                foreach (var body in new[] { hostBody, crewBody, outsiderBody })
                    server.EntMan.EnsureComponent<WGCrewRadioTestReceiverComponent>(body);
                spy.Deliveries.Clear();
                server.System<RadioSystem>().SendRadioMessage(hostBody, "Crew only", "WGCrew", hostBody);
                Assert.That(spy.Deliveries.Select(entry => entry.Receiver), Is.EquivalentTo(new[] { hostBody, crewBody }));
                Assert.That(spy.Deliveries.All(entry => entry.Text.Contains("Quiet Crew")), Is.True);
                spy.Deliveries.Clear();
                server.System<RadioSystem>().SendRadioMessage(outsiderBody, "Forged crew transmission", "WGCrew", outsiderBody);
                Assert.That(spy.Deliveries, Is.Empty);

                Assert.That(setup.TryGetTalkHost(id, out _, out _), Is.True);
                server.EntMan.EnsureComponent<SleepingComponent>(hostBody);
                Assert.That(setup.TryGetTalkHost(id, out _, out _), Is.False, "A sleeping host takes no messages.");

                var talks = server.System<WGCrewTalkSystem>();
                var open = (Dictionary<(int Crew, NetUserId Guest), WGCrewTalk>) typeof(WGCrewTalkSystem)
                    .GetField("_talks", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(talks)!;
                var asked = new WGCrewTalk();
                asked.SetHost(host.UserId);
                asked.Ask();
                open[(id, outsider.UserId)] = asked;
                Assert.That(talks.Waiting(outsider.UserId), Is.EqualTo(1), "A sleeping host still owes an answer.");
                asked.Stop();
                Assert.That(talks.Waiting(outsider.UserId), Is.Zero, "A stopped exchange isn't waited on.");
                open.Remove((id, outsider.UserId));
                server.EntMan.RemoveComponent<SleepingComponent>(hostBody);
            });
            await pair.Client.WaitAssertion(() => Assert.That(pair.Client.System<WGCrewHudSystem>().Signal!.Status, Is.EqualTo(WGCrewLeaderStatus.Self)));
            await Request(pair, new(WGRoundSetupAction.TransferHost) { LobbyId = id, Target = crew.UserId });
            await server.WaitPost(() =>
            {
                var xform = server.EntMan.GetComponent<TransformComponent>(hostBody);
                server.System<SharedTransformSystem>().SetCoordinates(crewBody, xform.Coordinates.Offset(new Vector2(2000, 0)));
                SetSensors(crewBody, SuitSensorMode.SensorOff);
            });
            await pair.RunTicksSync(pair.SecondsToTicks(0.5f));
            await pair.Client.WaitAssertion(() =>
            {
                var hud = pair.Client.System<WGCrewHudSystem>();
                Assert.That(hud.Signal!.Leader, Is.EqualTo("Crew Scout"));
                Assert.That(hud.Signal.Status, Is.EqualTo(WGCrewLeaderStatus.Tracking));
                Assert.That(hud.Signal.Offset!.Value.Length(), Is.GreaterThan(1990), "Leader tracking must work beyond the client's PVS.");
                Assert.That(hud.Signal.AtLeader, Is.True);
            });
            // #1302: a crewmate who doesn't lead is tracked only while their suit sensors give coordinates.
            await AsGuest(crew, new(WGRoundSetupAction.TransferHost) { LobbyId = id, Target = host.UserId });
            await server.WaitPost(() =>
            {
                SetSensors(crewBody, SuitSensorMode.SensorVitals);
                onSelect.Invoke(setup, new object[] { new WGCrewTrackSelectEvent(server.EntMan.GetNetEntity(crewBody)), new EntitySessionEventArgs(host) });
            });
            await pair.RunTicksSync(pair.SecondsToTicks(0.5f));
            await pair.Client.WaitAssertion(() =>
            {
                var hud = pair.Client.System<WGCrewHudSystem>();
                Assert.That(hud.Signal!.Leader, Is.EqualTo("Crew Scout"));
                Assert.That(hud.Signal.AtLeader, Is.False);
                Assert.That(hud.Signal.Status, Is.EqualTo(WGCrewLeaderStatus.Unavailable), "Vitals-only sensors must not be tracked.");
                Assert.That(hud.Signal.Offset, Is.Null);
            });
            await server.WaitPost(() => SetSensors(crewBody, SuitSensorMode.SensorCords));
            await pair.RunTicksSync(pair.SecondsToTicks(0.5f));
            await pair.Client.WaitAssertion(() =>
                Assert.That(pair.Client.System<WGCrewHudSystem>().Signal!.Status, Is.EqualTo(WGCrewLeaderStatus.Tracking)));
            await server.WaitPost(() =>
                onSelect.Invoke(setup, new object[] { new WGCrewTrackSelectEvent(null), new EntitySessionEventArgs(host) }));
            await Request(pair, new(WGRoundSetupAction.TransferHost) { LobbyId = id, Target = crew.UserId });
            await server.WaitPost(() =>
            {
                server.EntMan.GetComponent<IntrinsicRadioTransmitterComponent>(hostBody).Channels.Add("Common");
                server.EntMan.GetComponent<ActiveRadioComponent>(hostBody).Channels.Add("Common");
                ticker.Respawn(host);
            });
            await pair.RunTicksSync(pair.SecondsToTicks(0.5f));
            await server.WaitAssertion(() =>
            {
                Assert.That(server.EntMan.HasComponent<WGPlayerCrewRadioComponent>(hostBody), Is.False);
                Assert.That(server.EntMan.GetComponent<IntrinsicRadioTransmitterComponent>(hostBody).Channels.Select(channel => channel.Id), Does.Contain("Common"));
                Assert.That(server.EntMan.GetComponent<ActiveRadioComponent>(hostBody).Channels.Select(channel => channel.Id), Does.Contain("Common"));
                spy.Deliveries.Clear();
                server.System<RadioSystem>().SendRadioMessage(crewBody, "After departure", "WGCrew", crewBody);
                Assert.That(spy.Deliveries.Select(entry => entry.Receiver), Is.EqualTo(new[] { crewBody }));
            });
            await pair.Client.WaitAssertion(() => Assert.That(pair.Client.System<WGCrewHudSystem>().Signal?.Body, Is.Null));
        }
        finally
        {
            await pair.Client.WaitPost(() => typing?.Orphan());
            await server.RemoveAllDummySessions();
            await server.WaitPost(() =>
            {
                spy.Deliveries.Clear();
                prefs.SetProfile(host.UserId, slot, original).Wait();
                ticker.RestartRound();
                server.CfgMan.SetCVar(CCVars.GameRoleTimers, timers);
                server.CfgMan.SetCVar(CCVars.AutoVoteEnabled, voting);
            });
            await pair.RunTicksSync(2);
        }
        await pair.CleanReturnAsync();

        static IEnumerable<Control> CrewControls(Control root)
        {
            yield return root;
            foreach (var child in root.Children)
            foreach (var descendant in CrewControls(child))
                yield return descendant;
        }

        void SetSensors(EntityUid body, SuitSensorMode mode)
        {
            Assert.That(server.System<InventorySystem>().TryGetSlotEntity(body, "jumpsuit", out var suit), "The crew member wears no jumpsuit.");
            var sensor = server.EntMan.GetComponent<SuitSensorComponent>(suit!.Value);
            server.System<SuitSensorSystem>().SetSensor((suit.Value, sensor), mode, body);
        }

        async Task AsGuest(ICommonSession guest, WGRoundSetupRequest request)
        {
            await pair.RunTicksSync(pair.SecondsToTicks(0.5f));
            await server.WaitPost(() => onRequest.Invoke(setup, new object[] { request, new EntitySessionEventArgs(guest) }));
            await pair.RunTicksSync(pair.SecondsToTicks(0.75f));
        }
    }
}
