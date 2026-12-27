using System.Linq;
using Content.Server._WG.PlayerPanel;
using Content.Shared._WG.PlayerPanel;
using Content.Shared.Administration;
using Robust.Server.Player;
using Robust.Shared.Console;

namespace Content.Server.Administration.Commands;

[AdminCommand(AdminFlags.Admin)]
public sealed partial class PlayerPanelCommand : LocalizedEntityCommands
{
    [Dependency] private IPlayerLocator _locator = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private WGPlayerPanelSystem _panels = default!; // WOLFGATE(PlayerPanel): the module's panel in place of the old one

    public override string Command => "playerpanel";

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player is not { } admin)
        {
            shell.WriteError(Loc.GetString("cmd-playerpanel-server"));
            return;
        }

        // WOLFGATE(PlayerPanel) START: without a player it opens on the search
        if (args.Length == 0)
        {
            _panels.Open(admin);
            return;
        }
        // WOLFGATE END

        if (args.Length is not (1 or 2)) // WOLFGATE(PlayerPanel): a second argument names the tab
        {
            shell.WriteError(Loc.GetString("cmd-playerpanel-invalid-arguments"));
            return;
        }

        var queriedPlayer = await _locator.LookupIdByNameOrIdAsync(args[0]);

        if (queriedPlayer == null)
        {
            shell.WriteError(Loc.GetString("cmd-playerpanel-invalid-player"));
            return;
        }

        // WOLFGATE(PlayerPanel): opens the module's panel, or turns the one that is open to this player
        _panels.Open(admin, queriedPlayer.UserId, queriedPlayer.Username, args.Length > 1 ? args[1] : null);
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        if (args.Length == 1)
        {
            var options = _players.Sessions.OrderBy(c => c.Name).Select(c => c.Name).ToArray();

            return CompletionResult.FromHintOptions(options, LocalizationManager.GetString("cmd-playerpanel-completion"));
        }

        // WOLFGATE(PlayerPanel) START: the tabs, by the id of their section
        if (args.Length == 2)
        {
            var tabs = _panels.Sections.Where(section => WGPlayerPanelIds.IsTab(section.Id, section.Tab)).Select(section => section.Id).ToArray();
            return CompletionResult.FromHintOptions(tabs, LocalizationManager.GetString("wg-player-panel-command-hint-tab"));
        }
        // WOLFGATE END

        return CompletionResult.Empty;
    }
}
