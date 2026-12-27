using System.Linq;
using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._WG.BalanceStats;

/// <summary>Prints what each weapon has done this round, the ones that put the most targets down first.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class WGFightStatsCommand : LocalizedEntityCommands
{
    [Dependency] private WGFightStatsSystem _stats = default!;

    private const int DefaultRows = 20;
    private const int MaxRows = 200;

    public override string Command => "wg_fightstats";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var count = DefaultRows;
        if (args.Length > 1 || args.Length == 1 && !int.TryParse(args[0], out count))
        {
            shell.WriteError(Help);
            return;
        }

        var tallies = _stats.Tallies();
        if (tallies.Count == 0)
        {
            shell.WriteLine(Loc.GetString("cmd-wg_fightstats-none"));
            return;
        }

        var weapons = tallies
            .Where(t => !t.Key.Friendly)
            .GroupBy(t => (t.Key.Weapon, t.Key.Kind))
            .Select(g => (g.Key.Weapon, g.Key.Kind,
                Hits: g.Sum(t => t.Hits),
                Damage: g.Sum(t => t.Damage),
                Down: g.Where(t => t.Key.Target != WGFightTarget.Mob).Sum(t => t.Downs),
                Killed: g.Where(t => t.Key.Target != WGFightTarget.Mob).Sum(t => t.Kills),
                Mobs: g.Where(t => t.Key.Target == WGFightTarget.Mob).Sum(t => t.Downs)))
            .OrderByDescending(w => w.Down + w.Mobs)
            .ThenByDescending(w => w.Damage)
            .ToList();

        shell.WriteLine(Loc.GetString("cmd-wg_fightstats-header"));
        foreach (var weapon in weapons.Take(Math.Clamp(count, 1, MaxRows)))
        {
            shell.WriteLine(Loc.GetString("cmd-wg_fightstats-row",
                ("weapon", weapon.Weapon),
                ("kind", Loc.GetString($"wg-fight-kind-{WGFightRows.Name(weapon.Kind)}")),
                ("hits", weapon.Hits),
                ("damage", (int) Math.Round(weapon.Damage)),
                ("down", weapon.Down),
                ("killed", weapon.Killed),
                ("mobs", weapon.Mobs)));
        }

        var friendly = tallies.Where(t => t.Key.Friendly).ToList();
        if (friendly.Count > 0)
        {
            shell.WriteLine(Loc.GetString("cmd-wg_fightstats-friendly",
                ("hits", friendly.Sum(t => t.Hits)),
                ("down", friendly.Sum(t => t.Downs))));
        }
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length == 1
            ? CompletionResult.FromHint(Loc.GetString("cmd-wg_fightstats-hint"))
            : CompletionResult.Empty;
    }
}
