using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server._NF.Bank;
using Content.Server._WG.ProfileSaves;
using Content.Server._WG.VgContracts;
using Content.Server.Chat.Managers;
using Content.Server.Database;
using Content.Server.Players.PlayTimeTracking;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.SideServer;
using Content.Shared.CCVar;
using Robust.Server.Player;
using Robust.Shared.Asynchronous;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._WG.SideServer;

/// <summary>
/// Shares this server's database with another game server. An account is held by one server at a time: it is taken before
/// the player's data is loaded and let go after the last save, so neither server saves old figures over the other's. A
/// server that has the database to itself does none of this.
/// </summary>
public sealed partial class WGSideServerManager
{
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private ServerDbEntryManager _entry = default!;
    [Dependency] private IServerPreferencesManager _prefs = default!;
    [Dependency] private PlayTimeTrackingManager _playTime = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private ITaskManager _tasks = default!;
    [Dependency] private ILogManager _log = default!;

    private static readonly TimeSpan AskAgain = TimeSpan.FromSeconds(1);

    /// <summary>How many times a waiting player's account is asked for between two messages to them.</summary>
    private const int TellEvery = 20;

    /// <summary>Longest a clean stop waits for the last saves before the accounts are let go.</summary>
    private static readonly TimeSpan StopWait = TimeSpan.FromSeconds(10);

    private ISawmill _sawmill = default!;
    private WGSideIdentity? _identity;
    private bool _ready;

    /// <summary>Whether what staff have set is in force. A side server has a wallet to start with, and that is one of them.</summary>
    private bool _settled;
    private readonly CancellationTokenSource _stopped = new();

    /// <summary>The accounts this server holds: how many things need each, and since when.</summary>
    private readonly Dictionary<NetUserId, (int Count, long Since)> _holds = new();

    /// <summary>Players whose stay is one of those things.</summary>
    private readonly HashSet<NetUserId> _here = new();

    /// <summary>Players whose account was lost and who are on their way out. What is in memory of them is not to be saved.</summary>
    private readonly HashSet<NetUserId> _lost = new();

    /// <summary>Taking and letting go of one account happen in the order they were asked for.</summary>
    private readonly WGUserWriteQueue _order = new();

    public WGSideRole Role { get; private set; }

    /// <summary>Whether the database is shared at all.</summary>
    public bool Active => Role != WGSideRole.Off;

    /// <summary>The number the database has for this server. Null before it is known, or where the database isn't shared.</summary>
    public int? ServerId => _identity?.ServerId;

    /// <summary>Whether the database has been told who this server is. Before that it can't say what concerns this one alone.</summary>
    public bool Known => !Active || _identity != null;

    /// <summary>
    /// Whether this is a side server, where nothing of value but money can be saved. Whatever takes money for something
    /// that is saved, or hands out something that was saved, asks this first.
    /// </summary>
    public bool IsSide => Role == WGSideRole.Side;

    /// <summary>The money used this round.</summary>
    public WGPurse Purse => _identity?.Purse ?? (IsSide ? WGPurse.None : WGPurse.Bank);

    /// <summary>What a new wallet holds.</summary>
    public int WalletStart => _identity?.WalletStart ?? 0;

    /// <summary>The role a setting names. Null for a word that is none.</summary>
    public static WGSideRole? RoleOf(string setting)
    {
        return setting.Trim().ToLowerInvariant() switch
        {
            "" or "off" => WGSideRole.Off,
            "main" => WGSideRole.Main,
            "side" => WGSideRole.Side,
            _ => null,
        };
    }

    public void Initialize()
    {
        _sawmill = _log.GetSawmill("side");
        var setting = _cfg.GetCVar(WGSideServerCVars.Role);
        // Guessing here could let two servers write the same accounts.
        Role = RoleOf(setting) ?? throw new InvalidOperationException($"{WGSideServerCVars.Role.Name} is \"{setting}\". It has to be off, main or side.");

        if (Active)
            _ = Start();
        // SQLite is never shared.
        else if (_cfg.GetCVar(CCVars.DatabaseEngine).Equals("postgres", StringComparison.OrdinalIgnoreCase))
            _ = LeaveList();
    }

    /// <summary>A server that no longer shares its database says so, and side servers then let nobody in.</summary>
    private async Task LeaveList()
    {
        var name = _cfg.GetCVar(CCVars.AdminLogsServerName);
        for (var tries = 0; !_stopped.IsCancellationRequested; tries++)
        {
            try
            {
                if (await _db.ForgetSide(name))
                    return;

                if (tries % 12 == 0)
                    _sawmill.Warning($"\"{name}\" is on the list of servers that share this database and counts as running, but this server has no {WGSideServerCVars.Role.Name}. If this goes on, two servers have the same {CCVars.AdminLogsServerName.Name}.");
            }
            catch (Exception e)
            {
                _sawmill.Error($"Could not check the list of servers that share this database: {e}");
            }

            await Task.Delay(AskAgain * 5);
        }
    }

    private async Task Start()
    {
        while (!_stopped.IsCancellationRequested)
        {
            try
            {
                if (_identity == null)
                {
                    var server = await _entry.ServerEntity;
                    var identity = new WGSideIdentity(Role, server.Id, Guid.NewGuid(), Math.Max(20, _cfg.GetCVar(WGSideServerCVars.Lapse)));
                    ReadPurse(identity);
                    _db.SetSide(identity);
                    _identity = identity;
                }

                if (await _db.RegisterSide())
                    break;

                _sawmill.Warning($"Another run of \"{_cfg.GetCVar(CCVars.AdminLogsServerName)}\" is on this database, or ended without a goodbye a moment ago. Nobody's characters load until it is gone. If it keeps saying this, two servers have the same {CCVars.AdminLogsServerName.Name}.");
            }
            catch (Exception e)
            {
                _sawmill.Error($"Could not register with the other servers on this database: {e}");
            }

            await Task.Delay(AskAgain * 5);
        }

        if (_stopped.IsCancellationRequested)
            return;

        _ready = true;
        _sawmill.Info($"Sharing the database as {Role}, server {_identity!.ServerId}, money: {Purse}.");
        // Not on the game's thread: a long freeze must not look like a crash to the other server.
        _ = Task.Run(Beat);
    }

    // ---------- Sign of life ----------

    private async Task Beat()
    {
        var pause = TimeSpan.FromSeconds(_identity!.Lapse / 4.0);
        while (!_stopped.IsCancellationRequested)
        {
            var asked = Stopwatch.GetTimestamp();
            try
            {
                var beat = await _db.BeatSide();
                var mail = await _db.AccountsWithMail();
                _tasks.RunOnMainThread(() => OnBeat(beat, asked, mail));
                // Its row was taken away, or another run has it. The first can be put right.
                if (!beat.Registered)
                    await _db.RegisterSide();
            }
            catch (Exception e)
            {
                _sawmill.Error($"Could not renew this server's hold on its accounts: {e}");
            }

            try
            {
                await Task.Delay(pause, _stopped.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private void OnBeat(WGSideBeat beat, long asked, List<Guid> mail)
    {
        if (_stopped.IsCancellationRequested)
            return;

        if (!beat.Registered || !beat.HasMain)
        {
            _sawmill.Error(beat.Registered
                ? "The main server is not set up to share this database any more. Everyone is sent away, as it would not see who is here."
                : "Another run has taken this server's place on the database. Everyone is sent away.");
        }

        // Nobody new comes in while this run has no place on the database.
        _ready = beat.Registered;
        foreach (var (user, hold) in _holds.ToArray())
        {
            var kept = beat.Held.Contains(user.UserId);
            if (hold.Since > asked || kept && beat is { Registered: true, HasMain: true })
                continue;

            // One that is lost has its saves refused by the database already. One that isn't is let go as its player leaves.
            _sawmill.Error($"This server can't keep the account of {user}.");
            if (!kept)
                _holds.Remove(user);
            if (_players.TryGetSessionById(user, out var session))
            {
                if (_here.Contains(user))
                    _lost.Add(user);
                session.Channel.Disconnect(Loc.GetString("wg-side-lost"));
            }
        }

        // Accounts this run has on the database and has no use for: letting go of them failed.
        foreach (var user in beat.Held)
        {
            if (!_holds.ContainsKey(new NetUserId(user)))
                _ = LetGo(new NetUserId(user));
        }

        if (Purse != WGPurse.Bank)
            return;

        var bank = _entities.System<BankSystem>();
        foreach (var user in mail)
        {
            if (_here.Contains(new NetUserId(user)))
                _ = bank.PaySideMail(new NetUserId(user));
        }
    }

    // ---------- Holding accounts ----------

    /// <summary>
    /// Takes the account of a player who joins, before anything of theirs is loaded, and pays in the money that waits for
    /// them. Waits for as long as another server holds it, and tells them so.
    /// </summary>
    public async Task HoldForLoad(ICommonSession session, CancellationToken cancel)
    {
        if (!Active || !ServerPreferencesManager.ShouldStorePrefs(session.Channel.AuthType))
            return;

        var user = session.UserId;
        for (var asked = 0; ; asked++)
        {
            var claim = await Claim(user, cancel, moving: true);
            if (claim is { Held: true })
                break;

            if (claim != null && asked % TellEvery == 0)
            {
                _chat.DispatchServerMessage(session, claim.Value.Holder is { } holder
                    ? Loc.GetString("wg-side-waiting", ("server", holder))
                    : Loc.GetString("wg-side-not-ready"));
            }

            await Task.Delay(AskAgain, cancel);
        }

        if (cancel.IsCancellationRequested)
        {
            _ = Release(user);
            cancel.ThrowIfCancellationRequested();
        }

        _here.Add(user);
        if (Purse != WGPurse.Bank)
            return;

        try
        {
            await _entities.System<BankSystem>().PayMailAtJoin(user);
        }
        catch (Exception e)
        {
            // It is all still there for the next time.
            _sawmill.Error($"Could not pay in what waits for {user}: {e}");
        }
    }

    /// <summary>Lets go of the account of a player who left, once everything of theirs is saved.</summary>
    public void PlayerLeft(ICommonSession session)
    {
        var user = session.UserId;
        _lost.Remove(user);
        if (!_here.Remove(user))
            return;

        if (Bound(user))
            _ = ReleaseAfterContracts(user);
        else
            _ = Release(user);
    }

    /// <summary>Whether a contract of this round needs the account of a player who left to stay here.</summary>
    private bool Bound(NetUserId user)
    {
        return _entities.System<BankSystem>().HasViperHold(user) || _entities.System<WGVgContractSystem>().Binds(user);
    }

    /// <summary>
    /// Keeps an account while a contract counts on it. A player who asks for their characters on the other server has
    /// moved there, which cancels their V.NET contracts. Money that a Blackwire skimmer took stays until that is over.
    /// </summary>
    private async Task ReleaseAfterContracts(NetUserId user)
    {
        while (!_stopped.IsCancellationRequested && !_here.Contains(user) && Bound(user))
        {
            try
            {
                if (await _db.WantedElsewhere(user) && !_stopped.IsCancellationRequested && !_here.Contains(user))
                    _entities.System<WGVgContractSystem>().CancelFor(user);
            }
            catch (Exception e)
            {
                _sawmill.Error($"Could not see to the contracts of {user}, who has left: {e}");
            }

            await Task.Delay(AskAgain * 2);
        }

        await Release(user);
    }

    /// <summary>
    /// Takes an account for a change to it, whether or not its player is here. False when another server holds it. Every
    /// success needs a <see cref="Release"/>.
    /// </summary>
    public async Task<bool> Hold(NetUserId user)
    {
        return !Active || await Claim(user) is { Held: true };
    }

    /// <summary>Null when the database couldn't be asked, or this server isn't registered yet.</summary>
    private async Task<WGLeaseClaim?> Claim(NetUserId user, CancellationToken cancel = default, bool moving = false)
    {
        if (_lost.Contains(user))
            return new WGLeaseClaim(false);

        // Never behind a release that is still waiting for this account's saves: what asks may be what it waits for.
        if (HoldAgain(user))
            return new WGLeaseClaim(true);

        if (!_ready || IsSide && !_settled)
            return new WGLeaseClaim(false);

        WGLeaseClaim? claim = null;
        await _order.Run(user, async () =>
        {
            if (HoldAgain(user))
            {
                claim = new WGLeaseClaim(true);
                return;
            }

            try
            {
                claim = await _db.ClaimAccount(user, moving: moving);
            }
            catch (Exception e)
            {
                _sawmill.Error($"Could not ask for the account of {user}: {e}");
                return;
            }

            if (claim is { Held: true })
                _holds[user] = (1, Stopwatch.GetTimestamp());
            else if (claim is { NoMain: true })
                _sawmill.Error($"No main server shares this database, so nobody can load a character here. Set {WGSideServerCVars.Role.Name} to \"main\" on it and restart it.");
        });
        return claim;
    }

    /// <summary>Adds to the holds of an account this server has. Does not wait, so an edit of a player who is here stays in one piece.</summary>
    private bool HoldAgain(NetUserId user)
    {
        if (!_holds.TryGetValue(user, out var hold))
            return false;

        _holds[user] = hold with { Count = hold.Count + 1 };
        return true;
    }

    /// <summary>Ends one of several holds. False for the last one, or none.</summary>
    private bool HoldLess(NetUserId user)
    {
        if (!_holds.TryGetValue(user, out var hold) || hold.Count <= 1)
            return false;

        _holds[user] = hold with { Count = hold.Count - 1 };
        return true;
    }

    /// <summary>Ends one hold. With the last one the account is free, after everything of it that is still being saved.</summary>
    public async Task Release(NetUserId user)
    {
        if (!Active)
            return;

        try
        {
            await _order.Run(user, async () =>
            {
                if (!_holds.ContainsKey(user) || HoldLess(user))
                    return;

                await Settle(user);
                // Somebody may have asked for it meanwhile, such as its player coming back.
                if (HoldLess(user))
                    return;

                _holds.Remove(user);
                await _db.ReleaseAccount(user);
            });
        }
        catch (Exception e)
        {
            // The next beat finds the row and tries again.
            _sawmill.Error($"Could not let go of the account of {user}: {e}");
        }
    }

    /// <summary>Lets go of an account that nothing here needs, unless something came to need it.</summary>
    private async Task LetGo(NetUserId user)
    {
        try
        {
            await _order.Run(user, () => _holds.ContainsKey(user) ? Task.CompletedTask : _db.ReleaseAccount(user));
        }
        catch (Exception e)
        {
            _sawmill.Error($"Could not let go of the account of {user}: {e}");
        }
    }

    /// <summary>Waits until nothing of an account is left to save. A save that failed is over too, and somebody else's to report.</summary>
    private async Task Settle(NetUserId user)
    {
        // Twice, as the end of one save can be the start of another.
        for (var i = 0; i < 2; i++)
        {
            await Over(_prefs.WaitForTransfers(user));
            await Over(_db.WaitForProfileSaves(user));
            await Over(_playTime.WGPendingSaves());
        }
    }

    private async Task Over(Task save)
    {
        try
        {
            await save;
        }
        catch (Exception e)
        {
            _sawmill.Warning($"A save that an account waited for failed: {e.Message}");
        }
    }

    // ---------- Money ----------

    /// <summary>Reads which money this round uses. Called when a lobby opens, and by nothing else.</summary>
    public void NewRound()
    {
        if (_identity is not { IsSide: true } identity)
            return;

        var before = identity.Purse;
        ReadPurse(identity);
        if (before != identity.Purse)
            _sawmill.Info($"Money goes from {before} to {identity.Purse}. Every balance stays where it is.");
    }

    /// <summary>
    /// What staff have set is in force now, which may be after the first round has read its money. Called once, before
    /// anybody's characters load.
    /// </summary>
    public void SettingsLoaded()
    {
        if (_identity is { } identity)
            identity.WalletStart = ReadWalletStart();
        _settled = true;
    }

    private int ReadWalletStart() => Math.Max(0, _cfg.GetCVar(WGSideServerCVars.WalletStart));

    private void ReadPurse(WGSideIdentity identity)
    {
        var mode = _cfg.GetCVar(WGSideServerCVars.Money);
        identity.Purse = WGPurseRules.Parse(mode);
        identity.WalletStart = ReadWalletStart();
        if (identity is { IsSide: true, Purse: WGPurse.None } && !mode.Trim().Equals("none", StringComparison.OrdinalIgnoreCase))
            _sawmill.Error($"{WGSideServerCVars.Money.Name} is \"{mode}\", which is no kind of money. This round has none.");
    }

    // ---------- Stopping ----------

    /// <summary>Lets everything go at a clean stop, so the next run and the other server need not wait.</summary>
    public void Shutdown()
    {
        if (!Active || _stopped.IsCancellationRequested)
            return;

        _stopped.Cancel();
        if (_identity == null)
            return;

        try
        {
            _tasks.BlockWaitOnTask(Leave());
        }
        catch (Exception e)
        {
            _sawmill.Error($"Could not let go of this server's accounts. The other server can have them in {_identity.Lapse} seconds: {e}");
        }
    }

    private async Task Leave()
    {
        var settled = Task.WhenAll(_holds.Keys.ToArray().Select(Settle));
        if (await Task.WhenAny(settled, Task.Delay(StopWait)) != settled)
        {
            _sawmill.Error("Some characters are still being saved. Their accounts are let go when this server's sign of life runs out.");
            return;
        }

        await settled;
        await _db.LeaveSide();
    }
}
