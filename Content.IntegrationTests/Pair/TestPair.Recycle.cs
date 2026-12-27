#nullable enable
using System.IO;
using System.Linq;
using Content.Client.UserInterface.Systems.Chat; // WOLFGATE: the chat history is cleared on return
using Content.Client.Lobby; // WOLFGATE: the lobby screen reset on return
using Content.Client.Lobby.UI; // WOLFGATE: the lobby screen reset on return
using Content.Server.GameTicking;
using Content.Server.GameTicking.Presets; // WOLFGATE: the preset reset on recycle
using Content.Server.Preferences.Managers;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Preferences;
using Robust.Client.State; // WOLFGATE: the lobby screen reset on return
using Robust.Client.UserInterface; // WOLFGATE: pooled client windows are closed on return
using Robust.Client.UserInterface.CustomControls; // WOLFGATE: pooled client windows are closed on return
using Robust.Shared.Player;

namespace Content.IntegrationTests.Pair;

// This partial class contains logic related to recycling & disposing test pairs.
public sealed partial class TestPair
{
    protected override async Task Cleanup()
    {
        await base.Cleanup();
        await ResetModifiedPreferences();
        await CloseClientWindows(); // WOLFGATE: a window left open covers the next test's UI
        await ClearClientChat(); // WOLFGATE: a full history drops its oldest lines in the middle of a later test
        await ResetLobbyScreen(); // WOLFGATE: a lobby left on character setup hides its main view from the next test
    }

    // WOLFGATE START: the pooled client keeps its lobby screen across tests, and character setup hides the lobby's own panels
    private async Task ResetLobbyScreen()
    {
        await Client.WaitPost(() =>
        {
            if (Client.ResolveDependency<IStateManager>().CurrentState is LobbyState { Lobby: { } lobby })
                lobby.SwitchState(LobbyGui.LobbyGuiState.Default);
        });
    }
    // WOLFGATE END

    // WOLFGATE START: the pooled client keeps its windows across tests, and one left open intercepts the next test's clicks
    private async Task CloseClientWindows()
    {
        // Let deleted entities reach the client first; their interfaces close their own windows, and closing one by
        // hand while its entity is going reopens the interface on a dead entity.
        await RunTicksSync(5);
        await Client.WaitPost(() =>
        {
            var root = Client.ResolveDependency<IUserInterfaceManager>().WindowRoot;
            foreach (var window in root.Children.OfType<BaseWindow>().ToArray())
            {
                window.Close();
            }
        });
    }
    // WOLFGATE END

    // WOLFGATE START: many tests count chat lines from where the history stood, which only holds while none are trimmed
    private async Task ClearClientChat()
    {
        await Client.WaitPost(() =>
        {
            var chat = Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
            chat.History.Clear();
            chat.Repopulate();
        });
    }
    // WOLFGATE END

    private async Task ResetModifiedPreferences()
    {
        var prefMan = Server.ResolveDependency<IServerPreferencesManager>();
        foreach (var user in _modifiedProfiles)
        {
            await Server.WaitPost(() => prefMan.SetProfile(user, 0, new HumanoidCharacterProfile()).Wait());
        }

        _modifiedProfiles.Clear();
    }

    protected override async Task Recycle(PairSettings next, TextWriter testOut)
    {
        // Move to pre-round lobby. Required to toggle dummy ticker on and off
        var gameTicker = Server.System<GameTicker>();
        if (gameTicker.RunLevel != GameRunLevel.PreRoundLobby)
        {
            await testOut.WriteLineAsync($"Recycling: {Watch.Elapsed.TotalMilliseconds} ms: Restarting round.");
            Server.CfgMan.SetCVar(CCVars.GameDummyTicker, false);
            Assert.That(gameTicker.DummyTicker, Is.False);
            Server.CfgMan.SetCVar(CCVars.GameLobbyEnabled, true);
            await Server.WaitPost(() => gameTicker.RestartRound());
            await RunTicksSync(1);
        }

        // WOLFGATE START: the ticker keeps its preset across tests, and one left set starts the next test's round with its rules
        // A dummy ticker ignores the call, and it cannot have taken a preset since the last recycle either.
        if (!gameTicker.DummyTicker)
            await Server.WaitPost(() => gameTicker.SetGamePreset((GamePresetPrototype?) null));
        // WOLFGATE END

        //Apply Cvars
        await testOut.WriteLineAsync($"Recycling: {Watch.Elapsed.TotalMilliseconds} ms: Setting CVar ");
        await ApplySettings(next);
        await RunTicksSync(1);

        // Restart server.
        await testOut.WriteLineAsync($"Recycling: {Watch.Elapsed.TotalMilliseconds} ms: Restarting server again");
        await Server.WaitPost(() => Server.EntMan.FlushEntities());
        await Server.WaitPost(() => gameTicker.RestartRound());
        await RunTicksSync(1);
    }

    public override void ValidateSettings(PairSettings s)
    {
        base.ValidateSettings(s);
        var settings = (PoolSettings) s;

        var cfg = Server.CfgMan;
        Assert.That(cfg.GetCVar(CCVars.AdminLogsEnabled), Is.EqualTo(settings.AdminLogsEnabled));
        Assert.That(cfg.GetCVar(CCVars.GameLobbyEnabled), Is.EqualTo(settings.InLobby));
        Assert.That(cfg.GetCVar(CCVars.GameDummyTicker), Is.EqualTo(settings.DummyTicker));

        var ticker = Server.System<GameTicker>();
        Assert.That(ticker.DummyTicker, Is.EqualTo(settings.DummyTicker));

        var expectPreRound = settings.InLobby | settings.DummyTicker;
        var expectedLevel = expectPreRound ? GameRunLevel.PreRoundLobby : GameRunLevel.InRound;
        Assert.That(ticker.RunLevel, Is.EqualTo(expectedLevel));

        if (ticker.DummyTicker || !settings.Connected)
            return;

        var sPlayer = Server.ResolveDependency<ISharedPlayerManager>();
        var session = sPlayer.Sessions.Single();
        var status = ticker.PlayerGameStatuses[session.UserId];
        var expected = settings.InLobby
            ? PlayerGameStatus.NotReadyToPlay
            : PlayerGameStatus.JoinedGame;

        Assert.That(status, Is.EqualTo(expected));

        if (settings.InLobby)
        {
            Assert.That(session.AttachedEntity, Is.Null);
            return;
        }

        Assert.That(session.AttachedEntity, Is.Not.Null);
        Assert.That(Server.EntMan.EntityExists(session.AttachedEntity));
        Assert.That(Server.EntMan.HasComponent<MindContainerComponent>(session.AttachedEntity));
        var mindCont = Server.EntMan.GetComponent<MindContainerComponent>(session.AttachedEntity!.Value);
        Assert.That(mindCont.Mind, Is.Not.Null);
        Assert.That(Server.EntMan.TryGetComponent(mindCont.Mind, out MindComponent? mind));
        Assert.That(mind!.VisitingEntity, Is.Null);
        Assert.That(mind.OwnedEntity, Is.EqualTo(session.AttachedEntity!.Value));
        Assert.That(mind.UserId, Is.EqualTo(session.UserId));
    }
}
