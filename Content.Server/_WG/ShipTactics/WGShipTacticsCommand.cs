using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._WG.ShipTactics;

/// <summary>Lists the NPC ships fighting as packs and those defending a hull, and holds a pack to one play or gives a ship a temper, to watch each by hand.</summary>
[AdminCommand(AdminFlags.Debug)]
public sealed partial class WGShipTacticsCommand : LocalizedEntityCommands
{
    [Dependency] private WGShipTacticsSystem _tactics = default!;

    private const string Auto = "auto";

    public override string Command => "wg_tactics";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length == 0)
        {
            var any = false;
            foreach (var ship in _tactics.Fighting())
            {
                any = true;
                shell.WriteLine(Loc.GetString("cmd-wg_tactics-ship", ("grid", Id(ship.Grid)), ("name", ship.Name), ("pack", ship.Pack),
                    ("play", ship.Play.ToString()), ("role", ship.Role.ToString()), ("stance", ship.Stance.ToString()),
                    ("temper", ship.Temper.ToString())));
            }

            if (!any)
                shell.WriteLine(Loc.GetString("cmd-wg_tactics-none"));

            var charges = new HashSet<EntityUid>();
            foreach (var guard in _tactics.Guards())
            {
                charges.Add(guard.Charge);
                shell.WriteLine(guard.Blocking is { } blocked
                    ? Loc.GetString("cmd-wg_tactics-guard-blocking", ("grid", Id(guard.Grid)), ("name", guard.Name), ("charge", Id(guard.Charge)), ("threat", Id(blocked)))
                    : Loc.GetString("cmd-wg_tactics-guard", ("grid", Id(guard.Grid)), ("name", guard.Name), ("charge", Id(guard.Charge))));
            }

            foreach (var charge in charges)
            {
                foreach (var (ship, threat) in _tactics.ThreatsTo(charge))
                    shell.WriteLine(Loc.GetString("cmd-wg_tactics-threat", ("charge", Id(charge)), ("grid", Id(ship)), ("threat", MathF.Round(threat))));
            }

            return;
        }

        if (args.Length != 3 || !NetEntity.TryParse(args[1], out var net) || !EntityManager.TryGetEntity(net, out var grid))
        {
            shell.WriteError(Loc.GetString("cmd-wg_tactics-help"));
            return;
        }

        switch (args[0])
        {
            case "play" when args[2] == Auto:
                Report(shell, _tactics.ForcePlay(grid.Value, null), args[1]);
                break;
            case "play" when Enum.TryParse<WGTacticPlay>(args[2], true, out var play):
                Report(shell, _tactics.ForcePlay(grid.Value, play), args[1]);
                break;
            case "temper" when Enum.TryParse<WGTacticTemper>(args[2], true, out var temper):
                Report(shell, _tactics.SetTemper(grid.Value, temper), args[1]);
                break;
            default:
                shell.WriteError(Loc.GetString("cmd-wg_tactics-help"));
                break;
        }
    }

    /// <summary>A grid as the network id the subcommands take back.</summary>
    private string Id(EntityUid grid) => EntityManager.GetNetEntity(grid).ToString();

    private void Report(IConsoleShell shell, bool done, string grid)
    {
        if (done)
            shell.WriteLine(Loc.GetString("cmd-wg_tactics-done"));
        else
            shell.WriteError(Loc.GetString("cmd-wg_tactics-not-fighting", ("grid", grid)));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length switch
        {
            1 => CompletionResult.FromHintOptions(new[] { "play", "temper" }, Loc.GetString("cmd-wg_tactics-hint-sub")),
            2 => CompletionResult.FromHint(Loc.GetString("cmd-wg_tactics-hint-grid")),
            3 when args[0] == "play" => CompletionResult.FromHintOptions(
                new List<string>(Enum.GetNames<WGTacticPlay>()) { Auto }, Loc.GetString("cmd-wg_tactics-hint-play")),
            3 when args[0] == "temper" => CompletionResult.FromHintOptions(Enum.GetNames<WGTacticTemper>(), Loc.GetString("cmd-wg_tactics-hint-temper")),
            _ => CompletionResult.Empty,
        };
    }
}
