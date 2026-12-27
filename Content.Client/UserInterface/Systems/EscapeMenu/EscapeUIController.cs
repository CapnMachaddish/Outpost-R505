using Content.Client.Gameplay;
using Content.Client._WG.Feedback; // WOLFGATE(Feedback)
using Content.Client._WG.Census; // WOLFGATE(Census)
using Content.Client._WG.RoundSetup; // WOLFGATE(RoundSetup)
using Content.Client._WG.MappingMode; // WOLFGATE(MappingMode)
using Content.Client.Lobby; // WOLFGATE(InRoundCreator)
using Content.Client._WG.Roadmap; // WOLFGATE(Roadmap)
using Content.Client._WG.SectorControl; // WOLFGATE(SectorControl)
using Content.Client._WG.LoreBook; // WOLFGATE(LoreBook)
using Content.Client._WG.Mentors; // WOLFGATE(Mentors)
using Content.Client._WG.Unstuck; // WOLFGATE(Unstuck)
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Systems.Guidebook;
using Content.Client.UserInterface.Systems.Info;
using Content.Shared.CCVar;
using JetBrains.Annotations;
using Robust.Client.Console;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;
using Robust.Shared.Configuration;
using Robust.Shared.Input;
using Robust.Shared.Input.Binding;
using Robust.Shared.Utility;
using static Robust.Client.UserInterface.Controls.BaseButton;

namespace Content.Client.UserInterface.Systems.EscapeMenu;

[UsedImplicitly]
public sealed partial class EscapeUIController : UIController, IOnStateEntered<GameplayState>, IOnStateExited<GameplayState>
{
    // [Dependency] private IClientConsoleHost _console = default!;
    [Dependency] private Content.Client._WG.JoinSteps.LeaveManager _leave = default!; // WOLFGATE(JoinSteps): was the console, for its two commands
    [Dependency] private IUriOpener _uri = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private ChangelogUIController _changelog = default!;
    [Dependency] private InfoUIController _info = default!;
    [Dependency] private OptionsUIController _options = default!;
    [Dependency] private GuidebookUIController _guidebook = default!;

    private Options.UI.EscapeMenu? _escapeWindow;

    private MenuButton? EscapeButton => UIManager.GetActiveUIWidgetOrNull<MenuBar.Widgets.GameTopMenuBar>()?.EscapeButton;

    public void UnloadButton()
    {
        if (EscapeButton == null)
        {
            return;
        }

        EscapeButton.Pressed = false;
        EscapeButton.OnPressed -= EscapeButtonOnOnPressed;
    }

    public void LoadButton()
    {
        if (EscapeButton == null)
        {
            return;
        }

        EscapeButton.OnPressed += EscapeButtonOnOnPressed;
    }

    private void ActivateButton() => EscapeButton!.SetClickPressed(true);
    private void DeactivateButton() => EscapeButton!.SetClickPressed(false);

    public void OnStateEntered(GameplayState state)
    {
        DebugTools.Assert(_escapeWindow == null);

        _escapeWindow = UIManager.CreateWindow<Options.UI.EscapeMenu>();

        _escapeWindow.OnClose += DeactivateButton;
        _escapeWindow.OnOpen += ActivateButton;

        _escapeWindow.ChangelogButton.OnPressed += _ =>
        {
            CloseEscapeWindow();
            _changelog.ToggleWindow();
        };

        // WOLFGATE(Roadmap) START: roadmap entry in the game menu
        _escapeWindow.RoadmapButton.OnPressed += _ =>
        {
            CloseEscapeWindow();
            UIManager.GetUIController<RoadmapUIController>().ToggleRoadmap();
        };
        // WOLFGATE END

        // WOLFGATE(Feedback) START: bug report and suggestion entry in the game menu
        _escapeWindow.FeedbackButton.OnPressed += _ =>
        {
            CloseEscapeWindow();
            UIManager.GetUIController<FeedbackUIController>().ToggleWindow();
        };
        // WOLFGATE END

        // WOLFGATE(Census) START: census list in the game menu
        _escapeWindow.CensusButton.OnPressed += _ =>
        {
            CloseEscapeWindow();
            UIManager.GetUIController<CensusUIController>().ToggleWindow();
        };
        // WOLFGATE END

        // WOLFGATE(Mentors) START: the Mentoring page in the game menu
        _escapeWindow.MentoringButton.OnPressed += _ =>
        {
            CloseEscapeWindow();
            UIManager.GetUIController<MentoringUIController>().ToggleWindow();
        };
        // WOLFGATE END

        // WOLFGATE(LoreBook) START: lore book entry in the game menu
        _escapeWindow.LoreBookButton.OnPressed += _ =>
        {
            CloseEscapeWindow();
            UIManager.GetUIController<WGLoreBookUIController>().Open();
        };
        // WOLFGATE END

        // WOLFGATE(SectorControl) START: sector map entry in the game menu
        _escapeWindow.SectorMapButton.OnPressed += _ =>
        {
            CloseEscapeWindow();
            UIManager.GetUIController<WGSectorMapUIController>().ToggleWindow();
        };
        // WOLFGATE END

        // WOLFGATE(InRoundCreator) START: character creator entry in the game menu
        _escapeWindow.CharacterButton.OnPressed += _ =>
        {
            CloseEscapeWindow();
            UIManager.GetUIController<LobbyUIController>().OpenInRoundCharacterSetup();
        };
        // WOLFGATE END

        // WOLFGATE(RoundSetup) START: manage the player lobby during the round
        _escapeWindow.RoundSetupButton.OnPressed += _ =>
        {
            CloseEscapeWindow();
            UIManager.GetUIController<WGRoundSetupUIController>().OpenWindow();
        };
        // WOLFGATE END

        // WOLFGATE(MappingMode) START: mapping session window; crew and character entries hidden while mapping
        _escapeWindow.MappingButton.OnPressed += _ =>
        {
            CloseEscapeWindow();
            UIManager.GetUIController<WGMappingMenuUIController>().OpenWindow();
        };

        _escapeWindow.OnOpen += () =>
        {
            if (_escapeWindow is not { } window)
                return;

            var mapping = UIManager.GetUIController<WGMappingMenuUIController>();
            window.MappingButton.Visible = mapping.Available;
            window.CharacterButton.Visible = !mapping.ModeEnabled;
            window.RoundSetupButton.Visible = !mapping.ModeEnabled;
            window.SectorMapButton.Visible = !mapping.ModeEnabled;
        };
        // WOLFGATE END

        // WOLFGATE(Unstuck) START: asks the server to free a player stuck inside a wall
        _escapeWindow.UnstuckButton.OnPressed += _ =>
        {
            CloseEscapeWindow();
            EntityManager.System<WGUnstuckSystem>().RequestUnstuck();
        };
        // WOLFGATE END

        _escapeWindow.RulesButton.OnPressed += _ =>
        {
            CloseEscapeWindow();
            _info.OpenWindow();
        };

        _escapeWindow.DisconnectButton.OnPressed += _ =>
        {
            CloseEscapeWindow();
            // WOLFGATE(Feedback) START: offer the end of shift survey before leaving
            if (UIManager.GetUIController<FeedbackUIController>().TryOfferSurveyBeforeLeaving(() => _leave.Disconnect()))
                return;
            // WOLFGATE END
            _leave.Disconnect(); // WOLFGATE(JoinSteps): was the disconnect command
        };

        _escapeWindow.OptionsButton.OnPressed += _ =>
        {
            CloseEscapeWindow();
            _options.OpenWindow();
        };

        _escapeWindow.QuitButton.OnPressed += _ =>
        {
            CloseEscapeWindow();
            // WOLFGATE(Feedback) START: offer the end of shift survey before quitting
            if (UIManager.GetUIController<FeedbackUIController>().TryOfferSurveyBeforeLeaving(() => _leave.Quit()))
                return;
            // WOLFGATE END
            _leave.Quit(); // WOLFGATE(JoinSteps): was the quit command
        };

        _escapeWindow.WikiButton.OnPressed += _ =>
        {
            _uri.OpenUri(_cfg.GetCVar(CCVars.InfoLinksWiki));
        };

        _escapeWindow.GuidebookButton.OnPressed += _ =>
        {
            _guidebook.ToggleGuidebook();
        };

        // Hide wiki button if we don't have a link for it.
        _escapeWindow.WikiButton.Visible = _cfg.GetCVar(CCVars.InfoLinksWiki) != "";

        CommandBinds.Builder
            .Bind(EngineKeyFunctions.EscapeMenu,
                InputCmdHandler.FromDelegate(_ => ToggleWindow()))
            .Register<EscapeUIController>();
    }

    public void OnStateExited(GameplayState state)
    {
        if (_escapeWindow != null)
        {
            _escapeWindow.Dispose();
            _escapeWindow = null;
        }

        CommandBinds.Unregister<EscapeUIController>();
    }

    private void EscapeButtonOnOnPressed(ButtonEventArgs obj)
    {
        ToggleWindow();
    }

    private void CloseEscapeWindow()
    {
        _escapeWindow?.Close();
    }

    /// <summary>
    /// Toggles the game menu.
    /// </summary>
    public void ToggleWindow()
    {
        if (_escapeWindow == null)
            return;

        if (_escapeWindow.IsOpen)
        {
            CloseEscapeWindow();
            EscapeButton!.Pressed = false;
        }
        else
        {
            _escapeWindow.OpenCentered();
            EscapeButton!.Pressed = true;
        }
    }
}
