#nullable enable
using System.Linq;
using Content.Client._WG.ChatInput;
using Content.Client._WG.StaffMentions;
using Content.Client.Administration.Managers;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Pair;
using Content.Server._WG.StaffMentions;
using Content.Server.Administration.Managers;
using Content.Server.Chat.Managers;
using Content.Server.Chat.Systems;
using Content.Shared._WG.StaffMentions;
using Content.Shared.Administration;
using Content.Shared.Chat;
using Content.Shared.Mind;
using Content.Shared.Players;
using Robust.Client.UserInterface;
using Robust.Server.Player;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._WG.StaffMentions;

/// <summary>
/// Staff pings end to end: a player's "@name" stays plain, a staff member's pings the named player, and in an
/// in-character channel the username never reaches the text everyone hears.
/// </summary>
[TestFixture]
public sealed class StaffMentionTest
{
    private const int MaxWaitTicks = 300;

    [Test]
    public async Task PingTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var chatManager = server.ResolveDependency<IChatManager>();
        var chatSys = entMan.System<ChatSystem>();
        var mentions = entMan.System<WGStaffMentionSystem>();
        var admins = server.ResolveDependency<IAdminManager>();
        var session = server.ResolveDependency<IPlayerManager>().Sessions.Single();
        var name = session.Name;
        var chat = pair.Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
        var pings = pair.Client.ResolveDependency<IUserInterfaceManager>().GetUIController<WGStaffMentionUIController>();

        // A test client logs in from localhost as an admin; with its rights off it is a player like any other.
        var clientAdmin = pair.Client.ResolveDependency<IClientAdminManager>();
        await server.WaitPost(() =>
        {
            if (admins.GetAdminData(session) != null)
                admins.DeAdmin(session);
        });
        await WaitFor(pair, () => admins.GetAdminData(session) == null && !clientAdmin.IsActive(), "the player's admin rights going off");

        // A player who isn't staff writes the name as plain text.
        await server.WaitPost(() => chatManager.TrySendOOCMessage(session, $"plain words @{name}", OOCChatType.OOC));
        var plain = await WaitForMessage(pair, chat, "plain words");
        Assert.Multiple(() =>
        {
            Assert.That(plain.WrappedMessage, Does.Not.Contain(WGStaffMentions.Attribute), "A player's @name pinged.");
            Assert.That(plain.MessageColorOverride, Is.Null);
        });

        await server.WaitPost(() =>
        {
            if (admins.GetAdminData(session, includeDeAdmin: true) != null)
                admins.ReAdmin(session);
            else
                admins.PromoteHost(session);
        });
        await WaitFor(pair, () => admins.HasAdminFlag(session, AdminFlags.Admin) && clientAdmin.IsActive(),
            "the player becoming staff");

        // In OOC the ping stays in the text, highlighted for the pinged player.
        await server.WaitPost(() => chatManager.TrySendOOCMessage(session, $"ooc check @{name.ToUpperInvariant()}", OOCChatType.OOC));
        var ooc = await WaitForMessage(pair, chat, "ooc check");
        Assert.Multiple(() =>
        {
            Assert.That(ooc.Message, Does.Contain(name.ToUpperInvariant()), "OOC should keep the ping in its text.");
            Assert.That(ooc.WrappedMessage, Does.Contain(WGStaffMentions.Attribute), "The pinged name isn't marked.");
            Assert.That(ooc.WrappedMessage, Does.Not.Contain(WGStaffMentions.ServerColor), "The client didn't swap in its colour.");
            Assert.That(ooc.MessageColorOverride, Is.Not.Null, "The pinged line isn't tinted.");
            Assert.That(ooc.AudioPath, Is.Null, "The client should play the ping itself.");
        });

        // In character the username is taken out of the text before anyone hears it.
        var map = await pair.CreateTestMap();
        var minds = entMan.System<SharedMindSystem>();
        var body = EntityUid.Invalid;
        await server.WaitPost(() =>
        {
            minds.WipeMind(session.ContentData()?.Mind);
            body = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            minds.TransferTo(minds.CreateMind(session.UserId).Owner, body);
        });
        await pair.RunTicksSync(5);

        await server.WaitPost(() => chatSys.TrySendInGameICMessage(body, $"@{name}, stand by for orders",
            InGameICChatType.Speak, ChatTransmitRange.Normal, player: session));
        var said = await WaitForMessage(pair, chat, "stand by for orders");
        Assert.Multiple(() =>
        {
            Assert.That(said.Channel, Is.EqualTo(ChatChannel.Local));
            Assert.That(said.Message, Does.Not.Contain(name).IgnoreCase, "The username reached the spoken text.");
            Assert.That(SharedChatSystem.GetStringInsideTag(said, "BubbleContent"), Does.Not.Contain(name).IgnoreCase,
                "The username reached the speech bubble.");
            Assert.That(said.WrappedMessage, Does.Contain(WGStaffMentions.Attribute), "The pinged player's line isn't marked.");
        });

        // While a ping is sent, only the pinged player gets a copy of their own; anyone else gets the line as spoken.
        await server.WaitAssertion(() =>
        {
            var msg = new ChatMessage(ChatChannel.Local, "x", "x", NetEntity.Invalid, null);
            var other = new NetUserId(Guid.NewGuid());
            using (mentions.Begin(session, $"@{name} hold", true, out var sent))
            {
                Assert.That(sent, Is.EqualTo("hold"));
                Assert.That(mentions.ForRecipient(msg, session.UserId).AudioPath, Is.EqualTo(WGStaffMentions.PingSound),
                    "The pinged player has no copy of their own.");
                Assert.That(mentions.ForRecipient(msg, other), Is.SameAs(msg), "Someone else got a copy meant for the pinged player.");

                // A radio speaker relays the line with no player behind it: the pinged player still gets the ping.
                using (mentions.Begin(null, "hold", true, out _))
                {
                    Assert.That(mentions.ForRecipient(msg, session.UserId).AudioPath, Is.EqualTo(WGStaffMentions.PingSound),
                        "A relayed line lost the ping.");
                }

                // A player's own message sent meanwhile carries no ping.
                using (mentions.Begin(session, "no pings here", true, out _))
                {
                    Assert.That(mentions.ForRecipient(msg, session.UserId), Is.SameAs(msg), "An unrelated message pinged.");
                }
            }

            Assert.That(mentions.ForRecipient(msg, session.UserId), Is.SameAs(msg),
                "Outside a message's sending, nobody gets a copy of their own.");

            // In character, a routing prefix is set aside while the pings come out, then put back.
            using (mentions.Begin(session, $";@{name}", true, out var radio, routed: true))
                Assert.That(radio, Is.Empty, "A radio prefix alone was left to send.");
            using (mentions.Begin(session, $";@{name},", true, out var comma, routed: true))
                Assert.That(comma, Is.Empty, "A radio prefix and a comma were left to send.");
            using (mentions.Begin(session, $";@{name}: hello", true, out var colon, routed: true))
                Assert.That(colon, Is.EqualTo("; hello"));
            using (mentions.Begin(session, $":v@{name} hello", true, out var keyed, routed: true))
                Assert.That(keyed, Is.EqualTo(":v hello"), "A ping straight after a radio key was missed.");

            // LOOC and dead chat have no routing prefix, so ":)" is just what was written.
            using (mentions.Begin(session, $":) @{name}", true, out var smile))
                Assert.That(smile, Is.EqualTo(":)"));
        });

        // A message that is nothing but pings isn't spoken at all.
        var before = chat.History.Count;
        await server.WaitPost(() => chatSys.TrySendInGameICMessage(body, $"@{name}",
            InGameICChatType.Speak, ChatTransmitRange.Normal, player: session));
        await pair.RunTicksSync(10);
        Assert.That(chat.History.Skip(before).Any(h => h.Msg.Channel == ChatChannel.Local), Is.False,
            "A message of only pings was spoken.");

        // Tab after "@" completes the username, and a message opening with a ping isn't an emote.
        await pair.Client.WaitAssertion(() =>
        {
            var edit = new WGChatInputEdit();
            edit.Text = "hey @" + name[..3];
            Assert.That(pings.TryComplete(edit, false), Is.True);
            Assert.That(edit.Text, Is.EqualTo($"hey @{name} "));
            Assert.That(edit.CursorPosition, Is.EqualTo(edit.Text.Length));

            Assert.That(pings.OpensWithPing($"@{name} hello"), Is.True,
                "A staff ping opening a message was taken for the emote prefix.");
            Assert.That(pings.OpensWithPing("@waves hello"), Is.False, "An emote was taken for a ping.");
            Assert.That(chat.SplitInputContents($"@{name} hello").chatChannel, Is.Not.EqualTo(ChatSelectChannel.Emotes));
        });

        await server.WaitPost(() => entMan.DeleteEntity(body));
        await pair.CleanReturnAsync();
    }

    private static async Task<ChatMessage> WaitForMessage(TestPair pair, ChatUIController chat, string text)
    {
        bool Match((Robust.Shared.Timing.GameTick Tick, ChatMessage Msg) h) =>
            h.Msg.Message.Contains(text, StringComparison.OrdinalIgnoreCase);

        await WaitFor(pair, () => chat.History.Any(Match), $"\"{text}\"");
        return chat.History.Last(Match).Msg;
    }

    private static async Task WaitFor(TestPair pair, Func<bool> condition, string what)
    {
        for (var i = 0; i < MaxWaitTicks; i++)
        {
            if (condition())
                return;

            await pair.RunTicksSync(1);
        }

        Assert.That(condition(), Is.True, $"Timed out waiting for {what}.");
    }
}
