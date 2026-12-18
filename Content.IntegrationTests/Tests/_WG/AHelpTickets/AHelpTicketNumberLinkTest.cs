#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.AHelpTickets;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Pair;
using Content.Server._WG.AHelpTickets;
using Content.Server.Chat.Managers;
using Content.Shared.Chat;
using Robust.Client.UserInterface;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.AHelpTickets;

/// <summary>A ticket number typed in admin chat reaches staff as a link; elsewhere it stays text.</summary>
[TestFixture]
public sealed class AHelpTicketNumberLinkTest
{
    private const int MaxWaitTicks = 120;

    /// <summary>The server's tag is the one the client reads.</summary>
    [Test]
    public void TagNamesMatch()
    {
        Assert.That(AHelpTicketNumberLinks.TagName, Is.EqualTo(WGTicketNumberLinkTag.TagName));
    }

    /// <summary>Only a whole #number links; typed markup stays escaped around it.</summary>
    [Test]
    public void LinksOnlyWholeNumbers()
    {
        var linked = AHelpTicketNumberLinks.Link(FormattedMessage.EscapeText(
            @"#5, (#31) x#7 /#8 ##9 #12a #0 #1234567890 \#4 [wgticketnum=6/] [bold]#3[/bold]"));

        Assert.Multiple(() =>
        {
            Assert.That(Links(linked), Is.EqualTo(new long[] { 5, 31, 4, 3 }));
            var text = FormattedMessage.FromMarkupPermissive(linked).ToString();
            Assert.That(text, Does.Contain("[wgticketnum=6/]"), "A typed tag should stay text.");
            Assert.That(text, Does.Contain("[bold]"), "Typed markup should stay text.");
            Assert.That(text, Does.Contain(@"\"), "A typed backslash before a number should stay.");
        });
    }

    /// <summary>An asay line from staff carries the link; the same text in OOC doesn't.</summary>
    [Test]
    public async Task AdminChatLinksAndOocDoesNot()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var chatManager = server.ResolveDependency<IChatManager>();
        var chat = pair.Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
        var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);

        // The test client is staff with every flag.
        const string asay = "look at #5 please, not x#7";
        await server.WaitPost(() => chatManager.TrySendOOCMessage(session, asay, OOCChatType.Admin));
        var adminLine = await WaitForLine(pair, chat, ChatChannel.AdminChat, asay);
        Assert.That(Links(adminLine.WrappedMessage), Is.EqualTo(new long[] { 5 }));

        const string ooc = "ticket #5 in ooc";
        await server.WaitPost(() => chatManager.TrySendOOCMessage(session, ooc, OOCChatType.OOC));
        var oocLine = await WaitForLine(pair, chat, ChatChannel.OOC, ooc);
        Assert.Multiple(() =>
        {
            Assert.That(Links(oocLine.WrappedMessage), Is.Empty);
            Assert.That(oocLine.WrappedMessage, Does.Contain("#5"));
        });

        await pair.CleanReturnAsync();
    }

    private static List<long> Links(string markup)
    {
        var links = new List<long>();
        foreach (var node in FormattedMessage.FromMarkupPermissive(markup).Nodes)
        {
            if (node.Name == AHelpTicketNumberLinks.TagName && node.Value.TryGetLong(out var number))
                links.Add(number.Value);
        }

        return links;
    }

    private static async Task<ChatMessage> WaitForLine(TestPair pair, ChatUIController chat, ChatChannel channel, string text)
    {
        for (var i = 0; i < MaxWaitTicks && !chat.History.Any(h => h.Msg.Channel == channel && h.Msg.Message == text); i++)
        {
            await pair.RunTicksSync(1);
        }

        var line = chat.History.Select(h => h.Msg).FirstOrDefault(m => m.Channel == channel && m.Message == text);
        Assert.That(line, Is.Not.Null, $"Timed out waiting for the {channel} line.");
        return line!;
    }
}
