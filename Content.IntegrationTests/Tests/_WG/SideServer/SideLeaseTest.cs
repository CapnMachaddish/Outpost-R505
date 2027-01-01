#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Tests._WG.SideServer;
using Content.Server._WG.SideServer;
using Content.Server.Database;
using Content.Shared._WG.SideServer;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._WG.SideServer;

/// <summary>Two servers on one database: who holds an account, and money sent to one that is held elsewhere.</summary>
[TestFixture]
public sealed class SideLeaseTest
{
    [Test]
    public async Task OnlyOneServerHoldsAnAccount()
    {
        await using var pair = await PoolManager.GetServerClient();
        await using var db = await SideDatabase.Create(pair.Server);
        for (var i = 0; i < 20; i++)
        {
            var user = new NetUserId(Guid.NewGuid());
            var claims = await Task.WhenAll(Task.Run(() => db.Main.WGClaimAccount(user)), Task.Run(() => db.Side.WGClaimAccount(user)));
            Assert.That(claims.Count(c => c.Held), Is.EqualTo(1), "Both asked at once.");
            Assert.That(claims.Single(c => !c.Held).Holder, Is.EqualTo(claims[0].Held ? "main" : "side"), "The other one is told who has it.");
        }

        var ada = await db.Account(100);
        Assert.That((await db.Main.WGClaimAccount(ada)).Held);
        Assert.That((await db.Main.WGClaimAccount(ada)).Held, "Its own is its own.");
        await db.Side.WGReleaseAccount(ada);
        Assert.That((await db.Side.WGClaimAccount(ada)).Held, Is.False, "Nobody lets go of another's.");
        await db.Main.WGReleaseAccount(ada);
        Assert.That((await db.Side.WGClaimAccount(ada)).Held);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ACrashedServerLosesItsAccountsAndItsLateSaves()
    {
        await using var pair = await PoolManager.GetServerClient();
        await using var db = await SideDatabase.Create(pair.Server);
        var user = await db.Account(1000);
        await db.Main.WGClaimAccount(user);
        var stale = await SideDatabase.Load(db.Main, user);

        // The next run of a crashed server waits like anyone else, and so does one started twice by mistake.
        var next = await db.Open("main", WGSideRole.Main, register: false);
        Assert.That(await next.WGRegisterSide(), Is.False);
        Assert.That((await db.Side.WGClaimAccount(user)).Held, Is.False);

        await db.Crash(db.Main);
        Assert.That((await db.Side.WGClaimAccount(user)).Held);
        var here = await SideDatabase.Load(db.Side, user);
        await db.Side.SaveCharacterSlotAsync(user, here.WithBankBalance(400), 0);

        // It was only slow. What it still has in memory must not win.
        Assert.ThrowsAsync<WGLeaseLostException>(() => db.Main.SaveCharacterSlotAsync(user, stale.WithBankBalance(5000), 0));
        Assert.ThrowsAsync<WGLeaseLostException>(() => db.Main.SaveCharacterSlotAsync(user, null, 0));
        Assert.That(await db.Bank(), Is.EqualTo(400));
        Assert.That((await db.Main.WGBeatSide()).Held, Is.Empty, "It finds out when it next looks.");

        await db.Crash(db.Main);
        Assert.That(await next.WGRegisterSide(), Is.True);
        Assert.That((await db.Main.WGBeatSide()).Registered, Is.False);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ASaveNeedsTheAccountAlsoWhenNobodyHoldsIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        await using var db = await SideDatabase.Create(pair.Server);
        var user = await db.Account(1000);
        await db.Main.WGClaimAccount(user);
        var stale = await SideDatabase.Load(db.Main, user);
        await db.Main.WGReleaseAccount(user);
        Assert.ThrowsAsync<WGLeaseLostException>(() => db.Main.SaveCharacterSlotAsync(user, stale.WithBankBalance(1), 0));
        Assert.That(await db.Bank(), Is.EqualTo(1000));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ASideServerTakesNobodyWithoutAMainServer()
    {
        await using var pair = await PoolManager.GetServerClient();
        await using var db = await SideDatabase.Create(pair.Server);
        var user = await db.Account(1000);
        Assert.That(await db.Main.WGForgetSide("main"), Is.False, "It counts as running.");
        await db.Side.WGClaimAccount(user);
        var profile = await SideDatabase.Load(db.Side, user);
        await db.Main.WGLeaveSide();
        Assert.That(await db.Main.WGForgetSide("main"), Is.True);
        Assert.That(await db.Main.WGForgetSide("main"), Is.True, "Nothing left to forget.");
        Assert.ThrowsAsync<WGLeaseLostException>(() => db.Side.SaveCharacterSlotAsync(user, profile.WithBankBalance(5), 0), "The main server no longer looks at leases.");
        var claim = await db.Side.WGClaimAccount(user);
        Assert.That(claim, Is.EqualTo(new WGLeaseClaim(false, NoMain: true)));
        Assert.That((await db.Side.WGBeatSide()).HasMain, Is.False);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ACleanStopLetsEverythingGo()
    {
        await using var pair = await PoolManager.GetServerClient();
        await using var db = await SideDatabase.Create(pair.Server);
        var user = await db.Account(1000);
        await db.Main.WGClaimAccount(user);
        await db.Main.WGLeaveSide();
        Assert.That((await db.Side.WGClaimAccount(user)).Held);
        Assert.That(await (await db.Open("main", WGSideRole.Main, register: false)).WGRegisterSide(), Is.True);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MailIsPaidOnce()
    {
        await using var pair = await PoolManager.GetServerClient();
        await using var db = await SideDatabase.Create(pair.Server);
        var user = await db.Account(1000);
        await db.Side.WGClaimAccount(user);
        for (var i = 0; i < 5; i++)
            Assert.That(await db.Main.WGSendMail(user, 0, "Ada Lark", 100, 3, "Wage"), Is.True);
        Assert.That(await db.Main.WGSendMail(user, 0, "Somebody Else", 100, 3, ""), Is.False, "Another character is in the slot.");

        Assert.ThrowsAsync<WGLeaseLostException>(() => db.Main.WGPayMail(user), "Only who holds the account pays.");
        Assert.That(await db.Side.WGAccountsWithMail(), Is.EqualTo(new[] { user.UserId }));
        Assert.That(await db.Main.WGAccountsWithMail(), Is.Empty);

        Assert.That(await db.Side.WGPayMail(user, new Dictionary<int, int> { [0] = 7 }), Is.Empty, "A balance that is still being saved waits.");
        var paid = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Task.Run(() => db.Side.WGPayMail(user))));
        Assert.That(paid.Sum(p => p.Sum(m => m.Amount)), Is.EqualTo(500));
        Assert.That(await db.Bank(), Is.EqualTo(1500));
        Assert.That(await db.Mail(), Is.Zero);
        Assert.That(await db.Total(), Is.Zero, "It is the main server's doing.");
        Assert.That(await db.Number($"SELECT COUNT(*) FROM wolfgate_bank_ledger WHERE server_id = {db.Main.WGSide!.ServerId} AND note = 'Wage'"), Is.EqualTo(5));
        Assert.That(await db.Number("SELECT MAX(balance_after) FROM wolfgate_bank_ledger"), Is.EqualTo(1500));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MailThatWouldOverflowWaitsAndSideMailCountsForTheSideServer()
    {
        await using var pair = await PoolManager.GetServerClient();
        await using var db = await SideDatabase.Create(pair.Server);
        var user = await db.Account(int.MaxValue - 50);
        await db.Main.WGClaimAccount(user);
        await db.Side.WGSendMail(user, 0, "Ada Lark", 100, 0, "");
        await db.Side.WGSendMail(user, 0, "Ada Lark", 30, 0, "");
        Assert.That((await db.Main.WGPayMail(user)).Single().Amount, Is.EqualTo(30));
        Assert.That(await db.Bank(), Is.EqualTo(int.MaxValue - 20));
        Assert.That(await db.Mail(), Is.EqualTo(100));
        Assert.That(await db.Total(), Is.EqualTo(30));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MailGoesWithADeletedCharacter()
    {
        await using var pair = await PoolManager.GetServerClient();
        await using var db = await SideDatabase.Create(pair.Server);
        var user = await db.Account(1000);
        await db.Main.WGClaimAccount(user);
        await db.Main.SaveCharacterSlotAsync(user, await SideDatabase.Load(db.Main, user), 1);
        await db.Side.WGSendMail(user, 1, "Ada Lark", 100, 0, "");
        await db.Main.SaveCharacterSlotAsync(user, null, 1);
        // The next character in the slot is somebody else.
        await db.Main.SaveCharacterSlotAsync(user, await SideDatabase.Load(db.Main, user), 1);
        Assert.That(await db.Main.WGPayMail(user), Is.Empty);
        Assert.That(await db.Mail(), Is.Zero);
        Assert.That(await db.Bank(1), Is.EqualTo(1000));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task APaymentReachesWhoeverIsOnTheOtherServer()
    {
        await using var pair = await PoolManager.GetServerClient();
        await using var db = await SideDatabase.Create(pair.Server);
        var payer = await db.Account(1000);
        var paid = await db.Account(10);
        await db.Main.WGClaimAccount(payer);
        await db.Side.WGClaimAccount(paid);

        WGVgPayment[] Bill() => new[] { new WGVgPayment(payer, 0, -300, 1000), new WGVgPayment(paid, 0, 300, null) };
        var bill = Bill();
        await db.Main.SaveViperPaymentAsync(bill);
        Assert.That(bill.Select(p => p.Mailed), Is.EqualTo(new[] { false, true }));
        Assert.That(await db.Number("SELECT SUM(bank_balance) FROM profile"), Is.EqualTo(710));
        Assert.That(await db.Mail(), Is.EqualTo(300));

        // Nothing is taken from somebody on the other server, and then nothing is paid either.
        Assert.ThrowsAsync<WGLeaseLostException>(() => db.Main.SaveViperPaymentAsync(
            new[] { new WGVgPayment(paid, 0, -5, null), new WGVgPayment(payer, 0, 5, 700) }));
        Assert.That(await db.Number("SELECT SUM(bank_balance) FROM profile"), Is.EqualTo(710));

        // Someone who is nowhere is paid at once, and their account is free again.
        await db.Side.WGPayMail(paid);
        await db.Side.WGReleaseAccount(paid);
        await db.Main.SaveViperPaymentAsync(new[] { new WGVgPayment(payer, 0, -300, 700), new WGVgPayment(paid, 0, 300, null) });
        Assert.That(await db.Number("SELECT SUM(bank_balance) FROM profile"), Is.EqualTo(1010));
        Assert.That(await db.Mail(), Is.Zero);
        Assert.That((await db.Side.WGClaimAccount(paid)).Held);
        await pair.CleanReturnAsync();
    }

    /// <summary>Money that costs nothing here must not turn into bank money on the other server.</summary>
    [TestCase(WGPurse.None)]
    [TestCase(WGPurse.Wallet)]
    public async Task OnlyBankMoneyIsSent(WGPurse purse)
    {
        await using var pair = await PoolManager.GetServerClient();
        await using var db = await SideDatabase.Create(pair.Server, purse);
        var payer = await db.Account(1000);
        var paid = await db.Account(10);
        await db.Side.WGClaimAccount(payer);
        await db.Main.WGClaimAccount(paid);
        var has = (await SideDatabase.Load(db.Side, payer)).BankBalance;
        await db.Side.SaveViperPaymentAsync(new[] { new WGVgPayment(payer, 0, -300, has), new WGVgPayment(paid, 0, 300, null) });
        Assert.ThrowsAsync<WGLeaseLostException>(() => db.Side.WGSendMail(paid, 0, "Ada Lark", 300, 0, ""));
        Assert.That(await db.Mail(), Is.Zero);
        Assert.That(await db.Number("SELECT SUM(bank_balance) FROM profile"), Is.EqualTo(1010));
        await pair.CleanReturnAsync();
    }

    /// <summary>Both servers earn and spend for one player who goes back and forth, while the main server sends mail.</summary>
    [Test]
    public async Task NoCreditIsLostOrMadeInAScramble()
    {
        await using var pair = await PoolManager.GetServerClient();
        await using var db = await SideDatabase.Create(pair.Server);
        var user = await db.Account(100_000);
        long expected = 100_000;
        long side = 0;
        var sent = 0;

        async Task Play(ServerDbBase server, int seed)
        {
            var random = new Random(seed);
            for (var visit = 0; visit < 12; visit++)
            {
                while (!(await server.WGClaimAccount(user)).Held)
                    await Task.Delay(1);
                await server.WGPayMail(user);
                var profile = await SideDatabase.Load(server, user);
                for (var i = 0; i < 3; i++)
                {
                    var change = random.Next(-500, 501);
                    profile = profile.WithBankBalance(profile.BankBalance + change);
                    await server.SaveCharacterSlotAsync(user, profile, 0);
                    System.Threading.Interlocked.Add(ref expected, change);
                    if (server.WGSide!.IsSide)
                        System.Threading.Interlocked.Add(ref side, change);
                }

                await server.WGReleaseAccount(user);
            }
        }

        async Task Send()
        {
            for (var i = 0; i < 20; i++)
            {
                await db.Main.WGSendMail(user, 0, "Ada Lark", 7, 0, "");
                sent += 7;
                await Task.Delay(1);
            }
        }

        await Task.WhenAll(Task.Run(() => Play(db.Main, 1)), Task.Run(() => Play(db.Side, 2)), Task.Run(Send));
        Assert.That(await db.Bank() + await db.Mail(), Is.EqualTo(expected + sent));
        Assert.That(await db.Total(), Is.EqualTo(side));
        await pair.CleanReturnAsync();
    }

    /// <summary>A server that was cut off sends the play time it has in memory when it is back.</summary>
    [Test]
    public async Task LatePlayTimeAndSelectionAreLeftOut()
    {
        await using var pair = await PoolManager.GetServerClient();
        await using var db = await SideDatabase.Create(pair.Server);
        var (user, still) = (await db.Account(1000), await db.Account(1000));
        await db.Main.WGClaimAccount(user);
        await db.Main.WGClaimAccount(still);
        PlayTimeUpdate[] Played(int hours) => [new(user, "Overall", TimeSpan.FromHours(hours)), new(still, "Overall", TimeSpan.FromHours(hours))];
        await db.Main.UpdatePlayTimes(Played(5));

        await db.Crash(db.Main);
        Assert.That((await db.Side.WGClaimAccount(user)).Held);
        await db.Side.UpdatePlayTimes([new(user, "Overall", TimeSpan.FromHours(9))]);
        await db.Main.UpdatePlayTimes(Played(6));
        await db.Main.SaveSelectedCharacterIndexAsync(user, 3);
        Assert.That((await db.Main.GetPlayTimes(user.UserId, default)).Single().TimeSpent, Is.EqualTo(TimeSpan.FromHours(9)));
        Assert.That((await db.Main.GetPlayTimes(still.UserId, default)).Single().TimeSpent, Is.EqualTo(TimeSpan.FromHours(6)), "This one it still holds.");
        Assert.That((await db.Main.GetPlayerPreferencesAsync(user))!.SelectedCharacterIndex, Is.Zero);

        // Nor once nobody holds it.
        await db.Side.WGReleaseAccount(user);
        await db.Main.UpdatePlayTimes(Played(7));
        Assert.That((await db.Main.GetPlayTimes(user.UserId, default)).Single().TimeSpent, Is.EqualTo(TimeSpan.FromHours(9)));
        await pair.CleanReturnAsync();
    }

    /// <summary>The main server takes an augment off somebody on the side server, whose own saves neither undo it nor are undone.</summary>
    [Test]
    public async Task HardwareIsWrittenPastASideServersLease()
    {
        await using var pair = await PoolManager.GetServerClient();
        await using var db = await SideDatabase.Create(pair.Server);
        var user = await db.Account(1000);
        await db.Main.WGClaimAccount(user);
        var owner = (await SideDatabase.Load(db.Main, user)).WithBioAugments("", 40, 30);
        await db.Main.SaveCharacterSlotAsync(user, owner, 0);
        var stripped = owner.WithBioAugments("", 0, 0).WithBankBalance(5).WithAge(77);
        Assert.That(await db.Main.WGSaveHardware(user, 0, stripped), Is.False, "Its own account is saved as a whole.");
        await db.Main.WGReleaseAccount(user);
        Assert.That(await db.Main.WGHeldBySide(user), Is.False);

        await db.Side.WGClaimAccount(user);
        var there = await SideDatabase.Load(db.Side, user);
        Assert.That(await db.Main.WGHeldBySide(user), Is.True);
        Assert.That(await db.Main.WGSaveHardware(user, 0, stripped), Is.True);
        await db.Side.SaveCharacterSlotAsync(user, there.WithBankBalance(900), 0);
        var after = await SideDatabase.Load(db.Main, user);
        Assert.That((after.BankedGoo, after.BankedIchor), Is.EqualTo((0, 0)));
        Assert.That((after.BankBalance, after.Age), Is.EqualTo((900, owner.Age)), "Nothing else of it was the main server's to write.");
        Assert.That((await db.Side.WGClaimAccount(user)).Held, "The lease stayed where it was.");
        await pair.CleanReturnAsync();
    }
}
