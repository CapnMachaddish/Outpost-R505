#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using Content.Server._NF.Bank;
using Content.Server._WG.BankLedger;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.BankLedger;
using Content.Shared.Preferences;
using Robust.Shared.Configuration;
using Robust.Shared.Console;
using Robust.Shared.ContentPack;
using Robust.Shared.Log;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.BankLedger;

/// <summary>The staff side of the bank ledger (#1347): the staff view, the round dump, the fast-income alert and the commands.</summary>
[TestFixture]
[TestOf(typeof(WGEconomyDumpSystem))]
public sealed class WGEconomyToolsTest
{
    /// <summary>Ends the round being dumped and starts afresh, as a round restart does.</summary>
    private static readonly MethodInfo FinishRound =
        typeof(WGEconomyDumpSystem).GetMethod("Finish", BindingFlags.NonPublic | BindingFlags.Instance)!;

    [Test]
    public async Task StaffViewDumpAndAlert()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var bank = server.System<BankSystem>();
        var ledger = server.System<WGBankLedgerSystem>();
        var dump = server.System<WGEconomyDumpSystem>();
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var resources = server.ResolveDependency<IResourceManager>();
        var session = pair.Player!;
        var slot = 0;

        await server.WaitPost(() =>
        {
            // A pooled server never restarts its round, so the totals and alerts of earlier tests are still counted.
            FinishRound.Invoke(dump, null);

            cfg.SetCVar(WGEconomyCVars.DumpEnabled, true);
            cfg.SetCVar(WGEconomyCVars.DumpNames, true);
            cfg.SetCVar(WGEconomyCVars.AlertAmount, 1000);
            cfg.SetCVar(WGEconomyCVars.AlertMinutes, 10);

            for (var i = 0; i < 3; i++)
            {
                var preferences = prefs.GetPreferences(session.UserId);
                slot = preferences.SelectedCharacterIndex;
                var profile = (HumanoidCharacterProfile) preferences.SelectedCharacter;
                using (ledger.Reason(WGBankLedgerKind.Reward, "Test Bounty"))
                    Assert.That(bank.TryBankDeposit(session, preferences, profile, 600, out _), "The deposit should go through.");
            }

            dump.Flush();
        });

        // The alert fires once, on the second deposit, and not again within its window.
        var report = dump.Report();
        Assert.Multiple(() =>
        {
            Assert.That(report.Alerts, Has.Count.EqualTo(1), "Crossing the alert amount should alert staff once per window.");
            Assert.That(report.Alerts[0].Total, Is.EqualTo(1200));
            Assert.That(report.ByKind.Single(k => k.Kind == nameof(WGBankLedgerKind.Reward)).In, Is.EqualTo(1800));
            Assert.That(report.MoneyIn, Is.GreaterThanOrEqualTo(1800));
        });

        // Every change is a parseable JSON line with its label, note, amount and character.
        var lines = resources.UserData.ReadAllText(WGEconomyDumpSystem.RoundFolder(report.Round) / "bank.jsonl")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => JsonDocument.Parse(line).RootElement)
            .Where(line => line.GetProperty("kind").GetString() == nameof(WGBankLedgerKind.Reward))
            .ToList();
        Assert.Multiple(() =>
        {
            Assert.That(lines, Has.Count.EqualTo(3));
            Assert.That(lines[0].GetProperty("amount").GetInt64(), Is.EqualTo(600));
            Assert.That(lines[0].GetProperty("note").GetString(), Is.EqualTo("Test Bounty"));
            Assert.That(lines[0].GetProperty("user_id").GetGuid(), Is.EqualTo(session.UserId.UserId));
            Assert.That(lines[0].GetProperty("slot").GetInt32(), Is.EqualTo(slot));
            Assert.That(resources.UserData.Exists(WGEconomyDumpSystem.RoundFolder(report.Round) / "meta.json"));
            Assert.That(resources.UserData.Exists(WGEconomyDumpSystem.Folder / "SCHEMA.md"));
        });

        // With names off a line has neither a name nor the account's id.
        await server.WaitPost(() =>
        {
            cfg.SetCVar(WGEconomyCVars.DumpNames, false);
            var preferences = prefs.GetPreferences(session.UserId);
            using (ledger.Reason(WGBankLedgerKind.Reward, "Nameless Bounty"))
                bank.TryBankDeposit(session, preferences, (HumanoidCharacterProfile) preferences.SelectedCharacter, 5, out _);
            dump.Flush();
        });
        var nameless = resources.UserData.ReadAllText(WGEconomyDumpSystem.RoundFolder(report.Round) / "bank.jsonl")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => JsonDocument.Parse(line).RootElement)
            .Single(line => line.GetProperty("amount").GetInt64() == 5);
        Assert.Multiple(() =>
        {
            Assert.That(nameless.GetProperty("username").GetString(), Is.Empty);
            Assert.That(nameless.GetProperty("note").GetString(), Is.Empty);
            Assert.That(nameless.GetProperty("character").GetString(), Is.Empty);
            Assert.That(nameless.GetProperty("user_id").GetGuid(), Is.Not.EqualTo(session.UserId.UserId));
        });

        // Staff see every stored row of the character.
        Task<WGBankLedgerAdminEvent?> view = null!;
        await server.WaitPost(() => view = ledger.AdminView(session.UserId, null));
        await PoolManager.WaitUntil(server, () => view.IsCompleted);
        var result = await view;
        Assert.That(result, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(result!.Slot, Is.EqualTo(slot));
            Assert.That(result.Personal.Count(row => row.Kind == WGBankLedgerKind.Reward), Is.EqualTo(4));
            Assert.That(result.Characters.Any(c => c.Slot == slot));
        });

        // The commands print the same rows and totals.
        var totals = new RecordingShell(server.ConsoleHost);
        var rows = new RecordingShell(server.ConsoleHost);
        await server.WaitPost(() =>
        {
            server.ConsoleHost.AvailableCommands["economyreport"].Execute(totals, string.Empty, Array.Empty<string>());
            server.ConsoleHost.AvailableCommands["bankledger"].Execute(rows, string.Empty, new[] { session.UserId.ToString(), "5" });
        });
        await PoolManager.WaitUntil(server, () => rows.Errors.Count > 0 || rows.Lines.Count(line => line.Contains("Bounty")) == 4);
        Assert.Multiple(() =>
        {
            Assert.That(rows.Errors.Concat(totals.Errors), Is.Empty);
            Assert.That(rows.Lines.Count(line => line.Contains("Test Bounty") && line.Contains("600")), Is.EqualTo(3));
            Assert.That(totals.Lines.Any(line => line.Contains(nameof(WGBankLedgerKind.Reward)) && line.Contains("1805")),
                $"The report should total the rewards: {string.Join("; ", totals.Lines)}");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Rows the dump can't write are kept past the end of their round and written once it can.</summary>
    [Test]
    public async Task DumpKeepsRowsItCouldNotWrite()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var ledger = server.System<WGBankLedgerSystem>();
        var dump = server.System<WGEconomyDumpSystem>();
        var files = server.ResolveDependency<IResourceManager>().UserData;

        // The failed writes are logged as errors.
        var failureLevel = pair.ServerLogHandler.FailureLevel;
        pair.ServerLogHandler.FailureLevel = LogLevel.Fatal;
        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(WGEconomyCVars.DumpEnabled, true);
            ledger.Record(pair.Player!.UserId.UserId, 0, 1, 1);
            dump.Flush();

            // A folder in the file's place refuses the write.
            var path = WGEconomyDumpSystem.RoundFolder(dump.Report().Round) / "bank.jsonl";
            files.Delete(path);
            files.CreateDir(path);
            ledger.Record(pair.Player!.UserId.UserId, 0, 123456, 123457);
            FinishRound.Invoke(dump, null);

            files.Delete(path);
            dump.Flush();
            Assert.That(files.ReadAllText(path), Does.Contain("123456"));

            // Rows still waiting when the dump is turned off are written, and later ones aren't.
            ledger.Record(pair.Player!.UserId.UserId, 0, 234567, 358024);
            path = WGEconomyDumpSystem.RoundFolder(dump.Report().Round) / "bank.jsonl";
            server.CfgMan.SetCVar(WGEconomyCVars.DumpEnabled, false);
            ledger.Record(pair.Player!.UserId.UserId, 0, 345678, 703702);
            dump.Flush();
            Assert.That(files.ReadAllText(path), Does.Contain("\"amount\":234567").And.Not.Contain("\"amount\":345678"));
        });
        pair.ServerLogHandler.FailureLevel = failureLevel;

        await pair.CleanReturnAsync();
    }

    /// <summary>A server shell that keeps what is printed.</summary>
    private sealed class RecordingShell(IConsoleHost host) : IConsoleShell
    {
        public readonly List<string> Lines = new();
        public readonly List<string> Errors = new();

        public IConsoleHost ConsoleHost => host;
        public bool IsLocal => true;
        public bool IsServer => true;
        public ICommonSession? Player => null;

        public void ExecuteCommand(string command) => host.ExecuteCommand(null, command);
        public void RemoteExecuteCommand(string command) { }
        public void WriteLine(string text) => Lines.Add(text);
        public void WriteLine(FormattedMessage message) => Lines.Add(message.ToString());
        public void WriteError(string text) => Errors.Add(text);
        public void Clear() { }
    }
}
