using System.Globalization;
using System.Linq;
using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Configuration;
using Robust.Shared.Console;

namespace Content.Server._WG.PerfProbe;

/// <summary>Starts and stops a <see cref="WGPerfCompareSystem"/> comparison, and shows how it goes.</summary>
[AdminCommand(AdminFlags.Host)] // it can turn any on/off setting of the server, as cvar can
public sealed partial class WGPerfCompareCommand : LocalizedEntityCommands
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private WGPerfCompareSystem _compare = default!;

    private const string SubStop = "stop";

    public override string Command => "wg_perf_compare";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        switch (args)
        {
            case []:
                if (_compare.Lines.Count == 0)
                    shell.WriteLine(Loc.GetString("cmd-wg_perf_compare-none"));
                foreach (var line in _compare.Lines)
                {
                    shell.WriteLine(line);
                }

                return;
            case [SubStop]:
                shell.WriteLine(Loc.GetString(_compare.Stop("wg-perf-compare-why-command") ? "cmd-wg_perf_compare-stopped" : "cmd-wg_perf_compare-idle"));
                return;
            case [var setting, var minutes, var windows]
                when float.TryParse(minutes, CultureInfo.InvariantCulture, out var length) && int.TryParse(windows, out var count):
                if (_compare.TryStart(setting, length, count, out var problem))
                    shell.WriteLine(Loc.GetString("cmd-wg_perf_compare-started", ("setting", setting)));
                else
                    shell.WriteError(problem);
                return;
            default:
                shell.WriteError(Help);
                return;
        }
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length switch
        {
            1 => CompletionResult.FromHintOptions(
                _cfg.GetRegisteredCVars().Where(_compare.CanCompare).Order().Prepend(SubStop),
                Loc.GetString("cmd-wg_perf_compare-hint-setting")),
            2 when args[0] != SubStop => CompletionResult.FromHint(Loc.GetString("cmd-wg_perf_compare-hint-minutes")),
            3 when args[0] != SubStop => CompletionResult.FromHint(Loc.GetString("cmd-wg_perf_compare-hint-windows")),
            _ => CompletionResult.Empty,
        };
    }
}
