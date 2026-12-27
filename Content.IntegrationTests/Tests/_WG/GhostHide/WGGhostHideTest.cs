#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Ghost;
using Content.Server._WG.GhostEvents;
using Content.Server._WG.GhostHide;
using Content.Server.Administration.Managers;
using Content.Server.Chat.Managers;
using Content.Server.Chat.Systems;
using Content.Server.Database;
using Content.Server.EUI;
using Content.Server.Radio.EntitySystems;
using Content.Shared._WG.Ghost;
using Content.Shared._WG.GhostEvents;
using Content.Shared._WG.GhostHide;
using Content.Shared.Chat;
using Content.Shared.Follower;
using Content.Shared.Follower.Components;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Server.Console;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using ClientHides = Content.Client._WG.GhostHide.WGGhostHideSystem;

namespace Content.IntegrationTests.Tests._WG.GhostHide;

/// <summary>What a player no longer sees and hears of another they hid from their ghost, and how that ends.</summary>
[TestFixture]
[TestOf(typeof(WGGhostHideSystem))]
public sealed class WGGhostHideTest
{
    private static PoolSettings Settings => new() { Connected = true, Dirty = true };

    private static readonly SoundPathSpecifier Sound = new("/Audio/Effects/sparks4.ogg");

    private static readonly ProtoId<RadioChannelPrototype> Radio = "Common";

    /// <summary>
    /// Every body the hidden player played this round is out of the world and the menu, with its light and its sounds, also one they
    /// get later. A body somebody else plays now isn't, and alive the player sees all of them.
    /// </summary>
    [Test]
    public async Task BodiesAreLeftOutOfTheViewAndTheMenu()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var others = await Dummies(pair, 2);
        var (hidden, other) = (others[0], others[1]);
        var viewer = pair.Player!;
        EntityUid ghost = default, first = default, second = default;

        await server.WaitPost(() =>
        {
            first = Body(pair, hidden, map.GridCoords);
            server.System<SharedPointLightSystem>().EnsureLight(first);
            ghost = Ghost(pair, viewer, map.GridCoords);
            entMan.System<FollowerSystem>().StartFollowingEntity(ghost, first);
        });
        await pair.RunTicksSync(10);
        await AssertShown(pair, first, true, "before anybody is hidden");

        Assert.That(await Hide(pair, viewer, first), Is.EqualTo(WGGhostHideResult.Hidden));
        await AssertShown(pair, first, false, "after hiding");
        await server.WaitPost(() =>
        {
            Assert.That(entMan.HasComponent<FollowerComponent>(ghost), Is.False, "The ghost still orbits who it hid.");
            entMan.System<FollowerSystem>().StartFollowingEntity(ghost, first);
            server.System<SharedAudioSystem>().PlayPvs(Sound, first);
        });
        await pair.RunTicksSync(10);
        await pair.Client.WaitAssertion(() =>
        {
            var client = pair.Client.EntMan;
            var body = pair.ToClientUid(first);
            Assert.That(client.GetComponent<PointLightComponent>(body).ContainerOccluded, Is.True, "Their light still shines.");
            var sounds = new List<float>();
            var query = client.AllEntityQueryEnumerator<AudioComponent, TransformComponent>();
            while (query.MoveNext(out _, out var audio, out var xform))
            {
                if (xform.ParentUid == body)
                    sounds.Add(audio.Params.Volume);
            }

            Assert.That(sounds, Is.Not.Empty, "The sound isn't on the body, so this tests nothing.");
            Assert.That(sounds, Is.All.LessThan(-70f), "Their sounds are still heard.");
        });
        await server.WaitPost(() =>
        {
            Assert.That(entMan.HasComponent<FollowerComponent>(ghost), Is.False, "A ghost can still orbit who it hid.");
            second = Body(pair, hidden, map.GridCoords);
        });
        await pair.RunTicksSync(10);
        await AssertShown(pair, first, false, "as the body they left");
        await AssertShown(pair, second, false, "as a new body");

        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(other, first));
        await pair.RunTicksSync(10);
        await AssertShown(pair, first, true, "once somebody else plays it");

        await server.WaitPost(() => Body(pair, viewer, map.GridCoords));
        await pair.RunTicksSync(10);
        Assert.That(server.System<WGGhostHideSystem>().HiddenFrom(viewer.UserId), Is.Null, "A hide is in force for the living.");
        await pair.Client.WaitAssertion(() =>
            Assert.That(pair.Client.EntMan.GetComponent<SpriteComponent>(pair.ToClientUid(second)).Visible, Is.True, "The living don't see somebody."));

        await pair.CleanReturnAsync();
    }

    /// <summary>Their events, pings and ghosts among the orbits are out of the menu too.</summary>
    [Test]
    public async Task TheMenuTellsNothingOfThem()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var hidden = (await Dummies(pair, 1))[0];
        var viewer = pair.Player!;
        EntityUid target = default, theirs = default;

        await server.WaitPost(() =>
        {
            target = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            theirs = Ghost(pair, hidden, map.GridCoords);
            entMan.System<FollowerSystem>().StartFollowingEntity(theirs, target);
            Ghost(pair, viewer, map.GridCoords);
            Assert.That(server.System<WGGhostPingSystem>().TryPing(hidden, target).Result, Is.EqualTo(WGGhostPingResult.Sent));
            Assert.That(Rows(target).Any(row => row.Category == GhostOrbitCategory.Interest), Is.True);
            Assert.That(Rows(target).Where(row => row.Category == GhostOrbitCategory.Npc).Select(row => row.Followers), Is.EqualTo(new[] { 1 }));
        });

        Assert.That(await Hide(pair, viewer, theirs), Is.EqualTo(WGGhostHideResult.Hidden));
        await server.WaitAssertion(() =>
        {
            Assert.That(Rows(theirs), Is.Empty, "Their ghost is listed.");
            Assert.That(Rows(target).Any(row => row.Category == GhostOrbitCategory.Interest), Is.False, "Their ping is listed.");
            Assert.That(Rows(target).Where(row => row.Category == GhostOrbitCategory.Npc).Select(row => row.Followers), Is.EqualTo(new[] { 0 }),
                "Their ghost counts among the orbits.");
            Assert.That(server.System<GhostOrbitSystem>().WatchRows(viewer).Any(row => row.Entity == entMan.GetNetEntity(target)), Is.False,
                "The auto-observer is sent to what they pinged.");
        });

        await pair.CleanReturnAsync();
        return;

        GhostOrbitTarget[] Rows(EntityUid uid)
        {
            return server.System<GhostOrbitSystem>().SharedTargets(viewer.AttachedEntity!.Value, false)
                .Where(row => row.Entity == entMan.GetNetEntity(uid)).ToArray();
        }
    }

    /// <summary>Nothing they say reaches the ghost, whichever way it goes. Staff on duty are still read in OOC.</summary>
    [Test]
    public async Task ChatOfEveryKindIsLeftOut()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var others = await Dummies(pair, 2);
        var viewer = pair.Player!;
        var bodies = new EntityUid[2];
        await server.WaitPost(() =>
        {
            for (var i = 0; i < 2; i++)
            {
                bodies[i] = Body(pair, others[i], map.GridCoords);
                entMan.EnsureComponent<TelecomExemptComponent>(bodies[i]);
            }

            Ghost(pair, viewer, map.GridCoords);
        });
        await pair.RunTicksSync(10);
        Assert.That(await Hide(pair, viewer, bodies[0]), Is.EqualTo(WGGhostHideResult.Hidden));

        await SayAll("marble");
        await pair.Client.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var way in Ways)
                {
                    Assert.That(Reads($"marble {way} by other"), Is.True, $"Somebody else's {way} is lost too.");
                    Assert.That(Reads($"marble {way} by hidden"), Is.False, $"Their {way} is still read.");
                }
            });
        });

        await server.WaitPost(() => Body(pair, viewer, map.GridCoords));
        await pair.RunTicksSync(10);
        await SayAll("copper");
        await pair.Client.WaitAssertion(() => Assert.That(Reads("copper speech by hidden"), Is.True, "The living don't hear somebody."));
        await pair.CleanReturnAsync();
        return;

        async Task SayAll(string word)
        {
            await server.WaitPost(() =>
            {
                var chat = entMan.System<ChatSystem>();
                var manager = server.ResolveDependency<IChatManager>();
                for (var i = 0; i < 2; i++)
                {
                    var who = i == 0 ? "hidden" : "other";
                    var author = others[i].UserId;
                    chat.TrySendInGameICMessage(bodies[i], $"{word} speech by {who}", InGameICChatType.Speak, ChatTransmitRange.Normal);
                    chat.TrySendInGameICMessage(bodies[i], $"{word} whisper by {who}", InGameICChatType.Whisper, ChatTransmitRange.Normal);
                    chat.TrySendInGameICMessage(bodies[i], $"{word} emote by {who}", InGameICChatType.Emote, ChatTransmitRange.Normal);
                    entMan.System<RadioSystem>().SendRadioMessage(bodies[i], $"{word} radio by {who}", Radio, bodies[i]);
                    foreach (var (way, channel) in new[] { ("dead", ChatChannel.Dead), ("looc", ChatChannel.LOOC) })
                    {
                        var text = $"{word} {way} by {who}";
                        manager.ChatMessageToMany(channel, text, text, bodies[i], false, false, new List<INetChannel> { viewer.Channel }, author: author);
                    }

                    var ooc = $"{word} ooc by {who}";
                    manager.ChatMessageToAll(ChatChannel.OOC, ooc, ooc, EntityUid.Invalid, false, false, author: author);
                }
            });
            await pair.RunTicksSync(20);
        }

        bool Reads(string text)
        {
            return pair.Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>().History
                .Any(entry => entry.Msg.Message.Contains(text, StringComparison.OrdinalIgnoreCase));
        }
    }

    private static readonly string[] Ways = { "speech", "whisper", "emote", "radio", "dead", "looc", "ooc" };

    /// <summary>Hides pause while their player has staff rights on, and while the feature is off.</summary>
    [Test]
    public async Task StaffRightsAndTheSwitchPauseIt()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var hidden = (await Dummies(pair, 1))[0];
        var viewer = pair.Player!;
        var admins = server.ResolveDependency<IAdminManager>();
        EntityUid body = default;
        await server.WaitPost(() =>
        {
            body = Body(pair, hidden, map.GridCoords);
            Ghost(pair, viewer, map.GridCoords);
        });
        await pair.RunTicksSync(10);
        Assert.That(await Hide(pair, viewer, body), Is.EqualTo(WGGhostHideResult.Hidden));
        await AssertShown(pair, body, false, "at first");

        await server.WaitPost(() => admins.ReAdmin(viewer));
        await pair.RunTicksSync(10);
        await AssertShown(pair, body, true, "to staff");
        await server.WaitPost(() => admins.DeAdmin(viewer));
        await pair.RunTicksSync(10);
        await AssertShown(pair, body, false, "after stepping down");

        await server.WaitPost(() => server.CfgMan.SetCVar(WGGhostHideCVars.Enabled, false));
        await pair.RunTicksSync(10);
        await AssertShown(pair, body, true, "with the feature off");
        Assert.That(await Hide(pair, viewer, body), Is.EqualTo(WGGhostHideResult.Off));
        await server.WaitPost(() => server.CfgMan.SetCVar(WGGhostHideCVars.Enabled, true));
        await pair.CleanReturnAsync();
    }

    /// <summary>Who can be hidden, how many, and that asking and undoing work for those who may.</summary>
    [Test]
    public async Task LimitRequestAndUndo()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var others = await Dummies(pair, 2);
        var viewer = pair.Player!;
        var db = server.ResolveDependency<IServerDbManager>();
        var admins = server.ResolveDependency<IAdminManager>();
        var hides = server.System<WGGhostHideSystem>();
        var limit = server.CfgMan.GetCVar(WGGhostHideCVars.Limit);
        EntityUid first = default, second = default, nobody = default;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(WGGhostHideCVars.Limit, 1);
            first = Body(pair, others[0], map.GridCoords);
            second = Body(pair, others[1], map.GridCoords);
            nobody = server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            Body(pair, viewer, map.GridCoords);
        });
        await pair.RunTicksSync(10);
        Assert.That(await Hide(pair, viewer, first), Is.EqualTo(WGGhostHideResult.NotGhost));

        await server.WaitPost(() => Ghost(pair, viewer, map.GridCoords));
        Assert.That(await Hide(pair, viewer, nobody), Is.EqualTo(WGGhostHideResult.Nobody));
        Assert.That(await Hide(pair, viewer, first, "for staff"), Is.EqualTo(WGGhostHideResult.Hidden));
        Assert.That(await Hide(pair, viewer, first), Is.EqualTo(WGGhostHideResult.Already));
        Assert.That(await Hide(pair, viewer, second), Is.EqualTo(WGGhostHideResult.TooMany));

        var client = pair.Client.System<ClientHides>();
        var entry = client.Own.Single();
        Assert.That(entry.Name, Is.EqualTo(server.EntMan.GetComponent<MetaDataComponent>(first).EntityName));
        Assert.That(entry.Requested, Is.False);
        await pair.Client.WaitPost(() => client.RequestUndo(entry.Id));
        await pair.RunTicksSync(10);
        Assert.That(client.Own.Single().Requested, Is.True, "The player isn't shown that they asked.");
        var row = (await Run(pair, () => db.GetGhostHideRowsAsync(100))).Single(hide => hide.Id == entry.Id);
        Assert.Multiple(() =>
        {
            Assert.That(row.Requested, Is.Not.Null);
            Assert.That(row.Note, Is.EqualTo("for staff"));
            Assert.That(row.Player, Is.EqualTo(viewer.Name));
        });

        // Neither the command nor the panel is for somebody without staff rights.
        await server.WaitAssertion(() =>
        {
            Assert.That(admins.IsAdmin(viewer), Is.False);
            Assert.That(server.ResolveDependency<IConGroupController>().CanCommand(viewer, "ghosthides"), Is.False);
            var panel = new WGGhostHideEui();
            server.ResolveDependency<EuiManager>().OpenEui(panel, viewer);
            panel.HandleMessage(new WGGhostHideUndoMessage(new List<int> { entry.Id }));
            Assert.That(panel.IsShutDown, Is.True, "The panel stays open for a player.");
        });
        await pair.RunTicksSync(10);
        Assert.That((await Run(pair, () => db.GetGhostHideRowsAsync(100))).Count(hide => hide.Id == entry.Id), Is.EqualTo(1), "A player undid a hide.");

        Assert.That(await Run(pair, () => hides.UndoAsync(entry.Id, "test staff")), Is.Not.Null);
        Assert.That((await Run(pair, () => db.GetGhostHideRowsAsync(100))).Any(hide => hide.Id == entry.Id), Is.False);
        Assert.That(client.Own, Is.Empty);
        await AssertShown(pair, first, true, "after it was undone");
        await pair.Client.WaitAssertion(() => Assert.That(Told(pair, entry.Name), Is.True, "The player isn't told."));
        Assert.That(await Hide(pair, viewer, first), Is.EqualTo(WGGhostHideResult.Hidden), "They can't be hidden again.");
        await server.WaitPost(() => server.CfgMan.SetCVar(WGGhostHideCVars.Limit, limit));
        await pair.CleanReturnAsync();
    }

    /// <summary>A hide is still there after its player was away, and one undone meanwhile is told of and gone.</summary>
    [Test]
    public async Task LastsAcrossAReconnect()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var hidden = (await Dummies(pair, 1))[0];
        var viewer = pair.Player!;
        var hides = server.System<WGGhostHideSystem>();
        EntityUid body = default;
        await server.WaitPost(() =>
        {
            body = Body(pair, hidden, map.GridCoords);
            Ghost(pair, viewer, map.GridCoords);
        });
        await pair.RunTicksSync(10);
        Assert.That(await Hide(pair, viewer, body), Is.EqualTo(WGGhostHideResult.Hidden));
        var entry = pair.Client.System<ClientHides>().Own.Single();

        await Leave(pair);
        viewer = await Return(pair, viewer.Name);
        await server.WaitPost(() => Ghost(pair, viewer, map.GridCoords));
        await pair.RunTicksSync(10);
        await AssertShown(pair, body, false, "after coming back");

        await Leave(pair);
        Assert.That(await Run(pair, () => hides.UndoAsync(entry.Id, "test staff")), Is.Not.Null);
        viewer = await Return(pair, viewer.Name);
        await pair.Client.WaitAssertion(() => Assert.That(Told(pair, entry.Name), Is.True, "The player isn't told once they are back."));
        await server.WaitPost(() => Ghost(pair, viewer, map.GridCoords));
        await pair.RunTicksSync(10);
        await AssertShown(pair, body, true, "after staff undid it");
        Assert.That(await Run(pair, () => server.ResolveDependency<IServerDbManager>().GetGhostHidesAsync(viewer.UserId.UserId)), Is.Empty,
            "The row stays though the player was told.");
        await pair.CleanReturnAsync();
    }

    /// <summary>Whoever is hidden notices nothing: no message, no list, and nothing left out of their own view.</summary>
    [Test]
    public async Task TheHiddenPlayerIsToldNothing()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var viewer = (await Dummies(pair, 1))[0];
        var hidden = pair.Player!;
        EntityUid body = default, ghost = default;
        await server.WaitPost(() =>
        {
            // Staff would read of others who join.
            server.ResolveDependency<IAdminManager>().DeAdmin(hidden);
            body = Body(pair, hidden, map.GridCoords);
            ghost = Ghost(pair, viewer, map.GridCoords);
        });
        await pair.RunTicksSync(20);
        var chat = pair.Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
        var lines = chat.History.Count;
        Assert.That(await Hide(pair, viewer, body), Is.EqualTo(WGGhostHideResult.Hidden));
        await pair.RunTicksSync(10);
        await pair.Client.WaitAssertion(() =>
        {
            // The body stands in the open, and the game warns of that by itself.
            var vacuum = Loc.GetString("wolfmed-vacuum-exposed");
            Assert.That(chat.History.Skip(lines).Select(line => line.Msg.Message).Where(line => line != vacuum), Is.Empty, "The hidden player got a message.");
            Assert.That(pair.Client.System<ClientHides>().Own, Is.Empty);
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<WGGhostHideSystem>().HiddenFrom(viewer.UserId), Is.Not.Null);
            Assert.That(server.System<WGGhostHideSystem>().Hides(hidden.UserId, ghost), Is.False, "It goes both ways.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Hides whoever plays a body and waits until it is saved and in force.</summary>
    private static Task<WGGhostHideResult> Hide(TestPair pair, ICommonSession viewer, EntityUid target, string note = "")
    {
        return Run(pair, () => pair.Server.System<WGGhostHideSystem>().HideAsync(viewer, target, note));
    }

    /// <summary>Runs something on the server that waits for the database, which may need ticks to go on, and lets the client hear of it.</summary>
    private static async Task<T> Run<T>(TestPair pair, Func<Task<T>> start)
    {
        Task<T> task = default!;
        await pair.Server.WaitPost(() => task = start());
        await Until(pair, () => task.IsCompleted, "The server never finished.");
        await pair.RunTicksSync(10);
        return await task;
    }

    /// <summary>Runs both sides until something is so on the server.</summary>
    private static async Task Until(TestPair pair, Func<bool> done, string otherwise)
    {
        var met = false;
        for (var i = 0; i < 600 && !met; i++)
        {
            await pair.RunTicksSync(1);
            await pair.Server.WaitPost(() => met = done());
        }

        Assert.That(met, Is.True, otherwise);
    }

    /// <summary>Whether the server has loaded what it keeps of a player, which it only starts on once they are in the game.</summary>
    private static bool Loaded(TestPair pair, ICommonSession session)
    {
        return session.Status == SessionStatus.InGame && pair.Server.ResolveDependency<UserDbDataManager>().IsLoadComplete(session);
    }

    /// <summary>Whether the client got a server message with a name in it.</summary>
    private static bool Told(TestPair pair, string name)
    {
        return pair.Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>().History
            .Any(line => line.Msg.Channel == ChatChannel.Server && line.Msg.Message.Contains(name));
    }

    /// <summary>Checks a body in the client's world and in the list its ghost menu would get.</summary>
    private static async Task AssertShown(TestPair pair, EntityUid body, bool shown, string when)
    {
        await pair.Client.WaitAssertion(() =>
        {
            var uid = pair.ToClientUid(body);
            Assert.That(pair.Client.EntMan.GetComponent<SpriteComponent>(uid).Visible, Is.EqualTo(shown), $"The view is wrong {when}.");
            Assert.That(pair.Client.System<ClientHides>().Hides(uid), Is.EqualTo(!shown), $"The client is told the wrong thing {when}.");
        });
        await pair.Server.WaitAssertion(() =>
        {
            var server = pair.Server;
            var viewer = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);
            var listed = server.System<GhostOrbitSystem>()
                .SharedTargets(viewer.AttachedEntity!.Value, server.ResolveDependency<IAdminManager>().IsAdmin(viewer), false)
                .Any(row => row.Entity == server.EntMan.GetNetEntity(body));

            // The list is built once for a few seconds, so a new body may only be missing from it.
            if (!shown)
                Assert.That(listed, Is.False, $"The menu lists them {when}.");
        });
    }

    /// <summary>Players without a client, once the server has loaded what it keeps of them.</summary>
    private static async Task<ICommonSession[]> Dummies(TestPair pair, int count)
    {
        var sessions = await pair.Server.AddDummySessions(count);
        await Until(pair, () => sessions.All(session => Loaded(pair, session)), "The dummies never got into the game.");
        await pair.Server.WaitPost(() =>
        {
            var admins = pair.Server.ResolveDependency<IAdminManager>();
            foreach (var session in sessions.Where(session => admins.IsAdmin(session)))
            {
                admins.DeAdmin(session);
            }
        });
        return sessions;
    }

    private static EntityUid Body(TestPair pair, ICommonSession session, EntityCoordinates at)
    {
        var body = pair.Server.EntMan.SpawnAttachedTo("MobHuman", at);
        pair.Server.PlayerMan.SetAttachedEntity(session, body);
        return body;
    }

    /// <summary>Makes a player a ghost without staff rights.</summary>
    private static EntityUid Ghost(TestPair pair, ICommonSession session, EntityCoordinates at)
    {
        var admins = pair.Server.ResolveDependency<IAdminManager>();
        if (admins.IsAdmin(session))
            admins.DeAdmin(session);

        var ghost = pair.Server.EntMan.SpawnAttachedTo("MobObserver", at);
        pair.Server.PlayerMan.SetAttachedEntity(session, ghost);
        return ghost;
    }

    private static async Task Leave(TestPair pair)
    {
        await pair.Client.WaitPost(() => pair.Client.ResolveDependency<IClientNetManager>().ClientDisconnect("test"));
        await pair.RunTicksSync(10);
    }

    private static async Task<ICommonSession> Return(TestPair pair, string name)
    {
        await Task.WhenAll(pair.Client.WaitIdleAsync(), pair.Server.WaitIdleAsync());
        pair.Client.SetConnectTarget(pair.Server);
        await pair.Client.WaitPost(() => pair.Client.ResolveDependency<IClientNetManager>().ClientConnect(null!, 0, name));
        ICommonSession? session = null;
        await Until(pair, () => pair.Server.PlayerMan.TryGetSessionByUsername(name, out session) && Loaded(pair, session), "The player never got back into the game.");
        await pair.RunTicksSync(20);
        return session!;
    }
}
