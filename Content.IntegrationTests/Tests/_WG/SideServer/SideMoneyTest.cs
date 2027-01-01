#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.SideServer;
using Content.Server.Database;
using Content.Shared._WG.SideServer;
using Content.Shared.Preferences;
using Microsoft.EntityFrameworkCore;

namespace Content.IntegrationTests.Tests._WG.SideServer;

/// <summary>The three kinds of money on a side server, and what it may not write.</summary>
[TestFixture]
public sealed class SideMoneyTest
{
    private static readonly WGPurse[] Purses = { WGPurse.Bank, WGPurse.Wallet, WGPurse.None };

    [Test]
    public void AWordNobodyKnowsMeansNoMoney()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGPurseRules.Parse("shared"), Is.EqualTo(WGPurse.Bank));
            Assert.That(WGPurseRules.Parse(" Separate "), Is.EqualTo(WGPurse.Wallet));
            Assert.That(WGPurseRules.Parse("none"), Is.EqualTo(WGPurse.None));
            Assert.That(WGPurseRules.Parse("sharred"), Is.EqualTo(WGPurse.None));
            Assert.That(WGPurseRules.Parse(""), Is.EqualTo(WGPurse.None));
            Assert.That(WGSideServerManager.RoleOf("mian"), Is.Null, "A role is never guessed.");
            Assert.That(WGSideServerManager.RoleOf("off"), Is.EqualTo(WGSideRole.Off));
        });
    }

    /// <summary>All six switches, with a balance in each purse, also for a character saved after the switch who left before it.</summary>
    [Test]
    public async Task ASwitchMovesNothing()
    {
        await using var pair = await PoolManager.GetServerClient();
        foreach (var from in Purses)
        {
            foreach (var to in Purses.Where(p => p != from))
            {
                await using var db = await SideDatabase.Create(pair.Server, WGPurse.Wallet);
                var user = await db.Account(1000);
                await db.Side.WGClaimAccount(user);
                await db.Side.SaveCharacterSlotAsync(user, (await SideDatabase.Load(db.Side, user)).WithBankBalance(50), 0);
                Assert.That((await db.Bank(), await db.Wallet()), Is.EqualTo((1000L, 50L)));

                db.Side.WGSide!.Purse = from;
                var before = await SideDatabase.Load(db.Side, user);
                Assert.That(before.Purse, Is.EqualTo(from));
                Assert.That(before.BankBalance, Is.EqualTo(from switch { WGPurse.Bank => 1000, WGPurse.Wallet => 50, _ => WGPurseRules.Plenty }));

                db.Side.WGSide!.Purse = to;
                // What was still in memory is saved to where it came from.
                await db.Side.SaveCharacterSlotAsync(user, before.WithFlavorText("Late"), 0);
                Assert.That((await db.Bank(), await db.Wallet(), await db.Total()), Is.EqualTo((1000L, 50L, 0L)), $"{from} to {to}");
                await db.Side.SaveCharacterSlotAsync(user, before.WithBankBalance(before.BankBalance - 20), 0);
                Assert.That((await db.Bank(), await db.Wallet()), Is.EqualTo((from == WGPurse.Bank ? 980L : 1000L, from == WGPurse.Wallet ? 30L : 50L)), $"{from} to {to}");

                var after = await SideDatabase.Load(db.Side, user);
                Assert.That(after.Purse, Is.EqualTo(to));
                await db.Side.SaveCharacterSlotAsync(user, after, 0);
                Assert.That((await db.Bank(), await db.Wallet()), Is.EqualTo((from == WGPurse.Bank ? 980L : 1000L, from == WGPurse.Wallet ? 30L : 50L)), $"{from} to {to}");
            }
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SharedMoneyIsCountedAndTheMainServerSeesIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        await using var db = await SideDatabase.Create(pair.Server);
        var user = await db.Account(1000);
        await db.Side.WGClaimAccount(user);
        var profile = await SideDatabase.Load(db.Side, user);
        await db.Side.SaveCharacterSlotAsync(user, profile.WithBankBalance(1300), 0);
        await db.Side.SaveCharacterSlotAsync(user, profile.WithBankBalance(900), 0);
        await db.Side.SaveCharacterSlotAsync(user, profile.WithBankBalance(900).WithFlavorText("Same money"), 0);
        Assert.That(await db.Total(), Is.EqualTo(-100));
        await db.Side.WGReleaseAccount(user);

        await db.Main.WGClaimAccount(user);
        var there = await SideDatabase.Load(db.Main, user);
        Assert.That(there.BankBalance, Is.EqualTo(900));
        await db.Main.SaveCharacterSlotAsync(user, there.WithBankBalance(5000), 0);
        Assert.That(await db.Total(), Is.EqualTo(-100), "The main server's own changes are not counted.");
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ANewCharacterStartsAsOnTheMainServer()
    {
        await using var pair = await PoolManager.GetServerClient();
        foreach (var purse in Purses)
        {
            await using var db = await SideDatabase.Create(pair.Server, purse);
            db.Side.WGSide!.WalletStart = 40;
            var user = await db.Account(1000);
            await db.Side.WGClaimAccount(user);
            Assert.That((await SideDatabase.Load(db.Side, user)).BankBalance, Is.EqualTo(purse switch { WGPurse.Bank => 1000, WGPurse.Wallet => 40, _ => WGPurseRules.Plenty }));

            var made = new HumanoidCharacterProfile { Name = "New One" }
                .WithPersistentData(["Forged"], [new PersistentProfileComponent("x", false)], [new PersistentProfileItem("y", false)])
                .WithPurse(purse, purse == WGPurse.Bank ? HumanoidCharacterProfile.DefaultBalance : 40);
            await db.Side.SaveCharacterSlotAsync(user, made, 1);
            Assert.That(await db.Bank(1), Is.EqualTo(HumanoidCharacterProfile.DefaultBalance));
            Assert.That(await db.Wallet(), Is.EqualTo(purse == WGPurse.Wallet ? 40 : 0));
            Assert.That(await db.Number("SELECT (SELECT COUNT(*) FROM profile_item) + (SELECT COUNT(*) FROM profile_component)"), Is.Zero);
            Assert.That((await SideDatabase.Load(db.Side, user, 1)).Flags.Single(), Does.StartWith("WGStartingMoney:"));
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>Everything of value a character has is the same after a side server saved a profile without any of it.</summary>
    [Test]
    public async Task ASideServerLeavesWhatIsOfValueAsItIs()
    {
        await using var pair = await PoolManager.GetServerClient();
        await using var db = await SideDatabase.Create(pair.Server);
        var user = await db.Account(1000);
        await db.Main.WGClaimAccount(user);
        await db.Main.SaveCharacterSlotAsync(user, (await SideDatabase.Load(db.Main, user))
            .WithPersistentData(["Program"], [new PersistentProfileComponent("c", true)], [new PersistentProfileItem("i", false)]), 0);
        await db.Sql("UPDATE profile SET augments = 'Goo:7', augment_unlocks = 'Kept'");
        await db.Main.WGReleaseAccount(user);
        var rows = await db.Number("SELECT (SELECT MAX(profile_item_id) FROM profile_item) * 1000 + (SELECT MAX(profile_component_id) FROM profile_component)");

        await db.Side.WGClaimAccount(user);
        var profile = await SideDatabase.Load(db.Side, user);
        await db.Side.SaveCharacterSlotAsync(user, profile.WithPersistentData([], [], []).WithBioAugments("", 0, 0).WithFlavorText("Changed").WithBankBalance(5), 0);

        var now = await SideDatabase.Load(db.Side, user);
        Assert.Multiple(() =>
        {
            Assert.That(now.FlavorText, Is.EqualTo("Changed"), "Looks are free to change.");
            Assert.That(now.BankBalance, Is.EqualTo(5));
            Assert.That(now.Flags, Is.EqualTo(new[] { "Program" }));
            Assert.That(now.Components.Single().Data, Is.EqualTo("c"));
            Assert.That(now.Items.Single().Data, Is.EqualTo("i"));
            Assert.That(now.BankedGoo, Is.EqualTo(7));
        });
        Assert.That(await db.Number("SELECT COUNT(*) FROM profile WHERE augments = 'Goo:7' AND augment_unlocks = 'Kept'"), Is.EqualTo(1));
        Assert.That(await db.Number("SELECT (SELECT MAX(profile_item_id) FROM profile_item) * 1000 + (SELECT MAX(profile_component_id) FROM profile_component)"), Is.EqualTo(rows));

        Assert.ThrowsAsync<WGSideRefusedException>(() => db.Side.SaveCharacterSlotAsync(user, null, 0));
        Assert.ThrowsAsync<WGSideRefusedException>(() => db.Side.DeleteSlotAndSetSelectedIndex(user, 0, 1));
        await pair.CleanReturnAsync();
    }

    /// <summary>What gets past every feature's own refusal is stopped at the database.</summary>
    [Test]
    public async Task TheDatabaseLayerRefusesTheRest()
    {
        await using var pair = await PoolManager.GetServerClient();
        await using var db = await SideDatabase.Create(pair.Server);
        var user = await db.Account(1000);
        await db.Side.WGClaimAccount(user);
        Assert.Multiple(() =>
        {
            Refused(() => db.Side.AddMonoCoinsAsync(user, 5));
            Refused(() => db.Side.SetMonoCoinsAsync(user, 5));
            Refused(() => db.Side.PurchaseSafetyDepositBox(user.UserId, 0, "Ada Lark", "small"));
        });
        Assert.That(await db.Number("SELECT SUM(mono_coins) FROM preference"), Is.Zero);
        Assert.That(await db.Number("SELECT COUNT(*) FROM wayfarer_safety_deposit_box"), Is.Zero);

        // The main server still can.
        await db.Main.AddMonoCoinsAsync(user, 5);
        Assert.That(await db.Number("SELECT SUM(mono_coins) FROM preference"), Is.EqualTo(5));
        await pair.CleanReturnAsync();

        static void Refused(Func<Task> write)
        {
            var thrown = Assert.CatchAsync(async () => await write());
            Assert.That(thrown is WGSideRefusedException || thrown?.InnerException is WGSideRefusedException, $"{thrown}");
        }
    }

    [Test]
    public void TheGuardReadsStatements()
    {
        Assert.Multiple(() =>
        {
            foreach (var table in WGSideWriteGuard.Refused)
            {
                Assert.That(WGSideWriteGuard.Offence($"INSERT INTO {table} (a) VALUES (1)"), Is.EqualTo(table));
                Assert.That(WGSideWriteGuard.Offence($"SELECT 1;\nUPDATE \"{table}\" AS t SET a = 1"), Is.EqualTo(table));
                Assert.That(WGSideWriteGuard.Offence($"DELETE FROM {table} AS t WHERE a = 1"), Is.EqualTo(table));
                Assert.That(WGSideWriteGuard.Offence($"SELECT a FROM {table} FOR UPDATE"), Is.Null);
            }

            Assert.That(WGSideWriteGuard.Offence("UPDATE profile SET bank_balance = @p0, flavor_text = @p1 WHERE augments = ''"), Is.Null);
            Assert.That(WGSideWriteGuard.Offence("UPDATE profile SET bank_balance = @p0, augments = @p1\nWHERE profile_id = @p2;"), Is.EqualTo("profile.augments"));
            Assert.That(WGSideWriteGuard.Offence("UPDATE profile AS p SET \"flags\" = @p1"), Is.EqualTo("profile.flags"));
            Assert.That(WGSideWriteGuard.Offence("UPDATE preference SET selected_character_slot = 1 WHERE x = 1; UPDATE preference SET mono_coins = 1"), Is.EqualTo("preference.mono_coins"));
            Assert.That(WGSideWriteGuard.Offence("DELETE FROM profile WHERE profile_id = 1"), Is.EqualTo("profile"));
            Assert.That(WGSideWriteGuard.Offence("INSERT INTO wolfgate_side_total (a) VALUES (1) ON CONFLICT DO NOTHING"), Is.Null);
        });
    }

    [Test]
    public async Task AServerOnItsOwnWritesNoneOfThis()
    {
        await using var pair = await PoolManager.GetServerClient();
        await using var db = await SideDatabase.Create(pair.Server);
        var alone = await db.Open("alone", WGSideRole.Off);
        await db.Sql("DELETE FROM wolfgate_side_server");
        var user = await db.Account(1000);
        // Nobody holds the account, and it saves all the same.
        var profile = await SideDatabase.Load(alone, user);
        await alone.SaveCharacterSlotAsync(user, profile.WithBankBalance(70), 0);
        Assert.That(await db.Bank(), Is.EqualTo(70));
        await alone.SaveCharacterSlotAsync(user, profile, 1);
        await alone.SaveCharacterSlotAsync(user, null, 1);
        foreach (var table in new[] { "wolfgate_side_server", "wolfgate_account_lease", "wolfgate_side_mail", "wolfgate_side_total", "wolfgate_side_wallet" })
            Assert.That(await db.Number($"SELECT COUNT(*) FROM {table}"), Is.Zero, table);
        await pair.CleanReturnAsync();
    }

    /// <summary>A crew is paid into this server's wallets, also one of them who is on the other server.</summary>
    [Test]
    public async Task AWalletIsPaidWhereverItsOwnerIs()
    {
        await using var pair = await PoolManager.GetServerClient();
        await using var db = await SideDatabase.Create(pair.Server, WGPurse.Wallet);
        var (client, away) = (await db.Account(1000), await db.Account(1000));
        await db.Side.WGClaimAccount(client);
        await db.Main.WGClaimAccount(away);
        await db.Side.SaveViperPaymentAsync([new(client, 0, -300, null), new(away, 0, 300, null)]);
        Assert.That((await SideDatabase.Load(db.Side, client)).BankBalance, Is.EqualTo(75000 - 300));
        Assert.That((await SideDatabase.Load(db.Side, away)).BankBalance, Is.EqualTo(75000 + 300));
        Assert.That((await SideDatabase.Load(db.Main, away)).BankBalance, Is.EqualTo(1000), "The bank is not touched.");
        Assert.That(await db.Mail(), Is.Zero);
        await pair.CleanReturnAsync();
    }
}
