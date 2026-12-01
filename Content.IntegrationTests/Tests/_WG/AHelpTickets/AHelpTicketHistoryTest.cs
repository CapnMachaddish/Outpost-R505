#nullable enable
using System.Linq;
using System.Text.RegularExpressions;
using Content.Client._WG.AHelpTickets;
using Content.Client.UserInterface.Systems.Bwoink;
using Content.Client.UserInterface.Systems.EscapeMenu;
using Content.IntegrationTests.Pair;
using Content.Server._WG.AHelpTickets;
using Content.Server.Administration.Managers;
using Robust.Client.UserInterface;
using Robust.Server.Player;
using Robust.Shared.Network;
using ClientBwoinkSystem = Content.Client.Administration.Systems.BwoinkSystem;

namespace Content.IntegrationTests.Tests._WG.AHelpTickets;

/// <summary>The staff panel keeps the round's ahelp lines through a rebuild or readmin, and staff can link settings.</summary>
[TestFixture]
public sealed class AHelpTicketHistoryTest
{
    private const int MaxWaitTicks = 200;

    /// <summary>A staff panel built after the round's lines were sent asks for them, and shows each once.</summary>
    [Test]
    public async Task RebuiltPanelGetsTheHistoryOnce()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var client = pair.Client;
        var clientBwoink = client.System<ClientBwoinkSystem>();
        var controller = client.ResolveDependency<IUserInterfaceManager>().GetUIController<AHelpUIController>();
        var player = new NetUserId(Guid.NewGuid());
        const string text = "history survives a rebuild";

        await client.WaitPost(() => clientBwoink.Send(player, text, false, false));
        await WaitFor(pair, () => Count(controller, player, text) == 1, "the line in the panel");

        await client.WaitPost(() =>
        {
            controller.UIHelper?.Dispose();
            controller.UIHelper = null;
            controller.EnsureUIHelper();
        });
        await WaitFor(pair, () => Count(controller, player, text) >= 1, "the rebuilt panel to get the line back");

        // A second copy, such as the push on connect beside the panel's own request, would land by now.
        await pair.RunTicksSync(20);
        Assert.That(Count(controller, player, text), Is.EqualTo(1), "Each line should show once.");

        await client.WaitPost(() => controller.UIHelper?.Close());
        await pair.CleanReturnAsync();
    }

    /// <summary>Opening ahelp while deadminned swaps in the player window; after a readmin the staff panel has the round again.</summary>
    [Test]
    public async Task ReadminBringsTheHistoryBack()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var client = pair.Client;
        var server = pair.Server;
        var admins = server.ResolveDependency<IAdminManager>();
        var session = server.ResolveDependency<IPlayerManager>().Sessions.Single();
        var clientBwoink = client.System<ClientBwoinkSystem>();
        var controller = client.ResolveDependency<IUserInterfaceManager>().GetUIController<AHelpUIController>();
        var player = new NetUserId(Guid.NewGuid());
        const string text = "history survives a readmin";

        await client.WaitPost(() => clientBwoink.Send(player, text, false, false));
        await WaitFor(pair, () => Count(controller, player, text) == 1, "the line in the panel");

        await server.WaitPost(() => admins.DeAdmin(session));
        await pair.RunTicksSync(10);
        await client.WaitPost(() => controller.EnsureUIHelper());
        Assert.That(controller.UIHelper, Is.InstanceOf<WGPlayerAHelpUIHandler>(), "A deadminned client gets the player window.");

        await server.WaitPost(() => admins.ReAdmin(session));
        await pair.RunTicksSync(10);
        await client.WaitPost(() => controller.EnsureUIHelper());
        await WaitFor(pair, () => Count(controller, player, text) == 1, "the line back in the staff panel after the readmin");

        await client.WaitPost(() => controller.UIHelper?.Close());
        await pair.CleanReturnAsync();
    }

    /// <summary>Every setting the picker offers has a unique key the server will post.</summary>
    [Test]
    public async Task EverySettingIsLinkable()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var options = client.ResolveDependency<IUserInterfaceManager>().GetUIController<OptionsUIController>();

        await client.WaitPost(() =>
        {
            var settings = options.WgSettings();
            Assert.Multiple(() =>
            {
                Assert.That(settings, Is.Not.Empty);
                Assert.That(settings.Select(s => s.Key), Is.Unique, "Two settings share a key, so a link can't tell them apart.");
                Assert.That(settings.Where(s => !AHelpTicketSystem.IsSettingKey(s.Key)).Select(s => s.Key), Is.Empty,
                    "These settings have keys the server refuses to post.");
                Assert.That(options.WgFindSetting("WolfgateTabs.ChatTab.FlashAHelpCheckBox"), Is.Not.Null,
                    "The ahelp flash setting should be linkable.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A shared setting lands in the ticket's chat; a key that could break markup doesn't.</summary>
    [Test]
    public async Task SharedSettingIsPosted()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var client = pair.Client;
        var clientBwoink = client.System<ClientBwoinkSystem>();
        var clientTickets = client.System<AHelpTicketClientSystem>();
        var controller = client.ResolveDependency<IUserInterfaceManager>().GetUIController<AHelpUIController>();
        var player = new NetUserId(Guid.NewGuid());
        const string shared = "shared a setting";

        await client.WaitPost(() => clientBwoink.Send(player, "opening line", false, false));
        await WaitFor(pair, () => Count(controller, player, "opening line") == 1, "the panel for the player");

        await client.WaitPost(() => clientTickets.ShareSetting(player, "WolfgateTabs.ChatTab\"]bad"));
        await pair.RunTicksSync(20);
        Assert.That(Count(controller, player, shared), Is.Zero, "A key that could break markup should be refused.");

        await client.WaitPost(() => clientTickets.ShareSetting(player, "WolfgateTabs.ChatTab.FlashAHelpCheckBox"));
        await WaitFor(pair, () => Count(controller, player, shared) == 1, "the shared setting in the chat");

        await client.WaitPost(() => controller.UIHelper?.Close());
        await pair.CleanReturnAsync();
    }

    /// <summary>How many lines of the player's chat in the staff panel contain the text.</summary>
    private static int Count(AHelpUIController controller, NetUserId player, string text)
    {
        if (controller.UIHelper is not WGTicketAHelpUIHandler handler || !handler.TryGetChannel(player, out var panel))
            return 0;

        return Regex.Matches(panel.Transcript(), Regex.Escape(text)).Count;
    }

    private static async Task WaitFor(TestPair pair, Func<bool> condition, string what)
    {
        for (var i = 0; i < MaxWaitTicks && !condition(); i++)
        {
            await pair.RunTicksSync(1);
        }

        Assert.That(condition(), $"Timed out waiting for {what}.");
    }
}
