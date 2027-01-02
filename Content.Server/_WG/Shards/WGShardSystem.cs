using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Server._WG.Shards.Load;
using Content.Server._WG.Shipyard;
using Content.Server.GameTicking;
using Content.Server.Maps;
using Content.Shared._WG.Shards;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Mind.Components;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Shards;

/// <summary>
/// The load type: makes zones, keeps them on disk while nobody is in them and builds them back. Each zone is a map of its
/// own. What a zone is for is not known here; features ask for zones and listen to <see cref="WGShardStateChangedEvent"/>.
/// </summary>
public sealed partial class WGShardSystem : EntitySystem
{
    [Dependency] private IComponentFactory _components = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IDependencyCollection _dependencies = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private MapLoaderSystem _loader = default!;
    [Dependency] private MapMigrationSystem _migrations = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private UsedShipReinitSystem _reinit = default!;
    [Dependency] private WGShardLoadSystem _load = default!;

    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(1);

    /// <summary>The least time a tick has for zones. With none at all, one that stands still would never go on.</summary>
    private const float LeastSliceMs = 0.5f;

    private readonly Dictionary<Guid, WGShard> _shards = new();
    private readonly HashSet<EntityUid> _inhabited = new();
    private readonly List<WGShard> _looked = new();
    private WGShardStore _store = default!;
    private TimeSpan _nextLook;

    private bool _enabled;
    private bool _running;
    private int _halfSize;
    private float _sliceMs;
    private float _emptySeconds;
    private float _blinkMinutes;
    private int _keepFiles;

    /// <summary>Every zone there is, awake or not.</summary>
    public IReadOnlyCollection<WGShard> Shards => _shards.Values;

    /// <summary>
    /// Whether the server has practised. Zones are made and loaded once it has and <see cref="Listed"/> is set as well.
    /// Until then they queue.
    /// </summary>
    public bool Ready { get; private set; }

    public override void Initialize()
    {
        base.Initialize();
        _store = new WGShardStore(_resources.UserData);
        Subs.CVar(_cfg, WGShardCVars.Enabled, OnEnabled, true);
        Subs.CVar(_cfg, WGShardCVars.HalfSize, value => _halfSize = value, true);
        Subs.CVar(_cfg, WGShardCVars.SliceMs, value => _sliceMs = MathF.Max(LeastSliceMs, value), true);
        Subs.CVar(_cfg, WGShardCVars.EmptySeconds, value => _emptySeconds = value, true);
        Subs.CVar(_cfg, WGShardCVars.BlinkMinutes, value => _blinkMinutes = value, true);
        Subs.CVar(_cfg, WGShardCVars.KeepFiles, value => _keepFiles = Math.Max(1, value), true);
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevel);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        WriteRows = rows => _db.SetShardsAsync(rows);
        ReadInNoFile = () => _db.InNoFile();
        WriteArrivals = journeys => _db.SettleArrivals(journeys);
        InitializeSleepers();
        InitializeTies();
        if (_enabled)
            ReadClock();
        _running = true;
    }

    /// <summary>Switched on, the server practises first. Switched off, everything stops where it is.</summary>
    private void OnEnabled(bool enabled)
    {
        // Everything else on the server goes by its clock already, so it can't be set forward any more.
        if (enabled && _running && _store.ReadClock() is { } last && last > _timing.CurTime)
        {
            Log.Error($"Zones stay off: they were saved by a clock at {last}, and this server's is behind that. Start it with {WGShardCVars.Enabled.Name} on.");
            return;
        }

        _enabled = enabled;
        if (!enabled)
        {
            Ready = false;
            return;
        }

        // An empty server stands still by default, and the zone the last player left would never be saved.
        if (!_cfg.GetCVar(CVars.GameAutoPauseEmpty))
            return;

        _cfg.SetCVar(CVars.GameAutoPauseEmpty, false);
        Log.Info("Switched game.auto_pause_empty off: zones are saved and stored after the last player has left.");
    }

    public override void Shutdown()
    {
        base.Shutdown();
        DropJobs();
        _players.PlayerStatusChanged -= OnPlayerStatus;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        RunParcels();
        if (!_enabled)
            return;

        if (!Listed)
            _reading ??= ReadRegister();

        UnlistAgain();
        WriteSettled();
        RunJobs();
        RefitLate();
        LetReturn();
        TakeHold();
        if (_timing.CurTime >= _nextClock)
            WriteClock();

        if (_timing.CurTime < _nextLook)
            return;

        _nextLook = _timing.CurTime + LookEvery;
        Look();
    }

    /// <summary>Makes a new zone. It is built over the next seconds and is awake when its state says so.</summary>
    public WGShard Create(ProtoId<WGShardKindPrototype> kind, int seed, string note = "")
    {
        var shard = new WGShard(Guid.NewGuid(), kind, seed) { Note = note };
        _shards.Add(shard.Id, shard);
        Start(shard, Make(shard));
        return shard;
    }

    /// <summary>Has a zone loaded from disk. One that is on its way there turns round if it still can.</summary>
    public void Wake(WGShard shard)
    {
        if (shard.Goal == WGShardGoal.Gone)
            return;

        // Whoever asks is about to come in, so it isn't left alone yet.
        shard.EmptySince = null;
        shard.Goal = WGShardGoal.Awake;
        Steer(shard);
    }

    /// <summary>Sends a zone to disk. False if somebody is in it.</summary>
    public bool Store(WGShard shard)
    {
        if (Keeps(shard) != WGShardKeep.Everything || shard.Goal == WGShardGoal.Gone || shard.Map is { } map && IsInhabited(map))
            return false;

        shard.Goal = WGShardGoal.Stored;
        Steer(shard);
        return true;
    }

    /// <summary>Tiles from the middle to the edge of a zone that is made now.</summary>
    public int HalfSize(WGShard shard) => HalfSize(shard.Kind);

    public int HalfSize(ProtoId<WGShardKindPrototype> kind) => _proto.Index(kind).HalfSize ?? _halfSize;

    /// <summary>What of a zone is saved. One of which that isn't everything stays awake with nobody in it.</summary>
    public WGShardKeep Keeps(WGShard shard) => _proto.Index(shard.Kind).Keeps;

    /// <summary>Saves a zone that stays where it is. False if it isn't awake or is being worked on already.</summary>
    public bool Blink(WGShard shard)
    {
        if (shard.State != WGShardState.Awake || shard.Busy)
            return false;

        Start(shard, BlinkOnce(shard));
        return true;
    }

    /// <summary>Deletes a zone. Whoever is in it is sent out first. Its files go a week later.</summary>
    public void Delete(WGShard shard)
    {
        shard.Goal = WGShardGoal.Gone;
        Steer(shard);
    }

    public bool TryGetShard(Guid id, [NotNullWhen(true)] out WGShard? shard)
    {
        return _shards.TryGetValue(id, out shard);
    }

    /// <summary>The zone whose map this is.</summary>
    public bool TryGetShard(EntityUid map, [NotNullWhen(true)] out WGShard? shard)
    {
        shard = null;
        return TryComp<WGShardComponent>(map, out var comp) && _shards.TryGetValue(comp.Id, out shard);
    }

    /// <summary>
    /// Whether anybody is on a map: somebody at the keys, or the body of a player who is on the server. Ghosts don't
    /// count, nor do bodies whose players have left: those go to disk with their zone.
    /// </summary>
    public bool IsInhabited(EntityUid map)
    {
        FindInhabited();
        return _inhabited.Contains(map);
    }

    private void FindInhabited()
    {
        _inhabited.Clear();
        var minds = AllEntityQuery<MindContainerComponent, TransformComponent>();
        while (minds.MoveNext(out var uid, out var mind, out var xform))
        {
            if (xform.MapUid is { } map && IsConnected(mind.Mind, out _) && !HasComp<GhostComponent>(uid))
                _inhabited.Add(map);
        }

        var players = AllEntityQuery<ActorComponent, TransformComponent>();
        while (players.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid is { } map && !HasComp<GhostComponent>(uid))
                _inhabited.Add(map);
        }
    }

    /// <summary>Sends zones to disk that have been empty long enough, and saves those that are due.</summary>
    private void Look()
    {
        var emptySeconds = _load.Step >= WGShardLoadStep.StoreSoon ? MathF.Min(_emptySeconds, _cfg.GetCVar(WGShardCVars.EmptySecondsSoon)) : _emptySeconds;
        WriteNotes(_shards.Values);
        FindInhabited();
        _looked.Clear();
        _looked.AddRange(_shards.Values);
        foreach (var shard in _looked)
        {
            if (shard.Goal == WGShardGoal.Gone)
            {
                Steer(shard);
                continue;
            }

            if (IsOver(shard))
            {
                Log.Info($"Nobody has been in {shard} for {_proto.Index(shard.Kind).LastsHours:0.#} hours. Deleted.");
                Delete(shard);
                continue;
            }

            if (shard.State != WGShardState.Awake || shard.Busy || shard.Map is not { } map)
                continue;

            if (TerminatingOrDeleted(map))
            {
                Log.Warning($"Somebody deleted the map of {shard}; what happened since its last save is lost.");
                FallBack(shard);
                continue;
            }

            if (_inhabited.Contains(map) || Keeps(shard) != WGShardKeep.Everything)
                shard.EmptySince = null;
            else
                shard.EmptySince ??= _timing.CurTime;

            if (shard.EmptySince is { } since && _timing.CurTime - since >= TimeSpan.FromSeconds(emptySeconds))
            {
                if (WaitsItsTurn(shard))
                    continue;

                shard.Goal = WGShardGoal.Stored;
                Steer(shard);
                continue;
            }

            if (_blinkMinutes <= 0)
                continue;

            if (_timing.CurTime - shard.RunsSince >= Interval(shard) && !WaitsItsTurn(shard))
                Blink(shard);
        }
    }

    /// <summary>How long a zone runs between two saves, by the settings as they are now.</summary>
    private TimeSpan Interval(WGShard shard) => TimeSpan.FromMinutes(_proto.Index(shard.Kind).BlinkMinutes ?? _blinkMinutes);

    /// <summary>Whether a zone on disk has lasted as long as its kind does. Nobody's body is deleted with one.</summary>
    private bool IsOver(WGShard shard)
    {
        return shard is { State: WGShardState.Stored, Busy: false, Goal: WGShardGoal.Stored, File: { } file }
               && _proto.TryIndex(shard.Kind, out var kind)
               && kind.LastsHours is { } hours
               && PeopleOnDisk(shard).Values.All(user => user == Guid.Empty)
               && WGShardStore.Age(file, DateTime.UtcNow) >= TimeSpan.FromHours(hours);
    }

    /// <summary>Starts whatever takes a zone nearer to what it should be, unless something is being done to it already.</summary>
    private void Steer(WGShard shard)
    {
        if (shard.Busy)
            return;

        switch (shard.Goal)
        {
            case WGShardGoal.Awake when shard is { State: WGShardState.Stored, File: not null }:
                SetState(shard, WGShardState.Queued);
                Start(shard, Load(shard));
                break;
            case WGShardGoal.Stored when shard.State == WGShardState.Awake:
                Start(shard, Leave(shard));
                break;
            case WGShardGoal.Gone when shard.Map != null:
                if (_timing.CurTime >= shard.PartAgain)
                    Start(shard, Remove(shard));
                break;
            case WGShardGoal.Gone:
                Forget(shard);
                break;
        }
    }

    private void SetState(WGShard shard, WGShardState state)
    {
        var old = shard.State;
        if (old == state)
            return;

        shard.State = state;

        // The zone the server practises with is nobody's business.
        if (!_shards.ContainsKey(shard.Id))
            return;

        var ev = new WGShardStateChangedEvent(shard, old);
        RaiseLocalEvent(ref ev);
    }

    /// <summary>Lets time run in a zone.</summary>
    private void Resume(WGShard shard, EntityUid map)
    {
        _maps.SetPaused(map, false);
        shard.EmptySince = null;
        shard.RunsSince = _timing.CurTime;
        SetState(shard, WGShardState.Awake);
    }

    private void Forget(WGShard shard)
    {
        // The zone the server practises with is on no list.
        if (_shards.ContainsKey(shard.Id))
            Unlist(shard);

        Untie(shard);
        var before = PeopleOnDisk(shard).Keys.ToList();
        shard.Files.Clear();
        ListSleepers(shard, false, before);
        SetState(shard, WGShardState.Gone);
        _shards.Remove(shard.Id);
    }

    /// <summary>
    /// A zone whose map is gone is on disk again, as it was when it was last saved. One that never was saved, or that
    /// was to be deleted, is no more.
    /// </summary>
    private void FallBack(WGShard shard)
    {
        shard.Map = null;
        shard.Emptying = false;
        shard.EmptySince = null;
        shard.RunsSince = null;
        if (shard.File == null || shard.Goal == WGShardGoal.Gone)
        {
            Forget(shard);
            return;
        }

        Untie(shard);
        shard.Goal = WGShardGoal.Stored;
        Untie(shard);
        SetState(shard, WGShardState.Stored);
    }

    /// <summary>The round is over and nothing of it has been cleared away yet.</summary>
    private void OnRunLevel(GameRunLevelChangedEvent args)
    {
        if (args.New == GameRunLevel.PreRoundLobby)
            SaveAllNow();
    }

    /// <summary>A new round deletes every map without asking.</summary>
    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        DropJobs();
        _nextLook = TimeSpan.Zero;
        _returning.Clear();
        _early.Clear();
        _looked.Clear();
        _looked.AddRange(_shards.Values);
        foreach (var shard in _looked)
        {
            FallBack(shard);
        }

        NoteRound();

        // Those who stay for the next round didn't connect again.
        foreach (var player in _players.Sessions)
        {
            if (_enabled && _sleepers.ContainsKey(player.UserId))
                _returning.TryAdd(player.UserId, false);
        }
    }
}
