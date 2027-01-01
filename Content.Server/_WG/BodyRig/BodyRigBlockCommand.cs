using Content.Server.Administration;
using Content.Shared._WG.BodyRig;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._WG.BodyRig;

/// <summary>Blocks a custom body by hash, or lifts a block; the hash is in the admin log of whoever saved it.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class BodyRigBlockCommand : LocalizedEntityCommands
{
    [Dependency] private BodyRigSystem _bodyRig = default!;

    public override string Command => "bodyrigblock";

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var blocked = true;
        if (args.Length is < 1 or > 2
            || !BodyRigRules.IsValidHash(args[0])
            || args.Length == 2 && !bool.TryParse(args[1], out blocked))
        {
            shell.WriteError(Loc.GetString("cmd-bodyrigblock-invalid-args"));
            shell.WriteLine(Help);
            return;
        }

        if (await _bodyRig.TrySetBlocked(args[0], blocked, shell.Player?.Name ?? "Server") is not { } found)
        {
            shell.WriteError(Loc.GetString("cmd-bodyrigblock-failed"));
            return;
        }

        shell.WriteLine(Loc.GetString(!found ? "cmd-bodyrigblock-unknown"
            : blocked ? "cmd-bodyrigblock-blocked"
            : "cmd-bodyrigblock-unblocked"));
    }
}
