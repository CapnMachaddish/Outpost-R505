#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.Census;
using Content.Client._WG.Feedback;
using Content.Client._WG.Genitals.UI;
using Content.Client._WG.LoreBook;
using Content.Client._WG.Newbie;
using Content.Client._WG.Roadmap;
using Content.Client.Info;
using Content.Client.Lobby;
using Content.Client.UserInterface.Systems.Guidebook;
using Content.Client.UserInterface.Systems.Info;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Database;
using Content.Shared._WG.LoreBook;
using Content.Shared._WG.Newbie;
using Content.Shared._WG.StartupPopups;
using Content.Shared.CCVar;
using Nett;
using Robust.Client.Console;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.ContentPack;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._WG.StartupPopups;

/// <summary>With <c>wg.startup.popups</c> off, a player who joins gets no window they didn't ask for.</summary>
[TestFixture]
[TestOf(typeof(WGStartupPopups))]
public sealed class WGStartupPopupsTest : GameTest
{
    public override PoolSettings PoolSettings => new() { InLobby = true, Dirty = true };

    /// <summary>Joins as a new player from elsewhere who has never read the rules, and returns the start popups that open.</summary>
    private async Task<List<string>> Join(bool allowed)
    {
        await OverrideCVar(Side.Server, WGStartupPopups.Popups, allowed);
        await OverrideCVar(Side.Server, CCVars.RulesExemptLocal, false);
        await OverrideCVar(Side.Server, WGNewbieCVars.Welcome, true);
        await OverrideCVar(Side.Server, WGNewbieCVars.Hours, 100000f);
        await OverrideCVar(Side.Client, WGNewbieCVars.ShowWelcome, true);

        var db = Server.ResolveDependency<IServerDbManager>();
        var user = ServerSession!.UserId;
        var name = ServerSession.Name;
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var states = Client.ResolveDependency<IStateManager>();
        var decided = 0;
        Action onDecided = () => decided++;

        await Pair.Disconnect();
        await Server.WaitPost(() => db.SetLastReadRules(user, null).Wait());
        await Client.WaitPost(() =>
        {
            foreach (var window in ui.WindowRoot.Children.OfType<BaseWindow>().ToArray())
            {
                window.Close();
            }

            ui.GetUIController<InfoUIController>().RulesInformationReceived += onDecided;
        });

        // Back in under the same name, so as the same account.
        Client.SetConnectTarget(Server);
        await Client.WaitPost(() => Client.ResolveDependency<IClientNetManager>().ClientConnect(null!, 0, name));
        // The rules decision reads the database, in its own time on a busy runner.
        for (var i = 0; i < 60 && (decided == 0 || states.CurrentState is not LobbyState); i++)
        {
            await RunTicksSync(5);
            await Task.Delay(50);
        }

        // The welcome is sent once a second, to players whose playtime has loaded.
        await RunSeconds(3);

        var open = new List<string>();
        await Client.WaitPost(() =>
        {
            ui.GetUIController<InfoUIController>().RulesInformationReceived -= onDecided;
            open.AddRange(ui.WindowRoot.Children.Where(IsStartPopup).Select(control => control.GetType().Name));
            if (ui.GetUIController<GuidebookUIController>().WGWindow is { IsOpen: true } guide)
                open.Add(guide.GetType().Name);
        });

        Assert.That(states.CurrentState, Is.TypeOf<LobbyState>(), "The player didn't reach the lobby.");
        Assert.That(decided, Is.EqualTo(1), "The rules decision has to arrive either way: the roadmap waits for it.");
        Assert.That(Client.CfgMan.GetCVar(WGStartupPopups.Popups), Is.EqualTo(allowed), "The client doesn't have the server's setting.");
        Assert.That(await db.GetLastReadRules(user), Is.Null, "The rules were marked as read.");
        return open;
    }

    private static bool IsStartPopup(Control control)
    {
        return control is RulesPopup or WGNewbieWelcomeWindow or WGNewbieCrewWindow or WGLoreBookWindow or RoadmapWindow
            or CensusWindow or AdultContentNoticeWindow or FeedbackNoticeWindow;
    }

    [Test]
    public async Task NothingOpensWhenOff()
    {
        await OverrideCVar(Side.Client, WGLoreBookCVars.SeenEdition, 0);

        Assert.That(await Join(false), Is.Empty);
        Assert.That(Client.CfgMan.GetCVar(WGLoreBookCVars.SeenEdition), Is.Zero, "The lore book was marked as seen.");

        // By hand they still open.
        await Client.WaitAssertion(() =>
        {
            var ui = Client.ResolveDependency<IUserInterfaceManager>();
            var roadmap = ui.GetUIController<RoadmapUIController>();
            roadmap.ToggleRoadmap();
            Assert.That(roadmap.IsOpen);
            roadmap.ToggleRoadmap();

            var guidebook = ui.GetUIController<GuidebookUIController>();
            guidebook.ToggleGuidebook();
            Assert.That(guidebook.WGWindow is { IsOpen: true });
            guidebook.ToggleGuidebook();
        });
    }

    [Test]
    public async Task RulesOpenWhenOn()
    {
        var open = await Join(true);

        // The popup is no window, so the pair's cleanup leaves it up. Accepting it closes it.
        await Client.WaitPost(() => Client.ResolveDependency<IClientConsoleHost>().ExecuteCommand("fuckrules"));
        await RunTicksSync(5);

        Assert.That(open, Does.Contain(nameof(RulesPopup)));
        Assert.That(open, Does.Contain(nameof(WGNewbieWelcomeWindow)));
    }

    /// <summary>Tests don't load the development preset, so its file is read here.</summary>
    [TestCase("development")]
    [TestCase("debug")]
    public async Task PresetTurnsThemOff(string preset)
    {
        await Server.WaitAssertion(() =>
        {
            using var file = Server.ResolveDependency<IResourceManager>().ContentFileRead($"/ConfigPresets/Build/{preset}.toml");
            var startup = (TomlTable) ((TomlTable) Toml.ReadStream(file)["wg"])["startup"];
            Assert.That(startup["popups"].Get<bool>(), Is.False);
        });
    }
}
