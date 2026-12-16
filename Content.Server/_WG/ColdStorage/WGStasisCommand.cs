using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.ColdStorage;

/// <summary>Shows grid stasis, and wakes, pins or unpins a grid by hand.</summary>
[AdminCommand(AdminFlags.Debug)]
public sealed partial class WGStasisCommand : LocalizedEntityCommands
{
    private const string AdminPin = "admin";
    private const int Rows = 20;

    [Dependency] private WGGridStasisSystem _stasis = default!;

    public override string Command => "wg_stasis";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length == 0)
        {
            Summary(shell);
            return;
        }

        if (args is ["wakeall"])
        {
            var woken = _stasis.WakeAllNow();
            shell.WriteLine(Loc.GetString("cmd-wg_stasis-woken-all", ("grids", woken)));
            return;
        }

        if (args.Length != 2 || args[0] is not ("wake" or "pin" or "unpin"))
        {
            shell.WriteError(Loc.GetString("cmd-wg_stasis-usage"));
            return;
        }

        if (!NetEntity.TryParse(args[1], out var net) || !EntityManager.TryGetEntity(net, out var grid)
            || !EntityManager.HasComponent<MapGridComponent>(grid))
        {
            shell.WriteError(Loc.GetString("cmd-wg_stasis-no-grid", ("grid", args[1])));
            return;
        }

        switch (args[0])
        {
            case "wake":
                var asleep = _stasis.IsInStasis(grid.Value);
                var draining = _stasis.Draining && _stasis.Grids.TryGetValue(grid.Value, out var rec)
                               && rec.State != WGGridStasisState.Awake;
                if (!_stasis.Wake(grid.Value) && draining)
                    shell.WriteLine(Loc.GetString("cmd-wg_stasis-woken-draining", ("grid", args[1])));
                else if (!_stasis.Enabled)
                    shell.WriteError(Loc.GetString("cmd-wg_stasis-disabled"));
                else
                    shell.WriteLine(Loc.GetString(asleep ? "cmd-wg_stasis-woken" : "cmd-wg_stasis-held", ("grid", args[1])));
                break;
            case "pin":
                _stasis.Pin(grid.Value, AdminPin);
                shell.WriteLine(Loc.GetString("cmd-wg_stasis-pinned", ("grid", args[1])));
                break;
            default:
                if (!_stasis.Unpin(grid.Value, AdminPin))
                    shell.WriteError(Loc.GetString("cmd-wg_stasis-not-pinned", ("grid", args[1])));
                else if (_stasis.IsPinned(grid.Value))
                    shell.WriteLine(Loc.GetString("cmd-wg_stasis-unpinned-held", ("grid", args[1])));
                else
                    shell.WriteLine(Loc.GetString("cmd-wg_stasis-unpinned", ("grid", args[1])));
                break;
        }
    }

    private void Summary(IConsoleShell shell)
    {
        var counts = new int[Enum.GetValues<WGGridStasisState>().Length];
        var excluded = 0;
        var pinned = 0;
        var asleep = new List<(EntityUid Grid, int Paused)>();
        foreach (var (uid, rec) in _stasis.Grids)
        {
            if (rec.Policy == WGStasisPolicy.Never)
                excluded++;
            else
                counts[(int) rec.State]++;

            if (_stasis.IsPinned(uid))
                pinned++;

            if (_stasis.IsInStasis(uid))
                asleep.Add((uid, rec.Paused.Count));
        }

        shell.WriteLine(Loc.GetString("cmd-wg_stasis-states",
            ("awake", counts[(int) WGGridStasisState.Awake]),
            ("pausing", counts[(int) WGGridStasisState.Pausing]),
            ("paused", counts[(int) WGGridStasisState.Paused]),
            ("waking", counts[(int) WGGridStasisState.Waking]),
            ("excluded", excluded),
            ("pinned", pinned)));

        shell.WriteLine(Loc.GetString("cmd-wg_stasis-largest"));
        asleep.Sort(static (a, b) => b.Paused.CompareTo(a.Paused));
        for (var i = 0; i < Math.Min(Rows, asleep.Count); i++)
        {
            var (grid, paused) = asleep[i];
            shell.WriteLine($"  {paused,8} {EntityManager.GetNetEntity(grid)} {EntityManager.ToPrettyString(grid)}");
        }
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length == 1
            ? CompletionResult.FromHintOptions(["wake", "pin", "unpin", "wakeall"], Loc.GetString("cmd-wg_stasis-hint"))
            : CompletionResult.Empty;
    }
}
