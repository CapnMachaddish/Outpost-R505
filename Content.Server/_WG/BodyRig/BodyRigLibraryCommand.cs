using Content.Server.Administration;
using Content.Server.EUI;
using Robust.Shared.Console;

namespace Content.Server._WG.BodyRig;

/// <summary>Opens the admin library of custom bodies and parts.</summary>
[AdminCommand(BodyRigAdminEui.Flags)]
public sealed partial class BodyRigLibraryCommand : LocalizedCommands
{
    [Dependency] private EuiManager _eui = default!;

    public override string Command => "bodyriglibrary";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player is not { } player)
        {
            shell.WriteError(Loc.GetString("shell-cannot-run-command-from-server"));
            return;
        }

        _eui.OpenEui(new BodyRigAdminEui(), player);
    }
}
