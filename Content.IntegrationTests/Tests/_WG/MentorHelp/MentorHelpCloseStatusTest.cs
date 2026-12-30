#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.MentorHelp;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.CombatConsole;
using Content.Server._WG.MentorHelp;
using Content.Server.Administration.Managers;
using Content.Shared._WG.MentorHelp;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Localization;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._WG.MentorHelp;

/// <summary>
/// The window's X never ends a question, and a question that closed on its own keeps saying why each time the asker
/// opens the window, so the X isn't taken for the cause.
/// </summary>
[TestFixture]
[TestOf(typeof(MentorHelpWindow))]
public sealed class MentorHelpCloseStatusTest
{
    [Test]
    public async Task ClosedQuestionSaysWhy()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true, InLobby = true });
        var server = pair.Server;
        var help = server.System<WGMentorHelpSystem>();
        var admins = server.ResolveDependency<IAdminManager>();
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var loc = pair.Client.ResolveDependency<ILocalizationManager>();

        var player = server.ResolveDependency<IPlayerManager>().Sessions.Single();
        var (mentor, _) = await MentorHelpTicketTest.TwoMentors(pair);
        await server.WaitPost(() =>
        {
            cfg.SetCVar(MentorHelpCVars.TicketCooldown, 0);
            // The test client connects locally and is made host; the asker is a plain player.
            admins.DeAdmin(player);
        });
        await pair.RunTicksSync(10);

        // The X leaves a question open, before and after a Mentor answers it.
        await OpenWindow(pair);
        var ticket = await Ask(pair, help, player, "How do augments work?");
        await PressX(pair);
        Assert.That(ticket.Closed, Is.False, "The X closed a waiting question.");

        await server.WaitAssertion(() =>
        {
            Assert.That(help.Claim(mentor, ticket.Id));
            Assert.That(help.PostAsResponder(mentor, ticket.Id, "A surgeon fits them."));
        });
        await OpenWindow(pair);
        await PressX(pair);
        Assert.That(ticket.Closed, Is.False, "The X closed an answered question.");
        await server.WaitAssertion(() => Assert.That(help.End(player)));

        // Nobody claims it in time while the window is shut: it goes to Staff.
        ticket = await Ask(pair, help, player, "Nobody home?");
        await server.WaitPost(() => cfg.SetCVar(MentorHelpCVars.FallbackMinutes, 0.01f));
        await MentorHelpTicketTest.WaitFor(pair, () => ticket.Closed, "The question never fell back.");
        await server.WaitPost(() => cfg.SetCVar(MentorHelpCVars.FallbackMinutes, MentorHelpCVars.FallbackMinutes.DefaultValue));
        Assert.That(ticket.CloseReason, Is.EqualTo(MentorCloseReason.Fallback));
        var fallback = await LastingTexts(pair);

        // A Mentor passes it to Staff.
        ticket = await Ask(pair, help, player, "Is this a bug?");
        await server.WaitAssertion(() =>
        {
            Assert.That(help.Claim(mentor, ticket.Id));
            Assert.That(help.Escalate(mentor, ticket.Id));
        });
        var escalated = await LastingTexts(pair);

        // Claimed, then nothing more is written.
        ticket = await Ask(pair, help, player, "Still there?");
        await server.WaitPost(() =>
        {
            Assert.That(help.Claim(mentor, ticket.Id));
            cfg.SetCVar(MentorHelpCVars.IdleCloseMinutes, 0.01f);
        });
        await MentorHelpTicketTest.WaitFor(pair, () => ticket.Closed, "The question never closed for idling.");
        await server.WaitPost(() => cfg.SetCVar(MentorHelpCVars.IdleCloseMinutes, MentorHelpCVars.IdleCloseMinutes.DefaultValue));
        Assert.That(ticket.CloseReason, Is.EqualTo(MentorCloseReason.Idle));
        var idle = await LastingTexts(pair);

        await PressX(pair);
        await server.WaitPost(() =>
        {
            cfg.SetCVar(MentorHelpCVars.TicketCooldown, MentorHelpCVars.TicketCooldown.DefaultValue);
            admins.ReAdmin(player);
        });
        await MentorHelpTicketTest.RestoreLoginLocal(pair);
        await pair.CleanReturnAsync();

        Assert.Multiple(() =>
        {
            Assert.That(fallback, Has.Some.Contains("Staff").And.Some.Contains("Admin Help"), "A question no Mentor took doesn't say where it went.");
            Assert.That(escalated, Has.Some.EqualTo(loc.GetString("wg-mhelp-escalated-player")), "A question passed to Staff doesn't say so.");
            Assert.That(idle, Has.Some.EqualTo(loc.GetString("wg-mhelp-idle-closed")), "An idle question doesn't say why it closed.");
        });
    }

    private static async Task<MentorTicket> Ask(TestPair pair, WGMentorHelpSystem help, ICommonSession player, string text)
    {
        MentorTicket ticket = null!;
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(help.Open(player, text, null, false), Is.EqualTo(MentorHelpOpenResult.Opened));
            ticket = help.GetOpenTicket(player.UserId)!;
        });
        await pair.RunTicksSync(10);
        return ticket;
    }

    /// <summary>
    /// The wrapped texts in the window on its second opening, when the one-time notice about the close is gone.
    /// </summary>
    private static async Task<List<string>> LastingTexts(TestPair pair)
    {
        await pair.RunTicksSync(10);
        await OpenWindow(pair);
        await PressX(pair);
        await OpenWindow(pair);

        var texts = new List<string>();
        await pair.Client.WaitPost(() => texts = Find<RichTextLabel>(Window(pair))
            .Where(l => l.VisibleInTree)
            .Select(l => l.GetMessage() ?? string.Empty)
            .ToList());
        await PressX(pair);
        return texts;
    }

    private static async Task OpenWindow(TestPair pair)
    {
        await pair.Client.WaitPost(() => UiManager(pair).GetUIController<MentorHelpUIController>().Open());
        await pair.RunTicksSync(10);
    }

    /// <summary>Presses the window's own X, if the window is open.</summary>
    private static async Task PressX(TestPair pair)
    {
        await pair.Client.WaitPost(() =>
        {
            if (Find<MentorHelpWindow>(UiManager(pair).WindowRoot).SingleOrDefault() is not { } window)
                return;

            WGButtonTestInput.Click(Find<TextureButton>(window)
                .Single(b => b.HasStyleClass(DefaultWindow.StyleClassWindowCloseButton)));
            Assert.That(window.IsOpen, Is.False, "The X didn't close the window.");
        });
        await pair.RunTicksSync(10);
    }

    private static MentorHelpWindow Window(TestPair pair)
    {
        return Find<MentorHelpWindow>(UiManager(pair).WindowRoot).Single();
    }

    private static IUserInterfaceManager UiManager(TestPair pair)
    {
        return pair.Client.ResolveDependency<IUserInterfaceManager>();
    }

    private static IEnumerable<T> Find<T>(Control root) where T : Control
    {
        foreach (var child in root.Children)
        {
            if (child is T match)
                yield return match;

            foreach (var inner in Find<T>(child))
            {
                yield return inner;
            }
        }
    }
}
