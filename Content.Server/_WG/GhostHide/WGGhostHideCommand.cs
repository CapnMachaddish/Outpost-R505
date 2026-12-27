using Content.Server.Administration;
using Content.Server.EUI;
using Robust.Shared.Console;

namespace Content.Server._WG.GhostHide;

/// <summary>Opens the Hidden Players panel, searched for a player when one is named.</summary>
[AdminCommand(WGGhostHideEui.ViewFlags)]
public sealed partial class WGGhostHideCommand : LocalizedEntityCommands
{
    [Dependency] private EuiManager _eui = default!;

    public override string Command => "ghosthides";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player is not { } player)
        {
            shell.WriteError(Loc.GetString("shell-cannot-run-command-from-server"));
            return;
        }

        if (args.Length > 1)
        {
            shell.WriteError(Help);
            return;
        }

        _eui.OpenEui(new WGGhostHideEui(args.Length == 1 ? args[0] : string.Empty), player);
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length == 1
            ? CompletionResult.FromHintOptions(CompletionHelper.SessionNames(), Loc.GetString("cmd-ghosthides-hint"))
            : CompletionResult.Empty;
    }
}
