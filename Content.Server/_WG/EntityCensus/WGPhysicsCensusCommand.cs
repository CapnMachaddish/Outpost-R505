using System.Linq;
using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._WG.EntityCensus;

/// <summary>Prints the last count of awake physics bodies, or takes one on the spot with <c>now</c>.</summary>
[AdminCommand(AdminFlags.Debug)]
public sealed partial class WGPhysicsCensusCommand : LocalizedEntityCommands
{
    [Dependency] private WGPhysicsCensusSystem _census = default!;

    public override string Command => "wg_physcensus";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var now = args.Contains("now");
        var rows = 15;
        foreach (var arg in args)
        {
            if (int.TryParse(arg, out var parsed))
                rows = Math.Clamp(parsed, 1, 200);
        }

        var census = now ? _census.TakeNow() : _census.Last;
        if (census == null)
        {
            shell.WriteLine(Loc.GetString("cmd-wg_physcensus-none"));
            return;
        }

        shell.WriteLine(Loc.GetString("cmd-wg_physcensus-total",
            ("total", census.Buckets[(int) WGAwakeBucket.Total]), ("time", census.Taken.ToString(@"hh\:mm\:ss"))));

        shell.WriteLine(Loc.GetString("cmd-wg_physcensus-buckets"));
        for (var i = 1; i < (int) WGAwakeBucket.Count; i++)
        {
            shell.WriteLine($"  {(WGAwakeBucket) i,-12} {census.Buckets[i],8}");
        }

        shell.WriteLine(Loc.GetString("cmd-wg_physcensus-moving"));
        foreach (var (id, count) in census.Moving.OrderByDescending(pair => pair.Value).Take(rows))
        {
            shell.WriteLine($"  {count,8} {id}");
        }

        shell.WriteLine(Loc.GetString("cmd-wg_physcensus-awake"));
        foreach (var (id, count) in census.Awake.OrderByDescending(pair => pair.Value).Take(rows))
        {
            shell.WriteLine($"  {count,8} {id}");
        }
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length == 1
            ? CompletionResult.FromHintOptions(["now"], Loc.GetString("cmd-wg_physcensus-hint"))
            : CompletionResult.Empty;
    }
}
