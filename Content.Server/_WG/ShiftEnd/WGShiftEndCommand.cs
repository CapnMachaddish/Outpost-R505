using Content.Server.Administration;
using Content.Shared._WG.ShiftEnd;
using Content.Shared.Administration;
using Robust.Shared.Console;
using Robust.Shared.Timing;

namespace Content.Server._WG.ShiftEnd;

/// <summary>Calls an emergency shift end with a countdown in minutes, calls it off, or reports on it.</summary>
[AdminCommand(AdminFlags.Round)]
public sealed partial class WGShiftEndCommand : LocalizedEntityCommands
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private WGShiftEndSystem _shiftEnd = default!;

    public override string Command => WGShiftEndCommands.Admin;

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 1)
        {
            shell.WriteError(Loc.GetString("cmd-wg_shiftend-help"));
            return;
        }

        switch (args[0])
        {
            case "cancel":
                if (_shiftEnd.Cancel(shell.Player) is { } cancelError)
                    shell.WriteError(cancelError);
                else
                    shell.WriteLine(Loc.GetString("wg-shift-end-cancelled"));
                return;

            case "status":
                shell.WriteLine(!_shiftEnd.Active
                    ? Loc.GetString("wg-shift-end-status-off")
                    : _shiftEnd.EndsAt is { } end
                        ? Loc.GetString("wg-shift-end-status-on", ("minutes", Math.Max(0, (int) Math.Ceiling((end - _timing.CurTime).TotalMinutes))))
                        : Loc.GetString("wg-shift-end-status-no-countdown"));
                return;
        }

        // The round-end announcement reads only the minutes part of its countdown, so an hour or more would say 0.
        if (!int.TryParse(args[0], out var minutes) || minutes < 1 || minutes > 59)
        {
            shell.WriteError(Loc.GetString("wg-shift-end-error-minutes"));
            return;
        }

        if (_shiftEnd.Start(TimeSpan.FromMinutes(minutes), shell.Player) is { } error)
        {
            shell.WriteError(error);
            return;
        }

        // A countdown already running is kept, so report the one that actually stands.
        var left = _shiftEnd.EndsAt is { } endsAt ? endsAt - _timing.CurTime : TimeSpan.FromMinutes(minutes);
        shell.WriteLine(Loc.GetString("wg-shift-end-started", ("minutes", Math.Max(0, (int) Math.Ceiling(left.TotalMinutes)))));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length == 1
            ? CompletionResult.FromHintOptions(new[] { "15", "10", "5", "cancel", "status" }, Loc.GetString("cmd-wg_shiftend-hint"))
            : CompletionResult.Empty;
    }
}
