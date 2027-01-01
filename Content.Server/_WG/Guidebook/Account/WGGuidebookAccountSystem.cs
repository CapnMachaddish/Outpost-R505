using System.Threading;
using System.Threading.Tasks;
using Content.Server.Database;
using Content.Shared._WG.Guidebook.Account;
using Content.Shared.Guidebook;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Timer = Robust.Shared.Timing.Timer;

namespace Content.Server._WG.Guidebook.Account;

/// <summary>
/// Keeps each connected player's <see cref="WGGuideAccountData"/> in memory: loaded when they join, sent to their
/// client, changed by the small updates the client sends, and written back a few seconds after a change and when they
/// leave. Works in the lobby and in a round alike.
/// </summary>
public sealed partial class WGGuidebookAccountSystem : EntitySystem
{
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    /// <summary>How long after a change the document is written; changes meanwhile go in the same write.</summary>
    public static readonly TimeSpan SaveDelay = TimeSpan.FromSeconds(5);

    /// <summary>How long after a failed write it is tried again.</summary>
    public static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(30);

    /// <summary>How long after a dropped update the client is sent its data again.</summary>
    public static readonly TimeSpan ResyncDelay = TimeSpan.FromSeconds(1);

    /// <summary>The most updates a player may send per second; the rest are dropped.</summary>
    public const int UpdatesPerSecond = 5;

    /// <summary>Raised when a player's document has come into memory.</summary>
    public event Action<ICommonSession>? Loaded;

    private readonly Dictionary<NetUserId, WGGuideAccountData> _data = new();
    private readonly Dictionary<NetUserId, CancellationTokenSource> _pending = new();
    private readonly Dictionary<NetUserId, (TimeSpan Start, int Count)> _rate = new();
    private readonly HashSet<NetUserId> _loading = new();
    private readonly HashSet<NetUserId> _licensePending = new();
    private readonly HashSet<NetUserId> _resync = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGGuideAccountRequestEvent>(OnRequest);
        SubscribeNetworkEvent<WGGuideFavoriteEvent>(OnFavorite);
        SubscribeNetworkEvent<WGGuideFavoriteOrderEvent>(OnFavoriteOrder);
        SubscribeNetworkEvent<WGGuideReadEvent>(OnRead);
        _players.PlayerStatusChanged += OnStatusChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _players.PlayerStatusChanged -= OnStatusChanged;

        foreach (var user in new List<NetUserId>(_pending.Keys))
        {
            _ = FlushAsync(user);
        }
    }

    /// <summary>Whether a player's document is in memory.</summary>
    public bool IsLoaded(ICommonSession session)
    {
        return _data.ContainsKey(session.UserId);
    }

    /// <summary>Whether a player agreed to the page licence. False until their document has loaded.</summary>
    public bool LicenseAgreed(ICommonSession session)
    {
        return _data.TryGetValue(session.UserId, out var data) && data.LicenseAgreed;
    }

    /// <summary>
    /// Records that a player agreed to the page licence, with the time, and writes it now. Before their document has
    /// loaded it is kept and recorded once it does.
    /// </summary>
    public void SetLicenseAgreed(ICommonSession session)
    {
        var user = session.UserId;
        if (!_data.TryGetValue(user, out var data))
        {
            _licensePending.Add(user);
            return;
        }

        if (data.LicenseAgreed)
            return;

        data.LicenseAgreed = true;
        data.LicenseAgreedAt = DateTime.UtcNow;
        _pending.TryAdd(user, new CancellationTokenSource());
        _ = FlushAsync(user);
        Send(session);
    }

    /// <summary>
    /// Whether an account agreed to the page licence, whether or not its player is online: from memory when the
    /// document is loaded, else from the database. Null when the stored document can't be read.
    /// </summary>
    public async Task<bool?> LicenseAgreedAsync(Guid userId)
    {
        var user = new NetUserId(userId);
        if (_data.TryGetValue(user, out var data))
            return data.LicenseAgreed;

        if (_licensePending.Contains(user))
            return true;

        var json = await _db.GetGuidebookPlayerDataAsync(userId);
        if (_data.TryGetValue(user, out data))
            return data.LicenseAgreed;

        if (json == null)
            return false;

        return WGGuideAccountSerializer.Deserialize(json)?.LicenseAgreed;
    }

    /// <summary>
    /// Records a licence agreement as <see cref="SetLicenseAgreed"/> does, for a player who may be offline. A loaded
    /// document is changed in memory and written; otherwise the stored document is read, changed and written back,
    /// and a load that finishes meanwhile takes the agreement too. False when the stored document can't be read or
    /// written.
    /// </summary>
    public async Task<bool> AgreeLicenseAsync(Guid userId)
    {
        var user = new NetUserId(userId);
        if (TryAgreeLoaded(user))
            return true;

        _licensePending.Add(user);
        try
        {
            var json = await _db.GetGuidebookPlayerDataAsync(userId);
            if (TryAgreeLoaded(user))
                return true;

            var data = json == null ? new WGGuideAccountData() : WGGuideAccountSerializer.Deserialize(json);
            if (data == null)
            {
                Log.Error($"The guidebook data of {user} could not be read; its licence agreement was not recorded.");
                return false;
            }

            if (data.LicenseAgreed)
                return true;

            data = data.Sanitize(IsEntry);
            data.LicenseAgreed = true;
            data.LicenseAgreedAt = DateTime.UtcNow;
            await _db.SaveGuidebookPlayerDataAsync(userId, WGGuideAccountSerializer.Serialize(data));
            return true;
        }
        catch (Exception e)
        {
            Log.Error($"Could not record the licence agreement of {user}: {e}");
            return false;
        }
        finally
        {
            // A load still running read the document before this write; it takes the agreement when it lands.
            if (!_loading.Contains(user))
                _licensePending.Remove(user);
        }
    }

    /// <summary>Records the agreement in a document already in memory, if there is one.</summary>
    private bool TryAgreeLoaded(NetUserId user)
    {
        if (!_data.TryGetValue(user, out var data))
            return false;

        if (_players.TryGetSessionById(user, out var session))
        {
            SetLicenseAgreed(session);
            return true;
        }

        // The player left and the document waits for its last write.
        if (!data.LicenseAgreed)
        {
            data.LicenseAgreed = true;
            data.LicenseAgreedAt = DateTime.UtcNow;
            _pending.TryAdd(user, new CancellationTokenSource());
            _ = FlushAsync(user);
        }

        return true;
    }

    /// <summary>A player's document as held in memory, or null before it loads. Change it only through this system.</summary>
    public WGGuideAccountData? Get(ICommonSession session)
    {
        return _data.TryGetValue(session.UserId, out var data) ? data : null;
    }

    /// <summary>Writes a document now if a write is waiting. False when it failed; it is then tried again later.</summary>
    public Task<bool> FlushAsync(NetUserId user)
    {
        if (!_pending.Remove(user, out var cancel))
            return Task.FromResult(true);

        cancel.Cancel();
        return SaveAsync(user);
    }

    /// <summary>Loads a player's document if it isn't in memory yet, then sends it to their client.</summary>
    public async Task EnsureLoadedAsync(ICommonSession session)
    {
        var user = session.UserId;
        if (_data.ContainsKey(user))
        {
            Send(session);
            return;
        }

        if (!_loading.Add(user))
            return;

        string? json = null;
        var failed = false;
        try
        {
            json = await _db.GetGuidebookPlayerDataAsync(user.UserId);
        }
        catch (Exception e)
        {
            Log.Error($"Could not load the guidebook data of {session.Name}: {e}");
            failed = true;
        }
        finally
        {
            _loading.Remove(user);
        }

        // A failed read stays unloaded, so a new document never overwrites the saved one; the next request reads again.
        if (failed || session.Status == SessionStatus.Disconnected || _data.ContainsKey(user))
            return;

        var data = json == null ? null : WGGuideAccountSerializer.Deserialize(json);
        if (json != null && data == null)
            Log.Warning($"The guidebook data of {session.Name} could not be read; starting a new one.");

        data ??= new WGGuideAccountData();
        if (data.Version > WGGuideAccountData.CurrentVersion)
            Log.Info($"The guidebook data of {session.Name} is from a newer version; fields this one doesn't know are dropped.");

        _data[user] = data.Sanitize(IsEntry);

        if (_licensePending.Remove(user))
            SetLicenseAgreed(session);

        Send(session);
        Loaded?.Invoke(session);
    }

    /// <summary>Whether an ID names a guide entry.</summary>
    private bool IsEntry(string id)
    {
        return _proto.HasIndex<GuideEntryPrototype>(id);
    }

    private void Send(ICommonSession session)
    {
        if (!_data.TryGetValue(session.UserId, out var data) || session.Status == SessionStatus.Disconnected)
            return;

        RaiseNetworkEvent(new WGGuideAccountStateEvent
        {
            Favorites = new List<string>(data.Favorites),
            Read = new Dictionary<string, string>(data.Read),
            Seeded = data.Seeded,
            LicenseAgreed = data.LicenseAgreed,
        }, session);
    }

    /// <summary>The document to change for an update, or null when it isn't loaded or the player is sending too many.</summary>
    private WGGuideAccountData? ForUpdate(ICommonSession session)
    {
        var user = session.UserId;
        if (!_data.TryGetValue(user, out var data))
            return null;

        var now = _timing.RealTime;
        if (!_rate.TryGetValue(user, out var window) || now - window.Start >= TimeSpan.FromSeconds(1))
            window = (now, 0);

        var (start, count) = window;

        _rate[user] = (start, count + 1);
        if (count < UpdatesPerSecond)
            return data;

        Resync(session);
        return null;
    }

    /// <summary>Sends a client its data again shortly, so a copy that went wrong is put right.</summary>
    private void Resync(ICommonSession session)
    {
        if (!_resync.Add(session.UserId))
            return;

        Timer.Spawn(ResyncDelay, () =>
        {
            _resync.Remove(session.UserId);
            Send(session);
        });
    }

    /// <summary>Schedules a write unless one is waiting, so a player's document is written at most once per delay.</summary>
    private void ScheduleSave(NetUserId user, TimeSpan? delay = null)
    {
        if (_pending.ContainsKey(user))
            return;

        var cancel = new CancellationTokenSource();
        _pending[user] = cancel;
        Timer.Spawn(delay ?? SaveDelay, () =>
        {
            if (_pending.TryGetValue(user, out var current) && current == cancel)
                _ = SettleAsync(user);
        }, cancel.Token);
    }

    /// <summary>Writes a document. False when the write failed; it is then pending again, unless a newer write is.</summary>
    private async Task<bool> SaveAsync(NetUserId user)
    {
        if (!_data.TryGetValue(user, out var data))
            return true;

        var json = WGGuideAccountSerializer.Serialize(data);
        try
        {
            await _db.SaveGuidebookPlayerDataAsync(user.UserId, json);
            return true;
        }
        catch (Exception e)
        {
            Log.Error($"Could not save the guidebook data of {user}: {e}");
            if (_data.ContainsKey(user))
                ScheduleSave(user, RetryDelay);

            return false;
        }
    }

    private void OnRequest(WGGuideAccountRequestEvent ev, EntitySessionEventArgs args)
    {
        _ = EnsureLoadedAsync(args.SenderSession);
    }

    private void OnFavorite(WGGuideFavoriteEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (ForUpdate(session) is not { } data)
            return;

        var changed = ev.Add ? data.AddFavorite(ev.Entry, IsEntry) : data.RemoveFavorite(ev.Entry);
        if (changed)
            ScheduleSave(session.UserId);
        else
            Resync(session);
    }

    private void OnFavoriteOrder(WGGuideFavoriteOrderEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (ForUpdate(session) is not { } data)
            return;

        if (ev.Order.Count > WGGuideAccountData.MaxFavorites)
        {
            Resync(session);
            return;
        }

        if (data.ReorderFavorites(ev.Order))
            ScheduleSave(session.UserId);
    }

    private void OnRead(WGGuideReadEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (ForUpdate(session) is not { } data)
            return;

        var changed = false;
        var seen = 0;
        foreach (var (id, hash) in ev.Pages)
        {
            if (++seen > WGGuideAccountData.MaxRead)
                break;

            changed |= data.MarkRead(id, hash, IsEntry);
        }

        if (ev.All && !data.Seeded)
        {
            data.Seeded = true;
            changed = true;
        }

        if (changed)
            ScheduleSave(session.UserId);
    }

    private void OnStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        switch (args.NewStatus)
        {
            case SessionStatus.InGame:
                _ = EnsureLoadedAsync(args.Session);
                break;
            case SessionStatus.Disconnected:
                var user = args.Session.UserId;
                _resync.Remove(user);
                _rate.Remove(user);
                _licensePending.Remove(user);
                _ = SettleAsync(user);
                break;
        }
    }

    /// <summary>
    /// Writes a waiting save, then forgets the document if its player has left. A document whose write failed, or that
    /// changed meanwhile, stays until a later write succeeds.
    /// </summary>
    private async Task SettleAsync(NetUserId user)
    {
        if (!await FlushAsync(user) || _pending.ContainsKey(user))
            return;

        if (!_players.TryGetSessionById(user, out var session) || session.Status == SessionStatus.Disconnected)
            _data.Remove(user);
    }
}
