using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server._WG.Savings;
using Content.Server._WG.SideServer;
using Content.Shared._WG.SideServer;
using Content.Shared.Preferences;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Robust.Shared.Network;

namespace Content.Server.Database;

/// <summary>What came of asking for an account. <see cref="Holder"/> names the server that has it, if another one does.</summary>
public readonly record struct WGLeaseClaim(bool Held, string? Holder = null, bool NoMain = false);

/// <summary>What a server finds when it renews its sign of life.</summary>
public sealed record WGSideBeat(bool Registered, bool HasMain, HashSet<Guid> Held);

/// <summary>Money from the other server that was paid into a bank.</summary>
public readonly record struct WGPaidMail(int Slot, int Amount, int Balance, int Kind, string Note);

/// <summary>Money that waits to be paid into the bank of the character in a slot.</summary>
public readonly record struct WGWaitingMail(int Id, int Slot, int Amount);

/// <remarks>
/// Every time that decides something is the database's own: it is written as DateTime.UtcNow inside a query, which both
/// providers turn into the database's clock.
/// </remarks>
public abstract partial class ServerDbBase
{
    /// <summary>Who this server is among those that share the database. Null when it has it to itself, and nothing here applies.</summary>
    public volatile WGSideIdentity? WGSide;

    // ---------- Who is at work ----------

    /// <summary>
    /// Puts this run down as its server's. False while another run of a server by the same name is still at work, or
    /// counts as such because it crashed a moment ago.
    /// </summary>
    public async Task<bool> WGRegisterSide(CancellationToken cancel = default)
    {
        if (WGSide is not { } side)
            return false;

        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;
        var (id, role, instance, lapse) = (side.ServerId, (int) side.Role, side.Instance, (double) side.Lapse);
        await ctx.Database.ExecuteSqlAsync($"INSERT INTO wolfgate_side_server (server_id, role, instance) VALUES ({id}, {role}, {instance}) ON CONFLICT (server_id) DO NOTHING", cancel);
        return await ctx.WolfgateSideServer
            .Where(s => s.ServerId == id && (s.Instance == instance || s.AliveUntil == null || s.AliveUntil < DateTime.UtcNow))
            .ExecuteUpdateAsync(set => set
                .SetProperty(s => s.Role, role)
                .SetProperty(s => s.Instance, instance)
                .SetProperty(s => s.AliveUntil, s => DateTime.UtcNow.AddSeconds(lapse)), cancel) == 1;
    }

    /// <summary>Renews the sign of life, and says which accounts are still held.</summary>
    public async Task<WGSideBeat> WGBeatSide(CancellationToken cancel = default)
    {
        var side = WGSide ?? throw new InvalidOperationException("This server shares its database with nobody.");
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;
        var (id, instance, lapse) = (side.ServerId, side.Instance, (double) side.Lapse);
        var registered = await ctx.WolfgateSideServer
            .Where(s => s.ServerId == id && s.Instance == instance)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.AliveUntil, s => DateTime.UtcNow.AddSeconds(lapse)), cancel) == 1;
        var hasMain = !side.IsSide || await ctx.WolfgateSideServer.AnyAsync(s => s.Role == (int) WGSideRole.Main, cancel);
        var held = await ctx.WolfgateAccountLease.Where(l => l.Instance == instance).Select(l => l.UserId).ToListAsync(cancel);
        return new WGSideBeat(registered, hasMain, held.ToHashSet());
    }

    /// <summary>Lets go of every account and of the sign of life, at a clean stop.</summary>
    public async Task WGLeaveSide(CancellationToken cancel = default)
    {
        if (WGSide is not { } side)
            return;

        await using var db = await GetDb(cancel);
        var instance = side.Instance;
        await db.DbContext.WolfgateAccountLease.Where(l => l.Instance == instance).ExecuteDeleteAsync(cancel);
        await db.DbContext.WolfgateSideServer.Where(s => s.Instance == instance)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.AliveUntil, (DateTime?) null), cancel);
    }

    /// <summary>
    /// Takes a server that has its database to itself off the list, so a side server sees that nobody shares with it. All
    /// leases go with it: what a side server still saves is refused, as this server no longer looks at them.
    /// </summary>
    /// <returns>False while a run by that name counts as at work.</returns>
    public async Task<bool> WGForgetSide(string serverName, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;
        await using var tx = await ctx.Database.BeginTransactionAsync(cancel);
        var own = ctx.WolfgateSideServer.Where(s => ctx.Server.Any(n => n.Id == s.ServerId && n.Name == serverName));
        if (await own.Where(s => s.AliveUntil == null || s.AliveUntil < DateTime.UtcNow).ExecuteDeleteAsync(cancel) == 0)
            return !await own.AnyAsync(cancel);

        await ctx.WolfgateAccountLease.ExecuteDeleteAsync(cancel);
        await tx.CommitAsync(cancel);
        return true;
    }

    // ---------- Who holds an account ----------

    /// <summary>
    /// Takes an account for this server, unless another server that is still at work holds it. A side server takes none
    /// while the main server isn't known to share the database: it would not know of the lease.
    /// </summary>
    /// <param name="moving">Whether the player is here and waits for it. The server that holds it is then told so.</param>
    public async Task<WGLeaseClaim> WGClaimAccount(NetUserId user, CancellationToken cancel = default, bool moving = false)
    {
        var side = WGSide ?? throw new InvalidOperationException("This server shares its database with nobody.");
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;
        if (side.IsSide && !await ctx.WolfgateSideServer.AnyAsync(s => s.Role == (int) WGSideRole.Main, cancel))
            return new WGLeaseClaim(false, NoMain: true);

        await using var tx = await ctx.Database.BeginTransactionAsync(cancel);
        await WGInsertLease(ctx, side, user, cancel);
        if (await WGTakeLease(ctx, side, user, cancel))
        {
            await tx.CommitAsync(cancel);
            return new WGLeaseClaim(true);
        }

        var holder = await ctx.WolfgateAccountLease
            .Where(l => l.UserId == user.UserId)
            .Select(l => ctx.Server.Where(s => s.Id == l.ServerId).Select(s => s.Name).FirstOrDefault())
            .FirstOrDefaultAsync(cancel);
        if (moving)
        {
            var id = user.UserId;
            await ctx.WolfgateAccountLease.Where(l => l.UserId == id)
                .ExecuteUpdateAsync(set => set.SetProperty(l => l.Wanted, l => DateTime.UtcNow), cancel);
            await tx.CommitAsync(cancel);
        }

        return new WGLeaseClaim(false, holder ?? "?");
    }

    /// <summary>Whether the player of an account this server holds waits for it on another server now.</summary>
    public async Task<bool> WGWantedElsewhere(NetUserId user)
    {
        if (WGSide is not { } side)
            return false;

        await using var db = await GetDb();
        var (id, instance) = (user.UserId, side.Instance);
        return await db.DbContext.WolfgateAccountLease
            .AnyAsync(l => l.UserId == id && l.Instance == instance && l.Wanted != null && l.Wanted >= DateTime.UtcNow.AddSeconds(-15));
    }

    /// <summary>Lets an account go. The caller has seen its last save through.</summary>
    public async Task WGReleaseAccount(NetUserId user, CancellationToken cancel = default)
    {
        if (WGSide is not { } side)
            return;

        await using var db = await GetDb(cancel);
        var (id, instance) = (user.UserId, side.Instance);
        await db.DbContext.WolfgateAccountLease.Where(l => l.UserId == id && l.Instance == instance).ExecuteDeleteAsync(cancel);
    }

    /// <summary>True if there was no lease and this server has it now.</summary>
    private static async Task<bool> WGInsertLease(ServerDbContext ctx, WGSideIdentity side, NetUserId user, CancellationToken cancel = default)
    {
        var (id, since) = (user.UserId, DateTime.UtcNow);
        return await ctx.Database.ExecuteSqlAsync($"INSERT INTO wolfgate_account_lease (user_id, server_id, instance, since) VALUES ({id}, {side.ServerId}, {side.Instance}, {since}) ON CONFLICT (user_id) DO NOTHING", cancel) == 1;
    }

    /// <summary>
    /// Takes over a lease that is this run's already or whose holder is gone. True if it is this server's; the row then
    /// stays locked until the transaction ends.
    /// </summary>
    private static async Task<bool> WGTakeLease(ServerDbContext ctx, WGSideIdentity side, NetUserId user, CancellationToken cancel = default)
    {
        var (id, server, instance) = (user.UserId, side.ServerId, side.Instance);
        return await ctx.WolfgateAccountLease
            .Where(l => l.UserId == id && (l.Instance == instance
                || !ctx.WolfgateSideServer.Any(s => s.Instance == l.Instance && s.AliveUntil != null && s.AliveUntil >= DateTime.UtcNow)))
            .ExecuteUpdateAsync(set => set.SetProperty(l => l.Instance, instance).SetProperty(l => l.ServerId, server)
                .SetProperty(l => l.Wanted, (DateTime?) null), cancel) == 1;
    }

    /// <summary>The transaction that keeps accounts with this server while something is written. Empty on a server on its own.</summary>
    private sealed class WGHold(IDbContextTransaction? tx, HashSet<NetUserId>? elsewhere = null, Func<Task>? before = null) : IAsyncDisposable
    {
        public bool Elsewhere(NetUserId user) => elsewhere?.Contains(user) == true;

        public async Task Commit()
        {
            if (tx == null)
                return;

            if (before != null)
                await before();
            await tx.CommitAsync();
        }

        public ValueTask DisposeAsync() => tx?.DisposeAsync() ?? ValueTask.CompletedTask;
    }

    /// <summary>
    /// For a save that writes a whole character: the account must be this server's, and stays so until the save is done.
    /// A save that comes late, when the account has gone, throws instead of putting old figures over new ones.
    /// </summary>
    private async Task<WGHold> WGRequireLease(ServerDbContext ctx, NetUserId user)
    {
        if (WGSide is not { } side)
            return new WGHold(null);

        var tx = await ctx.Database.BeginTransactionAsync();
        var (id, server, instance) = (user.UserId, side.ServerId, side.Instance);
        if (await ctx.WolfgateAccountLease.Where(l => l.UserId == id && l.Instance == instance)
                .ExecuteUpdateAsync(set => set.SetProperty(l => l.ServerId, server)) == 1)
            return new WGHold(tx);

        await tx.DisposeAsync();
        throw new WGLeaseLostException($"This server doesn't hold the account of {user}, so its characters were not saved.");
    }

    /// <summary>
    /// For a write that covers several accounts: keeps those this server has until it is done, and tells which it hasn't.
    /// Nothing is taken, as what this server has in memory of an account that is free may be older than what is stored.
    /// </summary>
    private async Task<WGHold> WGKeepLeases(ServerDbContext ctx, IEnumerable<NetUserId> users)
    {
        if (WGSide is not { } side)
            return new WGHold(null);

        var tx = await ctx.Database.BeginTransactionAsync();
        try
        {
            var elsewhere = new HashSet<NetUserId>();
            var (server, instance) = (side.ServerId, side.Instance);
            // In the same order as payments.
            foreach (var user in users.Distinct().OrderBy(u => u.UserId))
            {
                var id = user.UserId;
                if (await ctx.WolfgateAccountLease.Where(l => l.UserId == id && l.Instance == instance)
                        .ExecuteUpdateAsync(set => set.SetProperty(l => l.ServerId, server)) != 1)
                    elsewhere.Add(user);
            }

            return new WGHold(tx, elsewhere);
        }
        catch
        {
            await tx.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// For a payment that reads and changes balances in one transaction: takes each account that is free for as long as
    /// it lasts, and tells which are with another server.
    /// </summary>
    private async Task<WGHold> WGHoldForPayment(ServerDbContext ctx, IEnumerable<NetUserId> users)
    {
        if (WGSide is not { } side)
            return new WGHold(null);

        var tx = await ctx.Database.BeginTransactionAsync();
        try
        {
            var elsewhere = new HashSet<NetUserId>();
            var borrowed = new List<Guid>();
            // In one order everywhere, so two payments can't wait for each other.
            foreach (var user in users.Distinct().OrderBy(u => u.UserId))
            {
                var added = await WGInsertLease(ctx, side, user);
                if (added)
                    borrowed.Add(user.UserId);
                else if (!await WGTakeLease(ctx, side, user))
                    elsewhere.Add(user);
            }

            return new WGHold(tx, elsewhere, async () =>
            {
                if (borrowed.Count > 0)
                    await ctx.WolfgateAccountLease.Where(l => borrowed.Contains(l.UserId)).ExecuteDeleteAsync();
            });
        }
        catch
        {
            await tx.DisposeAsync();
            throw;
        }
    }

    // ---------- Which money ----------

    /// <summary>Gives loaded characters the balance of the money used this round. The bank is what they were read with.</summary>
    private async Task WGReadPurses(ServerDbContext ctx, Preference prefs, Dictionary<int, ICharacterProfile> profiles, CancellationToken cancel)
    {
        if (WGSide is not { Purse: not WGPurse.Bank and var purse } side)
            return;

        var ids = prefs.Profiles.Select(p => p.Id).ToList();
        var wallets = purse == WGPurse.Wallet
            ? await ctx.WolfgateSideWallet.AsNoTracking()
                .Where(w => w.ServerId == side.ServerId && ids.Contains(w.ProfileId))
                .ToDictionaryAsync(w => w.ProfileId, w => w.Balance, cancel)
            : new Dictionary<int, int>();
        foreach (var row in prefs.Profiles)
        {
            if (profiles[row.Slot] is HumanoidCharacterProfile profile)
                profiles[row.Slot] = profile.WithPurse(purse, purse == WGPurse.None ? WGPurseRules.Plenty : wallets.GetValueOrDefault(row.Id, side.WalletStart));
        }
    }

    /// <summary>What waits for the characters of an account.</summary>
    public async Task<List<WGWaitingMail>> WGMailFor(NetUserId user, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var id = user.UserId;
        return await db.DbContext.WolfgateSideMail
            .Where(m => m.Profile.Preference.UserId == id)
            .Select(m => new WGWaitingMail(m.Id, m.Profile.Slot, m.Amount))
            .ToListAsync(cancel);
    }

    /// <summary>A character's balance in the money used this round.</summary>
    private async Task<int> WGBalance(ServerDbContext ctx, Profile profile)
    {
        if (WGSide is not { Purse: not WGPurse.Bank and var purse } side)
            return profile.BankBalance;

        return purse == WGPurse.None
            ? WGPurseRules.Plenty
            : (await ctx.WolfgateSideWallet.FindAsync(side.ServerId, profile.Id))?.Balance ?? side.WalletStart;
    }

    private async Task WGSetBalance(ServerDbContext ctx, Profile profile, int balance)
    {
        var before = profile.BankBalance;
        await WGStoreBalance(ctx, profile, WGSide?.Purse ?? WGPurse.Bank, balance, before);
    }

    /// <summary>
    /// Writes a balance to its purse. What a side server changes in a bank is also added to its total for the character,
    /// in the same save, so a rollback can tell its share from the main server's to the last credit.
    /// </summary>
    /// <param name="stored">What the bank holds, or null for a character that isn't stored yet.</param>
    private async Task WGStoreBalance(ServerDbContext ctx, Profile profile, WGPurse purse, int balance, int? stored)
    {
        if (purse == WGPurse.Bank)
        {
            profile.BankBalance = balance;
            if (stored is { } before && before != balance && WGSide is { IsSide: true } own)
                await WGAddTotal(ctx, own.ServerId, profile.Id, (long) balance - before);
            return;
        }

        profile.BankBalance = stored ?? HumanoidCharacterProfile.DefaultBalance;
        if (purse != WGPurse.Wallet || WGSide is not { } side)
            return;

        var wallet = stored == null ? null : await ctx.WolfgateSideWallet.FindAsync(side.ServerId, profile.Id);
        if (wallet == null)
            ctx.WolfgateSideWallet.Add(new WolfgateSideWallet { ServerId = side.ServerId, Profile = profile, Balance = balance });
        else
            wallet.Balance = balance;
    }

    private static async Task WGAddTotal(ServerDbContext ctx, int server, int profile, long amount)
    {
        if (await ctx.WolfgateSideTotal.FindAsync(server, profile) is { } total)
            total.Total += amount;
        else
            ctx.WolfgateSideTotal.Add(new WolfgateSideTotal { ServerId = server, ProfileId = profile, Total = amount });
    }

    // ---------- What a side server leaves alone ----------

    /// <summary>What a stored character has of value, before a save goes over it.</summary>
    private sealed record WGStoredValue(int Balance, string Augments, string Unlocks, string[] Flags, List<ProfileComponent> Components, List<ProfileItem> Items)
    {
        public static WGStoredValue? Of(Profile? row)
        {
            return row == null
                ? null
                : new WGStoredValue(row.BankBalance, row.Augments, row.AugmentUnlocks, row.Flags.ToArray(), row.Components.ToList(), row.Items.ToList());
        }
    }

    /// <summary>
    /// Finishes a character's row before it is saved: the balance goes to the purse it was read from, and on a side
    /// server everything else of value stays as it is stored.
    /// </summary>
    private async Task WGSettleSave(ServerDbContext ctx, HumanoidCharacterProfile saved, Profile row, WGStoredValue? before)
    {
        if (WGSide is not { } side)
            return;

        if (side.IsSide)
        {
            // A new character is as the main server would make it.
            row.Augments = before?.Augments ?? "";
            row.AugmentUnlocks = before?.Unlocks ?? "";
            row.Flags = before?.Flags ?? new[] { WGStartingMoney.Mark() };
            // The very rows that were read, before the context looks at them again, so nothing is deleted or added.
            row.Components.Clear();
            row.Components.AddRange(before?.Components ?? new List<ProfileComponent>());
            row.Items.Clear();
            row.Items.AddRange(before?.Items ?? new List<ProfileItem>());
        }

        await WGStoreBalance(ctx, row, saved.Purse, saved.BankBalance, before?.Balance);
    }

    /// <summary>A deleted character takes its bank, items and company seat along.</summary>
    private void WGRefuseDeletion()
    {
        if (WGSide is { IsSide: true })
            throw new WGSideRefusedException("A side server may not delete characters.");
    }

    /// <summary>
    /// Whether a side server holds an account. The main server may then still write the character's augments and cyborg
    /// modules, which no side server does.
    /// </summary>
    public async Task<bool> WGHeldBySide(NetUserId user)
    {
        if (WGSide is not { IsSide: false } side)
            return false;

        await using var db = await GetDb();
        return await WGSideLease(db.DbContext, side, user).AnyAsync();
    }

    private static IQueryable<WolfgateAccountLease> WGSideLease(ServerDbContext ctx, WGSideIdentity side, NetUserId user)
    {
        var (id, instance) = (user.UserId, side.Instance);
        return ctx.WolfgateAccountLease.Where(l => l.UserId == id && l.Instance != instance
            && ctx.WolfgateSideServer.Any(s => s.Instance == l.Instance && s.Role == (int) WGSideRole.Side));
    }

    /// <summary>
    /// Writes the augments and cyborg modules of a character whose account a side server holds, and nothing else of it.
    /// The lease stays where it is and can't move until this is done.
    /// </summary>
    /// <returns>False if no side server holds the account any more, so nothing was written.</returns>
    public async Task<bool> WGSaveHardware(NetUserId user, int slot, HumanoidCharacterProfile changed)
    {
        if (WGSide is not { IsSide: false } side)
            return false;

        await using var db = await GetDb();
        var ctx = db.DbContext;
        await using var tx = await ctx.Database.BeginTransactionAsync();
        if (await WGSideLease(ctx, side, user).ExecuteUpdateAsync(set => set.SetProperty(l => l.Since, l => l.Since)) != 1)
            return false;

        var id = user.UserId;
        var row = ConvertProfiles(changed, slot);
        var (augments, unlocks) = (row.Augments, row.AugmentUnlocks);
        await ctx.Profile.Where(p => p.Preference.UserId == id && p.Slot == slot)
            .ExecuteUpdateAsync(set => set.SetProperty(p => p.Augments, augments).SetProperty(p => p.AugmentUnlocks, unlocks));
        await tx.CommitAsync();
        return true;
    }

    // ---------- Money for somebody on the other server ----------

    /// <remarks>Mail is paid into a bank, so only bank money is sent. Any other would become real on the way.</remarks>
    private void WGAddMail(ServerDbContext ctx, Profile profile, int amount, int kind, string note)
    {
        if (WGSide is not { Purse: WGPurse.Bank } side)
            throw new WGLeaseLostException("Another server holds the account, and this one has no bank money to send.");

        ctx.WolfgateSideMail.Add(new WolfgateSideMail
        {
            Profile = profile,
            ServerId = side.ServerId,
            FromSide = side.IsSide,
            Amount = amount,
            Kind = kind,
            Note = note.Length > 128 ? note[..128] : note,
            Time = DateTime.UtcNow,
        });
    }

    /// <summary>Sends money to a character whose account another server holds. False when there is no such character.</summary>
    public async Task<bool> WGSendMail(NetUserId user, int slot, string name, int amount, int kind, string note)
    {
        if (amount <= 0)
            throw new ArgumentOutOfRangeException(nameof(amount));

        await using var db = await GetDb();
        var id = user.UserId;
        var profile = await db.DbContext.Profile.SingleOrDefaultAsync(p => p.Preference.UserId == id && p.Slot == slot);
        if (profile == null || profile.CharacterName != name)
            return false;

        WGAddMail(db.DbContext, profile, amount, kind, note);
        await db.DbContext.SaveChangesAsync();
        return true;
    }

    /// <summary>The held accounts that have money waiting.</summary>
    public async Task<List<Guid>> WGAccountsWithMail(CancellationToken cancel = default)
    {
        if (WGSide is not { Purse: WGPurse.Bank } side)
            return new List<Guid>();

        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;
        var instance = side.Instance;
        return await ctx.WolfgateSideMail
            .Select(m => m.Profile.Preference.UserId)
            .Where(u => ctx.WolfgateAccountLease.Any(l => l.UserId == u && l.Instance == instance))
            .Distinct()
            .ToListAsync(cancel);
    }

    /// <summary>
    /// Pays an account's waiting money into its banks: the balances, the ledger rows and the mail's removal are one save,
    /// under the lease, so it is paid once whoever asks. Mail that would overflow a bank keeps waiting.
    /// </summary>
    /// <param name="expected">The balances this server has in memory, by slot. A character whose bank differs is left for later.</param>
    public async Task<List<WGPaidMail>> WGPayMail(NetUserId user, IReadOnlyDictionary<int, int>? expected = null)
    {
        var paid = new List<WGPaidMail>();
        if (WGSide is not { Purse: WGPurse.Bank })
            return paid;

        await using var db = await GetDb();
        var ctx = db.DbContext;
        await using var hold = await WGRequireLease(ctx, user);
        var id = user.UserId;
        var mails = await ctx.WolfgateSideMail.Include(m => m.Profile)
            .Where(m => m.Profile.Preference.UserId == id)
            .OrderBy(m => m.Id)
            .ToListAsync();
        if (mails.Count == 0)
            return paid;

        var totals = new Dictionary<(int Server, int Profile), long>();
        foreach (var mail in mails)
        {
            var profile = mail.Profile;
            if (expected != null && !paid.Any(p => p.Slot == profile.Slot) && expected.GetValueOrDefault(profile.Slot, -1) != profile.BankBalance)
                continue;

            if (mail.Amount > int.MaxValue - profile.BankBalance)
                continue;

            profile.BankBalance += mail.Amount;
            // The payment is the sender's doing, so it counts there and not here.
            if (mail.FromSide)
                totals[(mail.ServerId, profile.Id)] = totals.GetValueOrDefault((mail.ServerId, profile.Id)) + mail.Amount;
            ctx.WolfgateBankLedger.Add(new WolfgateBankLedger
            {
                ProfileId = profile.Id,
                ServerId = mail.ServerId,
                Time = DateTime.UtcNow,
                Kind = mail.Kind,
                Amount = mail.Amount,
                BalanceAfter = profile.BankBalance,
                Note = mail.Note,
            });
            ctx.WolfgateSideMail.Remove(mail);
            paid.Add(new WGPaidMail(profile.Slot, mail.Amount, profile.BankBalance, mail.Kind, mail.Note));
        }

        foreach (var ((server, profile), amount) in totals)
            await WGAddTotal(ctx, server, profile, amount);

        await ctx.SaveChangesAsync();
        await hold.Commit();
        return paid;
    }
}
