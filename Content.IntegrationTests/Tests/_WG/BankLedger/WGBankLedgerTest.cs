using System.Linq;
using System.Threading.Tasks;
using Content.Server._NF.Bank;
using Content.Server._WG.BankLedger;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.BankLedger;
using Content.Shared.Preferences;

namespace Content.IntegrationTests.Tests._WG.BankLedger;

/// <summary>Bank changes reach the character's ledger in the database, labelled by what they were for (#1347).</summary>
[TestFixture]
[TestOf(typeof(WGBankLedgerSystem))]
public sealed class WGBankLedgerTest
{
    [Test]
    public async Task DepositsAndWithdrawalsAreRecorded()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var bank = server.System<BankSystem>();
        var ledger = server.System<WGBankLedgerSystem>();
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var db = server.ResolveDependency<IServerDbManager>();
        var session = pair.Player!;
        var slot = 0;
        Task flush = Task.CompletedTask;

        await server.WaitPost(() =>
        {
            var preferences = prefs.GetPreferences(session.UserId);
            slot = preferences.SelectedCharacterIndex;
            var profile = (HumanoidCharacterProfile) preferences.SelectedCharacter;
            Assert.That(bank.TryBankDeposit(session, preferences, profile, 700, out _), "The deposit should go through.");

            preferences = prefs.GetPreferences(session.UserId);
            profile = (HumanoidCharacterProfile) preferences.SelectedCharacter;
            using (ledger.Reason(WGBankLedgerKind.ShipPurchase, "Test Hull"))
                Assert.That(bank.TryBankWithdraw(session, preferences, profile, 200, out _), "The withdrawal should go through.");

            flush = ledger.FlushAsync();
        });
        await flush;

        var rows = await db.GetBankLedgerAsync(session.UserId.UserId, slot, WGBankLedgerSystem.Shown);
        Assert.Multiple(() =>
        {
            Assert.That(rows, Has.Count.GreaterThanOrEqualTo(2));
            var purchase = rows[0];
            Assert.That((WGBankLedgerKind) purchase.Kind, Is.EqualTo(WGBankLedgerKind.ShipPurchase));
            Assert.That(purchase.Amount, Is.EqualTo(-200));
            Assert.That(purchase.Note, Is.EqualTo("Test Hull"));

            var deposit = rows[1];
            Assert.That((WGBankLedgerKind) deposit.Kind, Is.EqualTo(WGBankLedgerKind.Deposit));
            Assert.That(deposit.Amount, Is.EqualTo(700));
            Assert.That(deposit.BalanceAfter - 200, Is.EqualTo(purchase.BalanceAfter), "Each row should carry the balance after it.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A row waits for a character that isn't saved yet, and a deleted character's rows are dropped.</summary>
    [Test]
    public async Task RowsWaitForTheirCharacterAndGoWithIt()
    {
        const int slot = 9;
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var ledger = server.System<WGBankLedgerSystem>();
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var db = server.ResolveDependency<IServerDbManager>();
        var user = pair.Player!.UserId;
        Task flush = Task.CompletedTask;

        await server.WaitPost(() =>
        {
            ledger.Record(user.UserId, slot, -50, 950, (WGBankLedgerKind.Cyberware, "Test Arm"));
            flush = ledger.FlushAsync();
        });
        await flush;
        Assert.That(await db.GetBankLedgerAsync(user.UserId, slot, 5), Is.Empty, "No character is in the slot yet.");

        await db.SaveCharacterSlotAsync(user, prefs.GetPreferences(user).SelectedCharacter, slot);
        await server.WaitPost(() => flush = ledger.FlushAsync());
        await flush;
        var rows = await db.GetBankLedgerAsync(user.UserId, slot, 5);
        Assert.That(rows, Has.Count.EqualTo(1), "The row should be written once its character is saved.");
        Assert.That(rows[0].Note, Is.EqualTo("Test Arm"));

        await server.WaitPost(() =>
        {
            ledger.Record(user.UserId, slot, 10, 960);
            ledger.Forget(user.UserId, slot);
            flush = ledger.FlushAsync();
        });
        await flush;
        Assert.That(await db.GetBankLedgerAsync(user.UserId, slot, 5), Has.Count.EqualTo(1),
            "A deleted character's waiting rows shouldn't reach the next one in its slot.");

        await server.WaitPost(() =>
        {
            ledger.Record(user.UserId, slot, 20, 980);
            var undo = ledger.Forget(user.UserId, slot);
            undo();
            flush = ledger.FlushAsync();
        });
        await flush;
        rows = await db.GetBankLedgerAsync(user.UserId, slot, 5);
        Assert.That(rows.Select(r => r.Amount), Is.EqualTo(new long[] { 20, -50 }), "A deletion that failed should give its rows back.");

        await db.SaveCharacterSlotAsync(user, null, slot);
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// The newest rows are kept whatever order they arrive in, a batch tried again adds only what isn't stored, and a
    /// deleted character's rows are handed back.
    /// </summary>
    [Test]
    public async Task BatchesKeepEachRowOnce()
    {
        const int slot = 9;
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var db = server.ResolveDependency<IServerDbManager>();
        var user = pair.Player!.UserId;
        var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        WGBankLedgerWrite Row(int number, bool retried = false) =>
            new(user.UserId, slot, start.AddMinutes(number), WGBankLedgerKind.Deposit, 10, number, string.Empty, retried);
        async Task<long[]> Stored() => (await db.GetBankLedgerAsync(user.UserId, slot, 20)).Select(r => r.BalanceAfter).ToArray();

        await db.SaveCharacterSlotAsync(user, prefs.GetPreferences(user).SelectedCharacter, slot);
        await db.AddBankLedgerAsync(new[] { Row(2), Row(3) }, 2);
        await db.AddBankLedgerAsync(new[] { Row(1) }, 2);
        Assert.That(await Stored(), Is.EqualTo(new long[] { 3, 2 }), "An older row that arrives late shouldn't push out newer ones.");

        await db.AddBankLedgerAsync(new[] { Row(3, true), Row(4, true) }, 20);
        Assert.That(await Stored(), Is.EqualTo(new long[] { 4, 3, 2 }), "A row stored before its batch failed shouldn't be stored twice.");

        var left = await db.AddBankLedgerAsync(new[] { Row(5), Row(6) }, 20, row => row.BalanceAfter == 5);
        Assert.That(left.Select(r => r.BalanceAfter), Is.EqualTo(new long[] { 5 }));
        Assert.That(await Stored(), Is.EqualTo(new long[] { 6, 4, 3, 2 }));

        await db.SaveCharacterSlotAsync(user, null, slot);
        await pair.CleanReturnAsync();
    }

    /// <summary>An offline change records after its database save; it keeps the label open when it started.</summary>
    [Test]
    public async Task OfflineChangeKeepsItsLabel()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var bank = server.System<BankSystem>();
        var ledger = server.System<WGBankLedgerSystem>();
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var db = server.ResolveDependency<IServerDbManager>();
        var session = pair.Player!;
        var slot = 0;
        Task<bool> deposit = Task.FromResult(false);

        await server.WaitPost(() =>
        {
            var preferences = prefs.GetPreferences(session.UserId);
            slot = preferences.SelectedCharacterIndex;
            var profile = (HumanoidCharacterProfile) preferences.SelectedCharacter;
            using (ledger.Reason(WGBankLedgerKind.Admin))
                deposit = bank.TryBankDepositOffline(session.UserId, preferences, profile, 300);
        });
        Assert.That(await deposit, "The offline deposit should go through.");

        Task flush = Task.CompletedTask;
        await server.WaitPost(() => flush = ledger.FlushAsync());
        await flush;

        var rows = await db.GetBankLedgerAsync(session.UserId.UserId, slot, WGBankLedgerSystem.Shown);
        Assert.That(rows, Is.Not.Empty);
        Assert.Multiple(() =>
        {
            Assert.That((WGBankLedgerKind) rows[0].Kind, Is.EqualTo(WGBankLedgerKind.Admin),
                "The label should survive the save the offline deposit awaits.");
            Assert.That(rows[0].Amount, Is.EqualTo(300));
        });

        await pair.CleanReturnAsync();
    }
}
