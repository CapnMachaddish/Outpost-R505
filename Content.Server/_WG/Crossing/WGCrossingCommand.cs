using System.Linq;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Shared._WG.Administration;
using Content.Shared.Administration;
using Content.Shared.Database;
using Robust.Shared.Console;

namespace Content.Server._WG.Crossing;

/// <summary>Shows how the other server is doing, puts up an arch where staff stand, and sends them over without one.</summary>
[AdminCommand(AdminFlags.Server)]
public sealed partial class WGCrossingCommand : LocalizedEntityCommands
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private WGCrossingArchSystem _arches = default!;
    [Dependency] private WGCrossingSystem _crossing = default!;

    private const string SubShow = "show";
    private const string SubArch = "arch";
    private const string SubGo = "go";
    private static readonly string[] Subcommands = { SubShow, SubArch, SubGo };

    /// <inheritdoc/>
    public override string Command => WolfgateAdminCommands.Crossing;

    /// <inheritdoc/>
    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        switch (args)
        {
            case [SubShow]:
                var there = _crossing.There;
                shell.WriteLine(Loc.GetString(there.Up ? "cmd-wgcrossing-there" : "cmd-wgcrossing-down", ("players", there.Players), ("cap", there.Cap), ("coming", there.Coming),
                    ("address", there.Address ?? Loc.GetString("cmd-wgcrossing-no-address"))));
                shell.WriteLine(Loc.GetString(_crossing.Open ? "cmd-wgcrossing-open" : "cmd-wgcrossing-closed"));
                return;
            case [SubArch or SubGo, var planet]:
                if (!WGCrossingArchSystem.Planets.Any(one => one.Id == planet))
                    shell.WriteError(Loc.GetString("cmd-wgcrossing-no-planet", ("planet", planet)));
                else if (shell.Player?.AttachedEntity is not { } who)
                    shell.WriteError(Loc.GetString("cmd-wgcrossing-no-body"));
                else if (args[0] == SubArch)
                {
                    _arches.Make(EntityManager.GetComponent<TransformComponent>(who).Coordinates, planet);
                    _adminLog.Add(LogType.AdminCommands, LogImpact.High, $"{shell.Player:actor} puts up an arch to the other server for {planet}");
                }
                else
                {
                    _adminLog.Add(LogType.AdminCommands, LogImpact.High, $"{shell.Player:actor} leaves for the other server, to {planet}");
                    _ = _crossing.Leave(who, planet);
                }

                return;
            default:
                shell.WriteError(Loc.GetString("cmd-wgcrossing-invalid-args"));
                return;
        }
    }

    /// <inheritdoc/>
    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args switch
        {
            [_] => CompletionResult.FromHintOptions(Subcommands, Loc.GetString("cmd-wgcrossing-hint-sub")),
            [SubArch or SubGo, _] => CompletionResult.FromHintOptions(WGCrossingArchSystem.Planets.Select(one => one.Id), Loc.GetString("cmd-wgcrossing-hint-planet")),
            _ => CompletionResult.Empty,
        };
    }
}
