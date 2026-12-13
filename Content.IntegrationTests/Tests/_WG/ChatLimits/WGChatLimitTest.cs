#nullable enable
using System.Linq;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Tests._WG.Genitals;
using Content.Server.Administration.Managers;
using Content.Server.Chat.Managers;
using Content.Server.Chat.Systems;
using Content.Shared._WG.ChatLimits;
using Content.Shared.Chat;
using Robust.Client.UserInterface;

namespace Content.IntegrationTests.Tests._WG.ChatLimits;

/// <summary>In-character channels and LOOC take long messages; OOC keeps its own limit; size counts toward the rate limit.</summary>
[TestFixture]
[TestOf(typeof(WGChatLimits))]
public sealed class WGChatLimitTest
{
    [Test]
    public void LongChannels()
    {
        Assert.Multiple(() =>
        {
            foreach (var channel in new[] { ChatSelectChannel.Local, ChatSelectChannel.Whisper, ChatSelectChannel.Emotes,
                         ChatSelectChannel.Radio, ChatSelectChannel.LOOC, ChatSelectChannel.Subtle, ChatSelectChannel.CollectiveMind })
            {
                Assert.That(WGChatLimits.IsLong(channel), Is.True, $"{channel} should take long messages.");
            }

            foreach (var channel in new[] { ChatSelectChannel.OOC, ChatSelectChannel.Dead, ChatSelectChannel.Admin })
            {
                Assert.That(WGChatLimits.IsLong(channel), Is.False, $"{channel} should keep the OOC limit.");
            }
        });
    }

    [Test]
    public async Task LimitsPerChannelAndBySize()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var chat = server.System<ChatSystem>();
        var chatManager = server.ResolveDependency<IChatManager>();
        var icMax = server.CfgMan.GetCVar(WGChatLimitCVars.IcMaxMessageLength);
        var budget = server.CfgMan.GetCVar(WGChatLimitCVars.RateLimitChars);
        Assert.That(icMax, Is.EqualTo(5000), "The in-character limit should default to 5000.");

        // Room for the long messages below; the size budget is tested on its own at the end.
        await server.WaitPost(() => server.CfgMan.SetCVar(WGChatLimitCVars.RateLimitChars, 0));

        // Only the test's own messages, runs of one letter: a server notice on the same channel isn't counted.
        int Count(ChatChannel channel) => pair.Client.ResolveDependency<IUserInterfaceManager>()
            .GetUIController<ChatUIController>().History.Count(h => h.Msg.Channel == channel
                && (h.Msg.Message.Contains("aaaaaaaaaa") || h.Msg.Message.Contains("bbbbbbbbbb")));

        async Task<int> SendAndCount(ChatChannel channel, Action send)
        {
            var before = 0;
            await pair.Client.WaitPost(() => before = Count(channel));
            await server.WaitPost(send);
            await pair.RunTicksSync(15);
            var after = 0;
            await pair.Client.WaitPost(() => after = Count(channel));
            return after - before;
        }

        var atLimit = new string('a', icMax - 1);
        var overLimit = new string('a', icMax + 1);
        var overOoc = new string('a', server.CfgMan.GetCVar(Content.Shared.CCVar.CCVars.ChatMaxMessageLength) + 1);

        Assert.That(await SendAndCount(ChatChannel.Local,
            () => chat.TrySendInGameICMessage(player.Body, atLimit, InGameICChatType.Speak, ChatTransmitRange.Normal, player: player.Session)),
            Is.EqualTo(1), "Speech just under the in-character limit should go through.");
        Assert.That(await SendAndCount(ChatChannel.Local,
            () => chat.TrySendInGameICMessage(player.Body, overLimit, InGameICChatType.Speak, ChatTransmitRange.Normal, player: player.Session)),
            Is.EqualTo(0), "Speech over the in-character limit should be refused.");
        Assert.That(await SendAndCount(ChatChannel.LOOC,
            () => chat.TrySendInGameOOCMessage(player.Body, atLimit, InGameOOCChatType.Looc, false, player: player.Session)),
            Is.EqualTo(1), "LOOC takes the in-character limit.");
        Assert.That(await SendAndCount(ChatChannel.OOC,
            () => chatManager.TrySendOOCMessage(player.Session, overOoc, OOCChatType.OOC)),
            Is.EqualTo(0), "OOC over its own limit should be refused.");

        // Two messages that together pass the size budget: the second is held back. The test player is promoted as
        // the local host, and admins aren't limited, so they step down for this part.
        var admins = server.ResolveDependency<IAdminManager>();
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(WGChatLimitCVars.RateLimitChars, 6000);
            if (admins.IsAdmin(player.Session))
                admins.DeAdmin(player.Session);
        });
        var half = new string('b', 4000);
        Assert.That(await SendAndCount(ChatChannel.Local,
            () =>
            {
                chat.TrySendInGameICMessage(player.Body, half, InGameICChatType.Speak, ChatTransmitRange.Normal, player: player.Session);
                chat.TrySendInGameICMessage(player.Body, half, InGameICChatType.Speak, ChatTransmitRange.Normal, player: player.Session);
            }),
            Is.EqualTo(1), "The size budget should hold back the second long message.");

        await server.WaitPost(() => server.CfgMan.SetCVar(WGChatLimitCVars.RateLimitChars, budget));
        await pair.CleanReturnAsync();
    }
}
