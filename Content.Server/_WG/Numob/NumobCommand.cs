using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._WG.Numob;

/// <summary>
/// Prints a mob's AI readout (<see cref="NumobDebugSystem.Describe"/>) with its whole decision log and counts. With
/// <c>why</c> it also explains the mob's branch choices and records how its next plans are chosen and end, until
/// <c>why off</c>.
/// </summary>
[AdminCommand(AdminFlags.Debug)]
public sealed class NumobCommand : LocalizedEntityCommands
{
    private const string Why = "why";
    private const string Off = "off";

    public override string Command => "numob";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length is < 1 or > 3
            || args.Length >= 2 && args[1] != Why
            || args.Length == 3 && args[2] != Off)
        {
            shell.WriteError(Loc.GetString("cmd-numob-help"));
            return;
        }

        if (args[0] == "stats")
        {
            var numob = EntityManager.System<NumobSystem>();
            shell.WriteLine(Loc.GetString("cmd-numob-stats",
                ("seconds", $"{numob.StatSeconds:F1}"),
                ("awake", numob.Awake)));
            for (var stat = (NumobStat) 0; stat < NumobStat.Count; stat++)
            {
                shell.WriteLine(Loc.GetString("cmd-numob-count", ("kind", stat.ToString()),
                    ("count", numob.GetStat(stat))));
            }

            foreach (var (family, counts) in numob.MeleeStats)
            {
                for (var stat = (MobMeleeStat) 0; stat < MobMeleeStat.Count; stat++)
                {
                    var count = counts[(int) stat];
                    if (count > 0f)
                        shell.WriteLine(Loc.GetString("cmd-numob-count", ("kind", $"{family} {stat}"),
                            ("count", $"{count:F0}")));
                }
            }

            numob.ResetStats();
            return;
        }

        if (args[0] == "barks")
        {
            var bark = EntityManager.System<MobBarkSystem>();
            foreach (var kind in Enum.GetValues<MobBarkKind>())
            {
                var fired = bark.Fired(kind);
                if (fired > 0)
                    shell.WriteLine(Loc.GetString("cmd-numob-count", ("kind", kind.ToString()), ("count", fired)));

                for (var reason = (MobBarkDrop) 0; reason < MobBarkDrop.Count; reason++)
                {
                    var dropped = bark.Dropped(kind, reason);
                    if (dropped > 0)
                        shell.WriteLine(Loc.GetString("cmd-numob-count", ("kind", $"{kind} {reason}"),
                            ("count", dropped)));
                }
            }

            bark.ResetStats();
            return;
        }

        if (!NetEntity.TryParse(args[0], out var net) || !EntityManager.TryGetEntity(net, out var uid))
        {
            shell.WriteError(Loc.GetString("cmd-numob-bad-entity", ("entity", args[0])));
            return;
        }

        if (!EntityManager.TryGetComponent<NumobComponent>(uid, out var ai))
        {
            shell.WriteError(Loc.GetString("cmd-numob-not-mob", ("entity", args[0])));
            return;
        }

        var debug = EntityManager.System<NumobDebugSystem>();
        if (args.Length == 3)
        {
            debug.Watch(uid.Value, false);
            shell.WriteLine(Loc.GetString("cmd-numob-why-off", ("entity", args[0])));
            return;
        }

        var phase = EntityManager.System<MobMemorySystem>().GetPhase(uid.Value);
        if (phase != MobAlertPhase.Calm)
            shell.WriteLine(Loc.GetString("cmd-numob-phase", ("phase", phase.ToString())));

        shell.WriteLine(debug.Describe((uid.Value, ai), ai.Log.Length));
        foreach (var (kind, count) in ai.Counts)
        {
            shell.WriteLine(Loc.GetString("cmd-numob-count", ("kind", kind), ("count", count)));
        }

        if (args.Length != 2)
            return;

        var started = !debug.IsWatched(uid.Value);
        debug.Watch(uid.Value, true);
        shell.WriteLine(debug.Explain(uid.Value));
        if (started)
            shell.WriteLine(Loc.GetString("cmd-numob-why-on", ("entity", args[0])));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length switch
        {
            1 => CompletionResult.FromHint(Loc.GetString("cmd-numob-hint-entity")),
            2 => CompletionResult.FromHintOptions(new[] { Why }, Loc.GetString("cmd-numob-hint-why")),
            3 => CompletionResult.FromHintOptions(new[] { Off }, Loc.GetString("cmd-numob-hint-off")),
            _ => CompletionResult.Empty,
        };
    }
}
