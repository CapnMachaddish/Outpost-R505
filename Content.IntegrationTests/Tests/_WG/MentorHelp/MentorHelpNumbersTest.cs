#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.MentorHelp;
using Content.IntegrationTests.Tests._WG.CombatConsole;
using Content.Server._WG.MentorHelp;
using Content.Server.Administration.Managers;
using Content.Shared._WG.MentorHelp;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Localization;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._WG.MentorHelp;

/// <summary>The asker sees who answers as Mentor 1, Mentor 2 and so on, and Staff as Staff only when they chose it.</summary>
[TestFixture]
[TestOf(typeof(WGMentorHelpSystem))]
public sealed class MentorHelpNumbersTest
{
    [Test]
    public async Task RepliesAreNumberedAndStaffMayShowIt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true, InLobby = true });
        var server = pair.Server;
        var client = pair.Client;
        var help = server.System<WGMentorHelpSystem>();
        var admins = server.ResolveDependency<IAdminManager>();
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var ui = client.ResolveDependency<IUserInterfaceManager>();
        var loc = client.ResolveDependency<ILocalizationManager>();

        var staff = server.ResolveDependency<IPlayerManager>().Sessions.Single();
        var (first, second) = await MentorHelpTicketTest.TwoMentors(pair);
        var asker = await MentorHelpTicketTest.FreshDummy(pair, "asker");
        await client.WaitPost(() => client.CfgMan.SetCVar(MentorHelpCVars.ShowStaff, false));
        await pair.RunTicksSync(10);

        MentorTicket ticket = null!;
        await server.WaitAssertion(() =>
        {
            cfg.SetCVar(MentorHelpCVars.TicketCooldown, 0);
            Assert.That(help.IsStaff(staff), "The test client isn't staff.");
            Assert.That(help.Open(asker, "How do I dock?", null, false), Is.EqualTo(MentorHelpOpenResult.Opened));
            ticket = help.GetOpenTicket(asker.UserId)!;

            // A note for responders takes no number, and a second reply keeps the first one's.
            Assert.That(help.Claim(first, ticket.Id));
            Assert.That(help.TakeOver(second, ticket.Id, "I know this one."));
            Assert.That(help.PostAsResponder(first, ticket.Id, "Slowly."));
            Assert.That(help.PostAsResponder(second, ticket.Id, "Line up the ports."));
            Assert.That(help.PostAsResponder(first, ticket.Id, "Then press Dock."));
            Assert.That(help.PostAsResponder(staff, ticket.Id, "That's right."));
        });

        var expected = new List<(string, MentorSenderRole)>
        {
            ("Mentor 1", MentorSenderRole.Mentor),
            ("Mentor 2", MentorSenderRole.Mentor),
            ("Mentor 1", MentorSenderRole.Mentor),
            ("Mentor 3", MentorSenderRole.Mentor),
        };
        await Check("Staff who didn't choose to show it are told apart.");

        // Staff tick the box in their settings; what they already sent stays as it was.
        await client.WaitPost(() => ui.GetUIController<MentorHelpUIController>().Open());
        await pair.RunTicksSync(10);
        MentorHelpWindow window = null!;
        await client.WaitPost(() =>
        {
            window = Find<MentorHelpWindow>(ui.WindowRoot).Single();
            var tabs = Find<TabContainer>(window).First();
            tabs.CurrentTab = Enumerable.Range(0, tabs.ChildCount)
                .First(i => TabContainer.GetTabTitle(tabs.GetChild(i)) == loc.GetString("wg-mhelp-settings-tab"));
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            var box = Find<CheckBox>(window).SingleOrDefault(c => c.VisibleInTree && c.Text == loc.GetString("wg-mhelp-show-staff-option"));
            Assert.That(box, Is.Not.Null, "Staff have no box for it in Settings.");
            WGButtonTestInput.Click(box!);
            Assert.That(client.CfgMan.GetCVar(MentorHelpCVars.ShowStaff), "The box didn't set it.");
        });
        await pair.RunTicksSync(10);
        await Post(staff, "Mind the speed.", "Staff 3", MentorSenderRole.Staff);

        // Never in stealth, and never for a Mentor.
        await server.WaitPost(() => admins.Stealth(staff));
        await Post(staff, "And the angle.", "Mentor 3", MentorSenderRole.Mentor);
        await server.WaitPost(() => admins.UnStealth(staff));
        await Post(second, "Good luck.", "Mentor 2", MentorSenderRole.Mentor);

        // Someone without the flag has no box.
        await server.WaitPost(() => admins.DeAdmin(staff));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => Assert.That(Find<CheckBox>(ui.WindowRoot)
            .Any(c => c.Visible && c.Text == loc.GetString("wg-mhelp-show-staff-option")), Is.False, "A player who isn't staff has the box."));

        await client.WaitPost(() => client.CfgMan.SetCVar(MentorHelpCVars.ShowStaff, MentorHelpCVars.ShowStaff.DefaultValue));
        await server.WaitPost(() =>
        {
            help.End(asker);
            admins.ReAdmin(staff);
            cfg.SetCVar(MentorHelpCVars.TicketCooldown, MentorHelpCVars.TicketCooldown.DefaultValue);
        });
        await MentorHelpTicketTest.RestoreLoginLocal(pair);
        await pair.CleanReturnAsync();
        return;

        async Task Post(ICommonSession responder, string text, string name, MentorSenderRole role)
        {
            await server.WaitAssertion(() => Assert.That(help.PostAsResponder(responder, ticket.Id, text)));
            expected.Add((name, role));
            await Check($"After \"{text}\".");
        }

        // The asker's window and, for an asker who answers questions too, their queue name the replies alike.
        async Task Check(string message)
        {
            await server.WaitAssertion(() => Assert.Multiple(() =>
            {
                Assert.That(Replies(help.PlayerView(ticket).Lines), Is.EqualTo(expected), message);
                Assert.That(Replies(help.ResponderView(ticket, asker).Lines), Is.EqualTo(expected), message);
            }));
        }
    }

    private static List<(string, MentorSenderRole)> Replies(List<MentorHelpLine> lines)
    {
        return lines.Where(l => !l.Own).Select(l => (l.Sender, l.Role)).ToList();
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
