using System.Linq;
using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._WG.ColdWar;

/// <summary>Sets when Halcyon's and Helios's shields hold against any fire, for this round.</summary>
[AdminCommand(AdminFlags.Fun)]
public sealed partial class WGPeaceShieldsCommand : LocalizedEntityCommands
{
    [Dependency] private WGPeaceShieldSystem _shields = default!;

    public override string Command => "wgpeaceshields";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length == 1)
        {
            if (!Names.Contains(args[0]) || !Enum.TryParse<WGPeaceShieldMode>(args[0], true, out var mode))
            {
                shell.WriteError(Help);
                return;
            }

            _shields.Mode = mode;
        }

        shell.WriteLine(Loc.GetString("cmd-wgpeaceshields-now", ("mode", _shields.Mode.ToString().ToLowerInvariant())));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length == 1 ? CompletionResult.FromOptions(Names) : CompletionResult.Empty;
    }

    private static readonly string[] Names = Enum.GetNames<WGPeaceShieldMode>().Select(name => name.ToLowerInvariant()).ToArray();
}
