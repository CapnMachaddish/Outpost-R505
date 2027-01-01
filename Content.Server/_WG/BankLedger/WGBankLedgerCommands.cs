using System.Linq;
using System.Threading.Tasks;
using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._WG.BankLedger;

/// <summary>
/// Prints a character's newest bank ledger rows, and their company's name, tag and balance (#1347). The Player Panel's
/// Bank ledger button shows the company in full.
/// </summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class WGBankLedgerCommand : LocalizedEntityCommands
{
    [Dependency] private WGBankLedgerSystem _ledger = default!;
    [Dependency] private ILogManager _log = default!;
    [Dependency] private IPlayerLocator _locator = default!;

    public override string Command => "bankledger";

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length is < 1 or > 3
            || args.Length >= 2 && !int.TryParse(args[1], out _)
            || args.Length == 3 && !int.TryParse(args[2], out _))
        {
            shell.WriteError(Help);
            return;
        }

        // Nothing above an async void catches for it.
        try
        {
            await Print(shell, args);
        }
        catch (Exception e)
        {
            _log.GetSawmill("wg.bank_ledger").Error($"bankledger {args[0]} failed: {e}");
            shell.WriteError(Loc.GetString("cmd-bankledger-failed", ("player", args[0])));
        }
    }

    private async Task Print(IConsoleShell shell, string[] args)
    {
        var located = await _locator.LookupIdByNameOrIdAsync(args[0]);
        if (located == null)
        {
            shell.WriteError(Loc.GetString("cmd-bankledger-unknown", ("player", args[0])));
            return;
        }

        var count = args.Length >= 2 ? Math.Clamp(int.Parse(args[1]), 1, WGBankLedgerSystem.Kept) : 25;
        int? slot = args.Length == 3 ? int.Parse(args[2]) : null;
        var view = await _ledger.AdminView(located.UserId, slot, count);
        if (view == null)
        {
            shell.WriteError(Loc.GetString("cmd-bankledger-no-characters", ("player", located.Username)));
            return;
        }

        var character = view.Characters.FirstOrDefault(c => c.Slot == view.Slot)?.Name ?? string.Empty;
        shell.WriteLine(Loc.GetString("cmd-bankledger-header", ("player", view.PlayerName), ("character", character),
            ("slot", view.Slot), ("balance", view.Balance)));
        foreach (var row in view.Personal)
        {
            shell.WriteLine(Loc.GetString("cmd-bankledger-row", ("time", row.Time.ToString("u")), ("kind", row.Kind.ToString()),
                ("amount", row.Amount), ("balance", row.BalanceAfter), ("note", row.Note)));
        }

        if (view.Company is { } company)
        {
            shell.WriteLine(Loc.GetString("cmd-bankledger-company", ("name", company.Name), ("tag", company.Tag),
                ("balance", company.Balance)));
        }
    }
}

/// <summary>Prints the round's economy so far: money in and out by label, winners and losers, companies, alerts.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class WGEconomyReportCommand : LocalizedEntityCommands
{
    [Dependency] private WGEconomyDumpSystem _dump = default!;

    public override string Command => "economyreport";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var report = _dump.Report();
        shell.WriteLine(Loc.GetString("cmd-economyreport-header", ("round", report.Round),
            ("minutes", (int) (report.DurationSeconds / 60)), ("characters", report.Characters),
            ("in", report.MoneyIn), ("out", report.MoneyOut), ("net", report.Net)));

        foreach (var kind in report.ByKind)
        {
            shell.WriteLine(Loc.GetString("cmd-economyreport-kind", ("kind", kind.Kind), ("in", kind.In), ("out", kind.Out),
                ("count", kind.Count)));
        }

        Characters(shell, "cmd-economyreport-gainers", report.TopGainers);
        Characters(shell, "cmd-economyreport-losers", report.TopLosers);

        if (report.Companies.Count > 0)
            shell.WriteLine(Loc.GetString("cmd-economyreport-companies"));
        foreach (var company in report.Companies)
        {
            shell.WriteLine(Loc.GetString("cmd-economyreport-company", ("name", company.Company), ("net", company.Net),
                ("balance", company.BalanceEnd)));
        }

        shell.WriteLine(Loc.GetString("cmd-economyreport-alerts", ("count", report.Alerts.Count)));
    }

    private void Characters(IConsoleShell shell, string heading, List<WGEconomyCharacterTotal> characters)
    {
        if (characters.Count == 0)
            return;

        shell.WriteLine(Loc.GetString(heading));
        foreach (var character in characters)
        {
            shell.WriteLine(Loc.GetString("cmd-economyreport-character", ("character", character.Character),
                ("player", character.Username), ("net", character.Net), ("balance", character.BalanceEnd)));
        }
    }
}
