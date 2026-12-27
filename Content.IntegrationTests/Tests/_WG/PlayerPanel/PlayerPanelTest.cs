#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.PlayerPanel;
using Content.Client._WG.PlayerPanel.Sections;
using Content.IntegrationTests.Pair;
using Content.Server._WG.PlayerPanel;
using Content.Server._WG.PlayerPanel.Sections;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Shared._WG.PlayerPanel;
using Content.Shared.Administration;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Database;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mind;
using Content.Shared.Verbs;
using Content.Shared.Zombies;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Localization;
using Robust.Shared.Log;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Reflection;

namespace Content.IntegrationTests.Tests._WG.PlayerPanel;

/// <summary>
/// The Player Panel's frame: an action refuses without its flag, a player who disconnected can still be opened and
/// acted on, a viewer who loses their rights gets nothing, and the right-click menu offers the panel on players' bodies.
/// </summary>
[TestFixture]
[TestOf(typeof(WGPlayerPanelSystem))]
public sealed class PlayerPanelTest
{
    private const string Human = "MobHuman";

    [Test]
    public async Task EveryActionRefusesWithoutItsFlag()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var panels = server.System<WGPlayerPanelSystem>();
        var admins = server.ResolveDependency<IAdminManager>();
        var map = await pair.CreateTestMap();
        var session = await Promote(pair);

        await server.WaitAssertion(() =>
        {
            var body = server.EntMan.SpawnAttachedTo(Human, map.GridCoords);
            server.PlayerMan.SetAttachedEntity(session, body);
            var data = admins.GetAdminData(session)!;
            var all = data.Flags;
            var refused = Words(server, "wg-player-panel-result-no-permission");

            Assert.Multiple(() =>
            {
                foreach (var section in panels.Sections)
                {
                    foreach (var action in section.Actions)
                    {
                        foreach (var flag in Bits(WGPlayerPanelIds.Base | section.Flags | action.Flags))
                        {
                            data.Flags = all & ~flag & ~action.Or;
                            var result = panels.Run(session, session.UserId, null, section.Id, action.Id, confirmed: true).GetAwaiter().GetResult();
                            data.Flags = all;
                            Assert.That(result.Done, Is.False, $"{section.Id}/{action.Id} ran without {flag}.");
                            Assert.That(result.Text, Is.EqualTo(refused), $"{section.Id}/{action.Id} without {flag}");
                        }
                    }
                }
            });

            // A section isn't listed without its flag either.
            data.Flags = AdminFlags.Admin;
            var view = panels.BuildView(panels.Request(session, session.UserId)!);
            data.Flags = AdminFlags.Admin | AdminFlags.Event;
            var events = panels.BuildView(panels.Request(session, session.UserId)!);
            data.Flags = all;
            Assert.That(events.Sections.Any(section => section.Id == "Assist"), Is.True, "Event staff may answer this player's ahelp, so they may assist.");
            Assert.That(view.Sections.Any(section => section.Id == "Assist"), Is.False, "Assist is for those who may answer the ahelp.");
            Assert.That(view.Sections.Any(section => section.Id == WGPlayerPanelIds.Overview), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ADisconnectedPlayerCanBeOpened()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var panels = server.System<WGPlayerPanelSystem>();
        var minds = server.System<SharedMindSystem>();
        var map = await pair.CreateTestMap();
        var session = await Promote(pair);
        var left = await server.AddDummySession("WGLeftBehind");
        var user = left.UserId;
        EntityUid body = default;

        await server.WaitPost(() =>
        {
            body = entMan.SpawnAttachedTo(Human, map.GridCoords);
            server.System<MetaDataSystem>().SetEntityName(body, "Tamsin Vale");
            minds.TransferTo(minds.GetOrCreateMind(user), body);
            Assert.That(left.AttachedEntity, Is.EqualTo(body), "Precondition: the player is in the body.");
        });
        await server.RemoveDummySession(left);

        await server.WaitAssertion(() =>
        {
            var subject = panels.Subject(user);
            Assert.That(subject, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(subject!.Session, Is.Null);
                Assert.That(subject.Username, Is.EqualTo("WGLeftBehind"));
                Assert.That(subject.Body, Is.EqualTo(body));
                Assert.That(panels.Row(subject).Flags.HasFlag(WGPlayerPanelRowFlags.Disconnected), Is.True);
            });

            Assert.That(panels.TryOpen(session, body), Is.True, "The empty body leads to the player's panel.");
            Assert.That(panels.Panels.Single().User, Is.EqualTo(user));

            var frozen = panels.Run(session, user, null, WGPlayerPanelIds.Header, WGHeaderSection.Freeze).GetAwaiter().GetResult();
            Assert.That(frozen.Done, Is.True, frozen.Text);
            Assert.That(entMan.HasComponent<AdminFrozenComponent>(body), Is.True);

            // What needs the player themselves says so instead of failing.
            var kick = panels.Run(session, user, null, WGPlayerPanelIds.Record, WGRecordSection.Kick, confirmed: true).GetAwaiter().GetResult();
            Assert.That(kick.Done, Is.False);
        });

        var ui = client.ResolveDependency<IUserInterfaceManager>();
        WGPlayerPanelWindow? window = null;
        await WaitFor(pair, () =>
        {
            window ??= ui.WindowRoot.Children.OfType<WGPlayerPanelWindow>().FirstOrDefault();
            return window != null && window.TabIds.Any() && window.Players.Shown.Contains(user);
        }, "The window never showed the player who left.");

        await client.WaitAssertion(() =>
        {
            Assert.That(window!.TabIds, Is.EqualTo(new[] { WGPlayerPanelIds.Overview, WGPlayerPanelIds.Round, WGPlayerPanelIds.Record, WGPlayerPanelIds.Tools }));
            window.Players.SetFilter(WGPlayerPanelFilter.Disconnected);
            Assert.That(window.Players.Shown, Does.Contain(user).And.Not.Contain(session.UserId));
            window.Players.SetFilter(null);
            window.Players.Search("tamsin");
            Assert.That(window.Players.Shown, Is.EqualTo(new[] { user }), "The search finds a character by name.");
        });

        await server.WaitPost(() => panels.Panels.Single().Close());
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ADeadminnedViewerGetsNothing()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var panels = server.System<WGPlayerPanelSystem>();
        var admins = server.ResolveDependency<IAdminManager>();
        var session = await Promote(pair);

        await server.WaitAssertion(() =>
        {
            panels.Open(session, session.UserId);
            panels.Open(session, session.UserId, tab: WGPlayerPanelIds.Record);
            Assert.That(panels.Panels, Has.Count.EqualTo(1), "A second open turns the panel that is there.");
        });
        await pair.RunTicksSync(5);

        await server.WaitPost(() => admins.DeAdmin(session));
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(panels.Panels, Is.Empty, "Losing the admin rights closes the panel.");
            Assert.That(panels.Request(session, session.UserId), Is.Null);
            Assert.That(panels.Run(session, session.UserId, null, WGPlayerPanelIds.Record, WGRecordSection.OpenNotes).GetAwaiter().GetResult().Done, Is.False);
            panels.Open(session, session.UserId);
            Assert.That(panels.Panels, Is.Empty);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// The Tools tab lists the staff verbs by name, asks before the ones that hurt, runs them through the verb system
    /// and leaves a line on the player's timeline.
    /// </summary>
    [Test]
    public async Task ToolsListAndRunStaffVerbs()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var panels = server.System<WGPlayerPanelSystem>();
        var history = server.System<WGPlayerPanelHistorySystem>();
        var minds = server.System<SharedMindSystem>();
        var admins = server.ResolveDependency<IAdminManager>();
        var map = await pair.CreateTestMap();
        var session = await Promote(pair);
        var player = await server.AddDummySession("WGToolTarget");

        await server.WaitAssertion(() =>
        {
            var viewer = entMan.SpawnAttachedTo(Human, map.GridCoords);
            server.PlayerMan.SetAttachedEntity(session, viewer);
            var body = entMan.SpawnAttachedTo(Human, map.GridCoords);
            minds.TransferTo(minds.GetOrCreateMind(player.UserId), body);

            var section = panels.Section(WGPlayerPanelIds.Tools)!;
            var tools = ((WGPlayerPanelToolsData) section.GetData(panels.Request(session, player.UserId)!, null)!).Tools;
            var smites = Words(server, "verb-categories-smite");
            Assert.Multiple(() =>
            {
                Assert.That(tools.Select(tool => tool.Key), Is.Unique);
                Assert.That(tools.Where(tool => tool.Name.StartsWith("admin-smite")).Select(tool => tool.Name), Is.Empty, "A smite shows the key of its name.");
                Assert.That(tools.Any(tool => tool.Group == smites), Is.True);
                Assert.That(tools.Where(tool => tool.Group == smites).All(tool => tool.Warns), Is.True);
                Assert.That(tools.Where(tool => tool.Group == Words(server, "verb-categories-antag")).Select(tool => tool.Warns), Is.Not.Empty.And.All.True);
                foreach (var harmful in new[] { "Send to test arena", "Revoke All Access", Words(server, "strip-all-verb-get-data-text") })
                {
                    Assert.That(tools.Where(tool => tool.Name == harmful).All(tool => tool.Warns), Is.True, $"{harmful} doesn't ask first.");
                }

                Assert.That(tools.Single(tool => tool.Name == Words(server, "strip-all-verb-get-data-text")).Warns, Is.True);
                Assert.That(tools.Single(tool => tool.Name == Words(server, "admin-verbs-freeze")).Warns, Is.False);            });

            var smite = tools.First(tool => tool.Group == smites);
            var unconfirmed = panels.Run(session, player.UserId, null, WGPlayerPanelIds.Tools, WGToolsSection.Use, new WGPlayerPanelTextArgs(smite.Key)).GetAwaiter().GetResult();
            Assert.That(unconfirmed.Done, Is.False);
            Assert.That(entMan.Deleted(body), Is.False);
            var zombie = tools.Single(tool => tool.Name == Words(server, "admin-verb-text-make-zombie"));
            var bitten = panels.Run(session, player.UserId, null, WGPlayerPanelIds.Tools, WGToolsSection.Use, new WGPlayerPanelTextArgs(zombie.Key)).GetAwaiter().GetResult();
            Assert.That(bitten.Done, Is.False, "The server refuses it without the second press.");
            Assert.That(entMan.HasComponent<ZombieComponent>(body), Is.False);

            var freeze = tools.First(tool => tool.Name == Words(server, "admin-verbs-freeze"));
            var used = panels.Run(session, player.UserId, null, WGPlayerPanelIds.Tools, WGToolsSection.Use, new WGPlayerPanelTextArgs(freeze.Key)).GetAwaiter().GetResult();
            Assert.That(used.Done, Is.True, used.Text);
            Assert.That(entMan.HasComponent<AdminFrozenComponent>(body), Is.True);
            Assert.That(history.Timeline(player.UserId).Count(entry => entry.Kind == WGPlayerPanelMoment.Staff), Is.EqualTo(1),
                "The verb is on the timeline once.");

            // Control Mob takes the staff member out of the body they used it from.
            var away = new Verb
            {
                Text = "Away",
                Category = VerbCategory.Admin,
                Act = () => server.PlayerMan.SetAttachedEntity(session, null),
            };
            server.System<SharedVerbSystem>().ExecuteVerb(away, viewer, body);
            Assert.That(history.Timeline(player.UserId).Last().Text, Does.Contain(session.Name).And.Contain("Away"));
            server.PlayerMan.SetAttachedEntity(session, viewer);

            // Smites are for the Fun flag, and the verbs check that themselves.
            var data = admins.GetAdminData(session)!;
            var all = data.Flags;
            data.Flags = all & ~AdminFlags.Fun;
            var fewer = ((WGPlayerPanelToolsData) section.GetData(panels.Request(session, player.UserId)!, null)!).Tools;
            data.Flags = all;
            Assert.That(fewer.Any(tool => tool.Group == smites), Is.False);
        });

        await server.RemoveDummySession(player);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TimelineAndHandoverKeepTheirLimits()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var history = server.System<WGPlayerPanelHistorySystem>();
        var user = new NetUserId(Guid.NewGuid());

        await server.WaitAssertion(() =>
        {
            for (var i = 0; i <= WGPlayerPanelHistorySystem.MaxEntries; i++)
            {
                history.Add(user, WGPlayerPanelMoment.Ship, i.ToString());
            }

            Assert.That(history.Timeline(user), Has.Count.EqualTo(WGPlayerPanelHistorySystem.MaxEntries));
            Assert.That(history.Timeline(user)[0].Text, Is.EqualTo("1"), "The oldest entry goes first.");

            Assert.That(history.Handover(user), Is.Null);
            history.SetHandover(user, new string('a', WGPlayerPanelIds.MaxHandover + 50), "Staff");
            Assert.That(history.Handover(user)!.Text, Has.Length.EqualTo(WGPlayerPanelIds.MaxHandover));
            Assert.That(history.Handover(user)!.By, Is.EqualTo("Staff"));
            history.SetHandover(user, "  ", "Staff");
            Assert.That(history.Handover(user), Is.Null, "An empty note takes it off.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The list changes rows in place, and only pins and names move them.</summary>
    [Test]
    public async Task TheListKeepsItsRows()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var memory = client.System<WGPlayerPanelClientSystem>();
            var list = new WGPlayerPanelList(memory);
            var anna = Row("anna", "Anna");
            var bert = Row("bert", "Bert");
            var carl = Row("carl", "Carl");
            list.Update(new WGPlayerPanelRosterMessage(true, new List<WGPlayerPanelRow> { carl, anna, bert }, new List<NetUserId>()));
            Assert.That(list.Shown, Is.EqualTo(new[] { anna.User, bert.User, carl.User }));

            list.Update(new WGPlayerPanelRosterMessage(false, new List<WGPlayerPanelRow> { bert with { State = WGPlayerPanelState.Critical } }, new List<NetUserId>()));
            Assert.That(list.Shown, Is.EqualTo(new[] { anna.User, bert.User, carl.User }));
            list.SetFilter(WGPlayerPanelFilter.Hurt);
            Assert.That(list.Shown, Is.EqualTo(new[] { bert.User }));
            list.SetFilter(null);

            memory.TogglePin(carl.User);
            list.Arrange();
            Assert.That(list.Shown, Is.EqualTo(new[] { carl.User, anna.User, bert.User }), "Pinned players come first.");
            memory.TogglePin(carl.User);

            list.Update(new WGPlayerPanelRosterMessage(false, new List<WGPlayerPanelRow>(), new List<NetUserId> { anna.User }));
            Assert.That(list.Shown, Is.EqualTo(new[] { bert.User, carl.User }));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A player's body has Player Panel where another entity has Inspect.</summary>
    [Test]
    public async Task TheRightClickMenuOffersThePanel()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var session = await Promote(pair);
        var guest = await server.AddDummySession("WGPanelGuest");
        EntityUid body = default, left = default, other = default, visited = default;
        var minds = server.System<SharedMindSystem>();

        await server.WaitPost(() =>
        {
            body = server.EntMan.SpawnAttachedTo(Human, map.GridCoords);
            other = server.EntMan.SpawnAttachedTo(Human, map.GridCoords);
            left = server.EntMan.SpawnAttachedTo(Human, map.GridCoords);
            server.PlayerMan.SetAttachedEntity(session, left);
            minds.TransferTo(minds.GetOrCreateMind(session.UserId), body);
            // Somebody else is in a body that has a mind of its own.
            visited = server.EntMan.SpawnAttachedTo(Human, map.GridCoords);
            minds.TransferTo(minds.CreateMind(null, "Host"), visited);
            minds.Visit(minds.GetOrCreateMind(guest.UserId), visited);
        });
        await pair.RunTicksSync(15);

        await client.WaitAssertion(() =>
        {
            var verbs = client.System<SharedVerbSystem>();
            var me = pair.ToClientUid(body);
            var visitedVerbs = verbs.GetLocalVerbs(pair.ToClientUid(visited), me, typeof(Verb)).OfType<VvVerb>().Select(verb => verb.Text).ToList();
            var mine = verbs.GetLocalVerbs(me, me, typeof(Verb)).OfType<VvVerb>().Select(verb => verb.Text).ToList();
            var former = verbs.GetLocalVerbs(pair.ToClientUid(left), me, typeof(Verb)).OfType<VvVerb>().Select(verb => verb.Text).ToList();
            var theirs = verbs.GetLocalVerbs(pair.ToClientUid(other), me, typeof(Verb)).OfType<VvVerb>().Select(verb => verb.Text).ToList();
            var loc = client.ResolveDependency<ILocalizationManager>();
            Assert.Multiple(() =>
            {
                Assert.That(mine, Is.EqualTo(new[] { loc.GetString("wg-player-panel-verb") }));
                Assert.That(former, Is.EquivalentTo(new[] { loc.GetString("wg-player-panel-verb"), loc.GetString("wg-inspector-verb") }),
                    "The panel's Inspect leads to the body they are in now, so the one they left keeps its own.");
                Assert.That(theirs, Is.EqualTo(new[] { loc.GetString("wg-inspector-verb") }));
                Assert.That(visitedVerbs, Is.EquivalentTo(new[] { loc.GetString("wg-player-panel-verb"), loc.GetString("wg-inspector-verb") }),
                    "The panel's Inspect leads to the visitor's own body, so the one they visit keeps its own.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A section that failed is tried again, but later and not forever. An answer that comes after the viewer has moved on
    /// to somebody else leaves the result line alone.
    /// </summary>
    [Test]
    public async Task SlowAndFailingSectionsStayInTheirPlace()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var panels = server.System<WGPlayerPanelSystem>();
        var session = await Promote(pair);
        var other = await server.AddDummySession("WGOtherPlayer");
        var section = new TestSection();
        var level = pair.ServerLogHandler.FailureLevel;
        var clientLevel = pair.ClientLogHandler.FailureLevel;
        pair.ServerLogHandler.FailureLevel = LogLevel.Fatal; // The failures are logged as errors.
        pair.ClientLogHandler.FailureLevel = LogLevel.Fatal; // The test's section has no client half.
        Content.Server._WG.PlayerPanel.WGPlayerPanelEui panel = null!;

        await server.WaitPost(() =>
        {
            section.Fails = true;
            panels.Register(section);
            panels.Open(session, session.UserId);
            panel = panels.Panels.Single();
        });
        Assert.That(section.Loads, Is.EqualTo(1));
        await pair.RunSeconds(6);
        Assert.That(section.Loads, Is.EqualTo(1), "Not on every refresh.");
        section.Fails = false;
        await pair.RunSeconds(10);
        Assert.That(section.Loads, Is.EqualTo(2), "It is tried again.");
        await pair.RunSeconds(4);
        Assert.That(section.Loads, Is.EqualTo(2), "It stays loaded.");

        await server.WaitPost(() =>
        {
            panel.HandleMessage(new WGPlayerPanelActionMessage(session.UserId, null, section.Id, TestSection.Slow, null, false));
            panel.Select(other.UserId);
            panel.HandleMessage(new WGPlayerPanelActionMessage(other.UserId, null, section.Id, TestSection.Quick, null, false));
            Assert.That(panel.LastResult?.Text, Is.EqualTo(TestSection.Quick));
            section.Answer.SetResult(WGPlayerPanelResult.Ok(TestSection.Slow));
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(section.Answered, Is.True, "The action itself went through.");
            Assert.That(panel.LastResult?.Text, Is.EqualTo(TestSection.Quick), "The other player's line stays.");
            panels.Unregister(section.Id);
            panel.Close();
        });

        await pair.RunTicksSync(5);
        pair.ServerLogHandler.FailureLevel = level;
        pair.ClientLogHandler.FailureLevel = clientLevel;
        await server.RemoveDummySession(other);
        await pair.CleanReturnAsync();
    }

    /// <summary>What staff do to somebody who isn't connected and has no body is among that player's logs.</summary>
    [Test]
    public async Task TheLogNamesADisconnectedAccount()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Connected = true,
            Dirty = true,
            DummyTicker = false,
            AdminLogsEnabled = true,
        });
        var server = pair.Server;
        var panels = server.System<WGPlayerPanelSystem>();
        var db = server.ResolveDependency<IServerDbManager>();
        var session = await Promote(pair);
        var user = new NetUserId(Guid.NewGuid());

        // Known to the database only, as somebody opened by username.
        await server.WaitPost(() => db.UpdatePlayerRecordAsync(user, "WGOnlyOnFile", System.Net.IPAddress.Loopback, null));
        await server.WaitPost(() =>
        {
            panels.Open(session, user, "WGOnlyOnFile");
            panels.Panels.Single().HandleMessage(new WGPlayerPanelActionMessage(user, null, WGPlayerPanelIds.Record, WGRecordSection.SetHandover,
                new WGPlayerPanelTextArgs("Seen twice"), false));
        });

        Assert.That(await IsLogged(pair, user, "Seen twice", "WGOnlyOnFile"), Is.True, "The handover is among the logs of the player it is about.");
        await server.WaitPost(() => panels.Panels.Single().Close());
        await pair.CleanReturnAsync();
    }

    /// <summary>An action that stops with an error may have saved something, so it is in the admin log all the same.</summary>
    [Test]
    public async Task AnActionThatThrowsIsLogged()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Connected = true,
            Dirty = true,
            DummyTicker = false,
            AdminLogsEnabled = true,
        });
        var server = pair.Server;
        var panels = server.System<WGPlayerPanelSystem>();
        var session = await Promote(pair);
        var section = new TestSection();
        Task<WGPlayerPanelResult> run = null!;

        await server.WaitPost(() =>
        {
            panels.Register(section);
            run = panels.Run(session, session.UserId, null, section.Id, TestSection.Breaks);
        });
        await pair.RunTicksSync(5);
        Assert.That(run.Exception?.InnerException, Is.TypeOf<InvalidOperationException>(), "The error goes on to the panel.");
        Assert.That(await IsLogged(pair, session.UserId, $"{section.Id}/{TestSection.Breaks}", "uncertain", nameof(InvalidOperationException)), Is.True);

        await server.WaitPost(() => panels.Unregister(section.Id));
        await pair.CleanReturnAsync();
    }

    /// <summary>What an action brought back isn't sent to a viewer who lost the right to it while it ran.</summary>
    [Test]
    public async Task RightsLostDuringAnActionKeepItsData()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var panels = server.System<WGPlayerPanelSystem>();
        var admins = server.ResolveDependency<IAdminManager>();
        var session = await Promote(pair);
        var section = new TestSection();
        var clientLevel = pair.ClientLogHandler.FailureLevel;
        pair.ClientLogHandler.FailureLevel = LogLevel.Fatal; // The test's section has no client half.
        Content.Server._WG.PlayerPanel.WGPlayerPanelEui panel = null!;
        var action = new WGPlayerPanelActionMessage(session.UserId, null, section.Id, TestSection.Secret, null, false);
        var answer = WGPlayerPanelResult.Ok("Here it is") with { Data = new WGPlayerPanelLogsData(new List<WGPlayerPanelLogEntry>()) };

        await server.WaitPost(() =>
        {
            panels.Register(section);
            panels.Open(session, session.UserId);
            panel = panels.Panels.Single();
            panel.HandleMessage(action);
            section.Answer.SetResult(answer);
        });
        await pair.RunTicksSync(5);
        var all = AdminFlags.None;
        await server.WaitAssertion(() =>
        {
            Assert.That(panel.LastResult?.Text, Is.EqualTo("Here it is"), "Precondition: it arrives with the right.");

            section.Answer = new TaskCompletionSource<WGPlayerPanelResult>();
            section.Answered = false;
            var data = admins.GetAdminData(session)!;
            all = data.Flags;
            panel.HandleMessage(action);
            data.Flags = all & ~AdminFlags.Logs;
            section.Answer.SetResult(answer);
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(section.Answered, Is.True, "The action itself went through.");
            Assert.That(panel.LastResult?.Text, Is.EqualTo(Words(server, "wg-player-panel-result-no-permission")));
            admins.GetAdminData(session)!.Flags = all;
            panels.Unregister(section.Id);
            panel.Close();
        });

        await pair.RunTicksSync(5);
        pair.ClientLogHandler.FailureLevel = clientLevel;
        await pair.CleanReturnAsync();
    }

    /// <summary>A ban that runs out while the panel is open stops counting without another look at the database.</summary>
    [Test]
    public async Task ABanRunsOutWhileThePanelIsOpen()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var panels = server.System<WGPlayerPanelSystem>();
        var admins = server.ResolveDependency<IAdminManager>();
        var db = server.ResolveDependency<IServerDbManager>();
        var session = await Promote(pair);
        var now = DateTimeOffset.UtcNow;
        var subject = new WGPlayerPanelSubject { User = new NetUserId(Guid.NewGuid()), Username = "WGBanned" };
        var tasks = new List<Task>();
        Task<object?> overview = null!, onRecord = null!;

        await server.WaitPost(() =>
        {
            tasks.Add(db.AddServerBanAsync(new ServerBanDef(null, subject.User, null, null, now, now.AddHours(1), null, TimeSpan.Zero,
                "Test", NoteSeverity.Minor, null, null)));
            tasks.Add(db.AddServerRoleBanAsync(new ServerRoleBanDef(null, subject.User, null, null, now, now.AddHours(1), null, TimeSpan.Zero,
                "Test", NoteSeverity.Minor, null, null, "Job:Passenger")));
        });
        await Task.WhenAll(tasks);
        await server.WaitPost(() =>
        {
            overview = panels.Section(WGPlayerPanelIds.Overview)!.Load(At(now));
            onRecord = panels.Section(WGPlayerPanelIds.Record)!.Load(At(now));
        });
        var loadedOverview = await overview;
        var loadedRecord = await onRecord;

        await server.WaitAssertion(() =>
        {
            Assert.That(Running(now), Is.EqualTo((2, true, true)));
            Assert.That(Running(now.AddHours(2)), Is.EqualTo((0, false, false)));
        });
        await pair.CleanReturnAsync();
        return;

        WGPlayerPanelRequest At(DateTimeOffset time)
        {
            return new WGPlayerPanelRequest(session, admins.GetAdminData(session)!.Flags, subject) { Now = time };
        }

        (int Problems, bool Ban, bool RoleBan) Running(DateTimeOffset time)
        {
            var problems = (WGPlayerPanelOverviewData) panels.Section(WGPlayerPanelIds.Overview)!.GetData(At(time), loadedOverview)!;
            var data = (WGPlayerPanelRecordData) panels.Section(WGPlayerPanelIds.Record)!.GetData(At(time), loadedRecord)!;
            return (problems.Problems.Count(problem => problem.Icon == "gavel"), data.Bans!.Single().Running, data.RoleBans!.Single().Running);
        }
    }

    /// <summary>The refill tricks fill the tanks of the player who is open, and leave the staff member's alone.</summary>
    [Test]
    public async Task RefillingTanksIsForTheChosenPlayer()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var panels = server.System<WGPlayerPanelSystem>();
        var minds = server.System<SharedMindSystem>();
        var hands = server.System<SharedHandsSystem>();
        var map = await pair.CreateTestMap();
        var session = await Promote(pair);
        var player = await server.AddDummySession("WGTankTarget");

        await server.WaitAssertion(() =>
        {
            var viewer = entMan.SpawnAttachedTo(Human, map.GridCoords);
            server.PlayerMan.SetAttachedEntity(session, viewer);
            var body = entMan.SpawnAttachedTo(Human, map.GridCoords);
            minds.TransferTo(minds.GetOrCreateMind(player.UserId), body);
            var mine = entMan.SpawnAttachedTo("OxygenTank", map.GridCoords);
            var theirs = entMan.SpawnAttachedTo("OxygenTank", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(viewer, mine, checkActionBlocker: false), Is.True);
            Assert.That(hands.TryPickupAnyHand(body, theirs, checkActionBlocker: false), Is.True);

            var before = entMan.GetComponent<GasTankComponent>(mine).Air.TotalMoles;
            var tools = ((WGPlayerPanelToolsData) panels.Section(WGPlayerPanelIds.Tools)!.GetData(panels.Request(session, player.UserId)!, null)!).Tools;
            foreach (var gas in new[] { Gas.Nitrogen, Gas.Plasma, Gas.Oxygen })
            {
                Assert.That(entMan.GetComponent<GasTankComponent>(theirs).Air.GetMoles(gas), Is.Zero, $"Precondition: no {gas} in the tank yet.");
                var refill = tools.Single(tool => tool.Name == $"Refill Internals {gas}");
                var used = panels.Run(session, player.UserId, null, WGPlayerPanelIds.Tools, WGToolsSection.Use, new WGPlayerPanelTextArgs(refill.Key)).GetAwaiter().GetResult();
                Assert.That(used.Done, Is.True, used.Text);
                Assert.That(entMan.GetComponent<GasTankComponent>(theirs).Air.GetMoles(gas), Is.GreaterThan(0f), $"{gas} is in the player's tank.");
                Assert.That(entMan.GetComponent<GasTankComponent>(mine).Air.TotalMoles, Is.EqualTo(before), "The staff member's tank stays as it was.");
            }
        });

        await server.RemoveDummySession(player);
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// The header is never a tab, even when the tab that was open is gone, and Overview's ticket button needs what the
    /// header's AHelp needs.
    /// </summary>
    [Test]
    public async Task TheHeaderIsNoTabAndSharesItsRights()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var panels = server.System<WGPlayerPanelSystem>();
        var session = await Promote(pair);
        WGPlayerPanelView view = null!;
        await server.WaitPost(() => view = panels.BuildView(panels.Request(session, session.UserId)!));

        await client.WaitAssertion(() =>
        {
            Assert.That(view.Sections.Any(section => section.Id == WGPlayerPanelIds.Header), Is.True, "Precondition: the header is among the sections.");
            var window = new WGPlayerPanelWindow();
            window.OpenCentered();
            view.ViewerFlags = AdminFlags.Admin | AdminFlags.Adminhelp;
            window.SetView(view);
            Assert.That(window.TabIds, Does.Contain(WGPlayerPanelIds.Overview).And.Not.Contain(WGPlayerPanelIds.Header));
            window.OpenTab(WGPlayerPanelIds.Header);
            Assert.That(window.Tab, Is.EqualTo(WGPlayerPanelIds.Overview));

            var overview = new WGPlayerPanelOverviewData();
            overview.Problems.Add(new WGPlayerPanelProblem("comment", "A ticket", Ticket: true));
            window.SetSection(new WGPlayerPanelSectionMessage(view.User, view.Slot, WGPlayerPanelIds.Overview, overview));
            Assert.That(TicketButton().Disabled, Is.False);
            view.ViewerFlags = AdminFlags.Admin;
            window.SetView(view);
            Assert.That(TicketButton().Disabled, Is.True, "It greys itself when the right is lost.");
            window.SetSection(new WGPlayerPanelSectionMessage(view.User, view.Slot, WGPlayerPanelIds.Overview, overview));
            Assert.That(TicketButton().Disabled, Is.True, "It is made grey without the right.");

            view.Sections.RemoveAll(section => section.Tab == WGPlayerPanelIds.Overview);
            window.SetView(view);
            Assert.That(window.TabIds, Does.Contain(window.Tab), "Another tab is open in its place.");
            window.Close();
            return;

            Button TicketButton()
            {
                var words = client.ResolveDependency<ILocalizationManager>().GetString("wg-player-panel-open-ticket");
                var control = Inside(window).OfType<WGOverviewControl>().Single();
                return Inside(control).OfType<Button>().Single(button => WGPlayerPanelParts.TextOf(button) == words);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// This Round sends the timeline, and its two log actions need the Logs flag. The entries come back with the action,
    /// for the viewer who asked.
    /// </summary>
    [Test]
    public async Task ThisRoundHasTheTimelineAndTheLogs()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var panels = server.System<WGPlayerPanelSystem>();
        var history = server.System<WGPlayerPanelHistorySystem>();
        var admins = server.ResolveDependency<IAdminManager>();
        var session = await Promote(pair);
        Task<WGPlayerPanelResult> load = null!;

        await server.WaitAssertion(() =>
        {
            history.Add(session.UserId, WGPlayerPanelMoment.Ship, "The Test Ship");
            var section = panels.Section(WGPlayerPanelIds.Round)!;
            var data = (WGPlayerPanelRoundData) section.GetData(panels.Request(session, session.UserId)!, null)!;
            Assert.That(data.Timeline[^1].Text, Is.EqualTo("The Test Ship"));
            Assert.That(panels.Section(WGPlayerPanelIds.Record)!.Actions.Select(action => action.Id), Does.Not.Contain(WGRoundSection.LoadLogs).And.Not.Contain(WGRoundSection.OpenLogs));

            var flags = admins.GetAdminData(session)!;
            var all = flags.Flags;
            flags.Flags = all & ~AdminFlags.Logs;
            Assert.That(panels.BuildView(panels.Request(session, session.UserId)!).Sections.Any(listed => listed.Id == WGPlayerPanelIds.Round), Is.True, "The timeline needs no Logs flag.");
            foreach (var action in new[] { WGRoundSection.LoadLogs, WGRoundSection.OpenLogs })
            {
                var refused = panels.Run(session, session.UserId, null, WGPlayerPanelIds.Round, action).GetAwaiter().GetResult();
                Assert.That(refused.Done, Is.False, action);
                Assert.That(refused.Data, Is.Null, action);
            }

            flags.Flags = all;
            load = panels.Run(session, session.UserId, null, WGPlayerPanelIds.Round, WGRoundSection.LoadLogs);
        });
        await pair.RunTicksSync(5);
        var loaded = await load;
        Assert.That(loaded.Done, Is.True, loaded.Text);
        Assert.That(loaded.Data, Is.TypeOf<WGPlayerPanelLogsData>());
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// The search takes the keyboard only when the panel is opened to look for somebody. Opened for a player, or turned to
    /// another, it leaves the keyboard to walking.
    /// </summary>
    [Test]
    public async Task TheSearchTakesTheKeyboardOnlyWithoutAPlayer()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var panels = server.System<WGPlayerPanelSystem>();
        var ui = client.ResolveDependency<IUserInterfaceManager>();
        var session = await Promote(pair);
        var other = await server.AddDummySession("WGNextPlayer");
        WGPlayerPanelWindow? window = null;

        await server.WaitPost(() => panels.Open(session, session.UserId));
        await WaitFor(pair, () => (window = Panel()) != null && window.TabIds.Any(), "The window never showed the player.");
        await client.WaitAssertion(() => Assert.That(window!.Players.SearchFocused, Is.False, "Opened for a player."));
        await server.WaitPost(() => panels.Open(session, other.UserId));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => Assert.That(window!.Players.SearchFocused, Is.False, "Turned to another player."));
        await server.WaitPost(() => panels.Panels.Single().Close());
        await WaitFor(pair, () => Panel() == null, "The window never closed.");

        await server.WaitPost(() => panels.Open(session));
        await WaitFor(pair, () => Panel() is { } opened && opened.Players.SearchFocused, "Opened without a player, the search never took the keyboard.");

        await server.WaitPost(() => panels.Panels.Single().Close());
        await server.RemoveDummySession(other);
        await pair.CleanReturnAsync();
        return;

        WGPlayerPanelWindow? Panel() => ui.WindowRoot.Children.OfType<WGPlayerPanelWindow>().FirstOrDefault();
    }

    /// <summary>A player who leaves while the panel is open stays open: the header says so and Kick greys itself.</summary>
    [Test]
    public async Task APlayerWhoLeavesStaysOpen()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var panels = server.System<WGPlayerPanelSystem>();
        var minds = server.System<SharedMindSystem>();
        var ui = client.ResolveDependency<IUserInterfaceManager>();
        var words = client.ResolveDependency<ILocalizationManager>();
        var map = await pair.CreateTestMap();
        var session = await Promote(pair);
        var player = await server.AddDummySession("WGWalksOut");
        var user = player.UserId;
        await server.WaitPost(() =>
        {
            minds.TransferTo(minds.GetOrCreateMind(user), server.EntMan.SpawnAttachedTo(Human, map.GridCoords));
            panels.Open(session, user, tab: WGPlayerPanelIds.Record);
        });
        await WaitFor(pair, () => Says("wg-player-panel-open-round") && Kick() is { Disabled: false }, "The window never showed the player in the round.");

        await server.RemoveDummySession(player);
        await WaitFor(pair, () => Says("wg-player-panel-open-left") && Kick() is { Disabled: true }, "The window never said that the player left.");
        await client.WaitAssertion(() => Assert.That(Panel()!.Tab, Is.EqualTo(WGPlayerPanelIds.Record), "The tab stays."));
        await server.WaitAssertion(() => Assert.That(panels.Panels.Single().User, Is.EqualTo(user)));

        await server.WaitPost(() => panels.Panels.Single().Close());
        await pair.CleanReturnAsync();
        return;

        WGPlayerPanelWindow? Panel() => ui.WindowRoot.Children.OfType<WGPlayerPanelWindow>().FirstOrDefault();
        bool Says(string key) => Panel() is { } window && Inside(window.HeaderBand).OfType<WGPanelChip>().Any(chip => chip.Word == words.GetString(key));
        Button? Kick() => Panel() is { } window
            ? Inside(window.PageContent).OfType<Button>().FirstOrDefault(button => WGPlayerPanelParts.TextOf(button) == words.GetString("wg-player-panel-kick"))
            : null;
    }

    /// <summary>
    /// An action pressed between two players reaches neither: not the one before, who is still shown, nor the one picked.
    /// Once the new one is there, the same button works on them.
    /// </summary>
    [Test]
    public async Task AnActionBetweenTwoPlayersReachesNeither()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var panels = server.System<WGPlayerPanelSystem>();
        var minds = server.System<SharedMindSystem>();
        var ui = client.ResolveDependency<IUserInterfaceManager>();
        var map = await pair.CreateTestMap();
        var session = await Promote(pair);
        var first = await server.AddDummySession("WGFirst");
        var second = await server.AddDummySession("WGSecond");
        EntityUid firstBody = default, secondBody = default;
        await server.WaitPost(() =>
        {
            firstBody = server.EntMan.SpawnAttachedTo(Human, map.GridCoords);
            secondBody = server.EntMan.SpawnAttachedTo(Human, map.GridCoords);
            minds.TransferTo(minds.GetOrCreateMind(first.UserId), firstBody);
            minds.TransferTo(minds.GetOrCreateMind(second.UserId), secondBody);
            panels.Open(session, first.UserId);
        });
        WGPlayerPanelWindow? window = null;
        await WaitFor(pair, () => (window = ui.WindowRoot.Children.OfType<WGPlayerPanelWindow>().FirstOrDefault()) != null
                                  && window.Players.Shown.Contains(second.UserId) && Freeze() is { Disabled: false }, "The window never showed the first player.");

        var sent = 0;
        await client.WaitPost(() =>
        {
            window!.OnMessage += message => sent += message is WGPlayerPanelActionMessage ? 1 : 0;
            window.Players.Search("WGSecond");
            window.Players.PickLit();
        });
        // Only the client moves here, so the server hasn't answered. The press goes to the button itself, past what covers it.
        await Press();
        Assert.That(sent, Is.Zero, "Nothing was sent.");
        await WaitFor(pair, () => panels.Panels.Single().User == second.UserId && !window!.Quick.GetChild(1).Visible, "The second player never came.");
        await server.WaitAssertion(() =>
        {
            Assert.That(server.EntMan.HasComponent<AdminFrozenComponent>(firstBody), Is.False);
            Assert.That(server.EntMan.HasComponent<AdminFrozenComponent>(secondBody), Is.False);
        });

        await Press();
        await WaitFor(pair, () => server.EntMan.HasComponent<AdminFrozenComponent>(secondBody), "The button never worked on the second player.");
        await server.WaitAssertion(() => Assert.That(server.EntMan.HasComponent<AdminFrozenComponent>(firstBody), Is.False));

        await server.WaitPost(() => panels.Panels.Single().Close());
        await server.RemoveDummySession(first);
        await server.RemoveDummySession(second);
        await pair.CleanReturnAsync();
        return;

        Button? Freeze() => Inside(window!.Quick).OfType<Button>()
            .FirstOrDefault(button => button.Visible && WGPlayerPanelParts.TextOf(button) == client.ResolveDependency<ILocalizationManager>().GetString("wg-player-panel-freeze"));

        async Task Press()
        {
            var button = Freeze()!;
            foreach (var state in new[] { BoundKeyState.Down, BoundKeyState.Up })
            {
                var middle = button.PixelSize / 2;
                var place = new ScreenCoordinates(button.GlobalPixelPosition + middle, button.Window?.Id ?? default);
                await client.DoGuiEvent(button, new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, state, place, default, middle / button.UIScale, middle));
            }
        }
    }

    [Reflect(false)]
    private sealed class TestSection : WGPlayerPanelSection
    {
        public const string Slow = "Slow";
        public const string Quick = "Quick";
        public const string Secret = "Secret";
        public const string Breaks = "Breaks";

        public TaskCompletionSource<WGPlayerPanelResult> Answer = new();
        public bool Fails;
        public bool Answered;
        public int Loads;

        public override string Id => "WGTestSlowSection";
        public override string Tab => WGPlayerPanelIds.Overview;
        public override LocId Name => "wg-player-panel-section-tools";
        public override string Icon => "toolbox";
        public override AdminFlags Flags => AdminFlags.Admin;
        public override WGPlayerPanelWorks Works => WGPlayerPanelWorks.Account;

        public override IReadOnlyList<WGPlayerPanelAction> Actions { get; } = new WGPlayerPanelAction[]
        {
            new(Slow, "wg-player-panel-use-tool", AdminFlags.Admin),
            new(Quick, "wg-player-panel-use-tool", AdminFlags.Admin),
            new(Secret, "wg-player-panel-use-tool", AdminFlags.Logs),
            new(Breaks, "wg-player-panel-use-tool", AdminFlags.Admin),
        };

        public override Task<object?> Load(WGPlayerPanelRequest request)
        {
            Loads++;
            return Fails ? throw new InvalidOperationException("The test wants this to fail.") : base.Load(request);
        }

        public override WGPlayerPanelData? GetData(WGPlayerPanelRequest request, object? loaded) => null;

        public override async Task<WGPlayerPanelResult> RunAsync(WGPlayerPanelRequest request, string action, WGPlayerPanelArgs? args)
        {
            if (action == Quick)
                return WGPlayerPanelResult.Ok(Quick);

            if (action == Breaks)
                throw new InvalidOperationException("The test wants this to fail.");

            var result = await Answer.Task;
            Answered = true;
            return result;
        }
    }

    private static async Task<ICommonSession> Promote(TestPair pair)
    {
        var server = pair.Server;
        var admins = server.ResolveDependency<IAdminManager>();
        var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);
        await server.WaitPost(() =>
        {
            if (admins.IsAdmin(session, includeDeAdmin: true))
                admins.ReAdmin(session);
            else
                admins.PromoteHost(session);
        });
        await pair.RunTicksSync(5);
        Assert.That(admins.HasAdminFlag(session, AdminFlags.Admin), Is.True, "Precondition: the player is an admin.");
        return session;
    }

    /// <summary>Waits for a log entry about a player that has all of these words.</summary>
    private static async Task<bool> IsLogged(TestPair pair, NetUserId user, params string[] words)
    {
        var logs = pair.Server.ResolveDependency<IAdminLogManager>();
        for (var i = 0; i < 300; i++)
        {
            await pair.RunTicksSync(5);
            await Task.Delay(5);
            Task<List<Content.Shared.Administration.Logs.SharedAdminLog>> search = null!;
            await pair.Server.WaitPost(() => search = logs.CurrentRoundLogs(new LogFilter { AnyPlayers = new[] { user.UserId } }));
            if ((await search).Any(log => words.All(word => log.Message.Contains(word))))
                return true;
        }

        return false;
    }

    private static IEnumerable<Control> Inside(Control control)
    {
        foreach (var child in control.Children)
        {
            yield return child;
            foreach (var deeper in Inside(child))
            {
                yield return deeper;
            }
        }
    }

    private static async Task WaitFor(TestPair pair, Func<bool> done, string message)
    {
        var met = false;
        for (var i = 0; i < 300 && !met; i++)
        {
            await pair.RunTicksSync(2);
            await Task.Delay(5);
            await pair.Client.WaitPost(() => met = done());
        }

        Assert.That(met, message);
    }

    private static string Words(Robust.UnitTesting.RobustIntegrationTest.ServerIntegrationInstance server, string id)
    {
        return server.ResolveDependency<ILocalizationManager>().GetString(id);
    }

    private static IEnumerable<AdminFlags> Bits(AdminFlags flags)
    {
        for (var i = 0; i < 32; i++)
        {
            var flag = (AdminFlags) (1u << i);
            if ((flags & flag) != 0)
                yield return flag;
        }
    }

    private static WGPlayerPanelRow Row(string username, string character)
    {
        return new WGPlayerPanelRow(new NetUserId(Guid.NewGuid()), username, character, string.Empty, string.Empty, string.Empty, null,
            WGPlayerPanelState.Alive, WGPlayerPanelRowFlags.None);
    }
}
