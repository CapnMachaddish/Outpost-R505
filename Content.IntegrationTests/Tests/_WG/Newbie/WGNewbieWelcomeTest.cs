#nullable enable
using System.Linq;
using System.Threading.Tasks;
using Content.Client._WG.Newbie;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._WG.Newbie;
using NUnit.Framework;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Newbie;

/// <summary>
/// A new player gets the welcome popup once per join, then the crew popup if it's their first hour, and can turn the
/// welcome off for good.
/// </summary>
[TestFixture]
[TestOf(typeof(Content.Server._WG.Newbie.WGNewbieWelcomeSystem))]
public sealed class WGNewbieWelcomeTest : GameTest
{
    private async Task<(int Welcome, int Crew)> OpenWindows()
    {
        var result = (0, 0);
        await Client.WaitPost(() =>
        {
            var root = Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.ToList();
            result = (root.OfType<WGNewbieWelcomeWindow>().Count(), root.OfType<WGNewbieCrewWindow>().Count());
        });
        return result;
    }

    /// <summary>
    /// Ticks until a welcome window is open or about ten seconds of game time and three of real time pass. The greeting waits for the player's
    /// playtime, which loads from the database in its own time on a busy runner.
    /// </summary>
    private async Task<(int Welcome, int Crew)> WaitForWelcome()
    {
        var open = await OpenWindows();
        for (var i = 0; i < 60 && open.Welcome == 0; i++)
        {
            await RunTicksSync(5);
            await Task.Delay(50);
            open = await OpenWindows();
        }

        return open;
    }

    private async Task CloseAll()
    {
        await Client.WaitPost(() =>
        {
            var root = Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.ToList();
            foreach (var window in root.OfType<BaseWindow>())
            {
                if (window is WGNewbieWelcomeWindow or WGNewbieCrewWindow)
                    window.Close();
            }
        });
        await RunTicksSync(2);
    }

    /// <summary>Plays the server's event into the client, as a later join would.</summary>
    private async Task Rejoin(bool fresh)
    {
        await Client.WaitPost(() =>
            CEntMan.EventBus.RaiseEvent(EventSource.Network, new WGNewbieWelcomeEvent(fresh)));
        await RunTicksSync(2);
    }

    /// <summary>A round restart closes every window in one loop: the crew advice must not open during it.</summary>
    [Test]
    public async Task WelcomeClosesWithTheRound()
    {
        await OverrideCVar(Side.Client, WGNewbieCVars.ShowWelcome, true);
        await CloseAll();
        // The engine closes the oldest window of each type, and a pooled client may have made some before.
        await Client.WaitPost(() => Client.ResolveDependency<IUserInterfaceManager>().ClearWindows());
        await RunTicksSync(2);
        await Rejoin(true);
        Assert.That(await OpenWindows(), Is.EqualTo((1, 0)), "Precondition: the welcome is open.");

        await Client.WaitAssertion(() =>
            Assert.DoesNotThrow(() => Client.ResolveDependency<IUserInterfaceManager>().ClearWindows()));
        Assert.That(await OpenWindows(), Is.EqualTo((0, 0)), "The welcome stayed open, or something opened in its place.");
        await RunTicksSync(2);
        Assert.That(await OpenWindows(), Is.EqualTo((0, 1)), "The crew advice was lost.");
        await CloseAll();
    }

    [Test]
    public async Task WelcomeThenCrewTest()
    {
        Assert.That(ServerSession, Is.Not.Null, "This test needs a connected pair.");
        await OverrideCVar(Side.Client, WGNewbieCVars.ShowWelcome, true);
        await CloseAll();

        // Far above any playtime the pooled session may have built up, so it counts as fresh, and a pooled server may
        // already have greeted this player.
        await OverrideCVar(Side.Server, WGNewbieCVars.Hours, 100000f);
        await OverrideCVar(Side.Server, WGNewbieCVars.FreshHours, 100000f);
        await Server.WaitPost(() => SEntMan.System<Content.Server._WG.Newbie.WGNewbieWelcomeSystem>().Forget(ServerSession!.UserId));

        // The pool keeps popups off; turning them on greets this fresh player once.
        await OverrideCVar(Side.Server, WGNewbieCVars.Welcome, true);
        await Server.WaitPost(() => SEntMan.System<Content.Server._WG.Newbie.WGNewbieWelcomeSystem>().GreetAll());
        await RunTicksSync(5);
        var first = await WaitForWelcome();

        await Server.WaitPost(() => SEntMan.System<Content.Server._WG.Newbie.WGNewbieWelcomeSystem>().GreetAll());
        await RunTicksSync(5);
        var again = await OpenWindows();

        // The text is parsed as markup, not shown with its tags escaped.
        string? welcomeText = null, crewText = null;
        await Client.WaitPost(() => welcomeText = Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children
            .OfType<WGNewbieWelcomeWindow>().Single().FindControl<RichTextLabel>("WelcomeLabel").GetMessage());

        // Ticking "Don't show this again" and closing the welcome brings up the crew advice and saves the choice.
        var stopped = true;
        await Client.WaitPost(() =>
        {
            var welcome = Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children
                .OfType<WGNewbieWelcomeWindow>().Single();
            welcome.FindControl<CheckBox>("DontShowAgainCheckBox").Pressed = true;
            welcome.Close();
        });
        await RunTicksSync(2);
        var afterWelcome = await OpenWindows();
        await Client.WaitPost(() => crewText = Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children
            .OfType<WGNewbieCrewWindow>().SingleOrDefault()?.FindControl<RichTextLabel>("CrewLabel").GetMessage());
        await Client.WaitPost(() => stopped = !Client.CfgMan.GetCVar(WGNewbieCVars.ShowWelcome));
        await CloseAll();

        // On a later join the welcome stays shut; only a first-hour player still gets the crew advice.
        await Rejoin(false);
        var laterVeteran = await OpenWindows();
        await Rejoin(true);
        var laterFresh = await OpenWindows();
        await CloseAll();

        Assert.Multiple(() =>
        {
            Assert.That(first, Is.EqualTo((1, 0)), "a fresh player didn't get the welcome alone first.");
            Assert.That(again, Is.EqualTo((1, 0)), "the welcome came twice in one join.");
            Assert.That(welcomeText, Does.Contain("[bold]").And.Not.Contain(@"\["), "the welcome shows its markup tags.");
            Assert.That(crewText, Does.Contain("[bold]").And.Not.Contain(@"\["), "the crew advice shows its markup tags.");
            Assert.That(afterWelcome, Is.EqualTo((0, 1)), "closing the welcome didn't bring up the crew advice.");
            Assert.That(stopped, Is.True, "\"Don't show this again\" wasn't saved.");
            Assert.That(laterVeteran, Is.EqualTo((0, 0)), "the welcome came back after being turned off.");
            Assert.That(laterFresh, Is.EqualTo((0, 1)), "turning the welcome off also hid the crew advice.");
        });
    }
}
