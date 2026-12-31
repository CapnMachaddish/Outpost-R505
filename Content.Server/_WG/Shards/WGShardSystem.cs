using System.Diagnostics.CodeAnalysis;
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

    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(1);

    /// <summary>The least time a tick has for zones. With none at all, one that stands still would never go on.</summary>
    private const float LeastSliceMs = 0.5f;

    private readonly Dictionary<Guid, WGShard> _shards = new();
    private readonly HashSet<EntityUid> _inhabited = new();
    private readonly List<WGShard> _looked = new();
    private WGShardStore _store = default!;
    private TimeSpan _nextLook;

    private bool _enabled;
    private int _halfSize;
    private float _sliceMs;
    private float _emptySeconds;
    private float _blinkMinutes;
    private int _keepFiles;

    /// <summary>Every zone there is, awake or not.</summary>
    public IReadOnlyCollection<WGShard> Shards => _shards.Values;

    /// <summary>Whether the server has practised, so zones are being made and loaded. Until then they queue.</summary>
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
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
    }

    /// <summary>Switched on, the server practises first. Switched off, everything stops where it is.</summary>
    private void OnEnabled(bool enabled)
    {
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
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_enabled)
            return;

        RunJobs();
        if (_timing.CurTime < _nextLook)
            return;

        _nextLook = _timing.CurTime + LookEvery;
        Look();
    }

    /// <summary>Makes a new zone. It is built over the next seconds and is awake when its state says so.</summary>
    public WGShard Create(ProtoId<WGShardKindPrototype> kind, int seed)
    {
        var shard = new WGShard(Guid.NewGuid(), kind, seed);
        _shards.Add(shard.Id, shard);
        Start(shard, Make(shard));
        return shard;
    }

    /// <summary>Has a zone loaded from disk. One that is on its way there turns round if it still can.</summary>
    public void Wake(WGShard shard)
    {
        if (shard.Goal == WGShardGoal.Gone)
            return;

        shard.Goal = WGShardGoal.Awake;
        Steer(shard);
    }

    /// <summary>Sends a zone to disk. False if somebody is in it.</summary>
    public bool Store(WGShard shard)
    {
        if (shard.Goal == WGShardGoal.Gone || shard.Map is { } map && IsInhabited(map))
            return false;

        shard.Goal = WGShardGoal.Stored;
        Steer(shard);
        return true;
    }

    /// <summary>Saves a zone that stays where it is. False if it isn't awake or is being worked on already.</summary>
    public bool Blink(WGShard shard)
    {
        if (shard.State != WGShardState.Awake || shard.Busy)
            return false;

        Start(shard, BlinkOnce(shard));
        return true;
    }

    /// <summary>Deletes a zone for good, files and all. Whoever is in it is sent out first.</summary>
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
    /// Whether anybody is on a map: somebody at the keys, or a body its owner will come back to. Ghosts don't count.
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
            if (mind.HasMind && xform.MapUid is { } map && !HasComp<GhostComponent>(uid))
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
        FindInhabited();
        _looked.Clear();
        _looked.AddRange(_shards.Values);
        foreach (var shard in _looked)
        {
            if (shard.State != WGShardState.Awake || shard.Busy || shard.Map is not { } map)
                continue;

            if (TerminatingOrDeleted(map))
            {
                Log.Warning($"Somebody deleted the map of {shard}; what happened since its last save is lost.");
                FallBack(shard);
                continue;
            }

            if (_inhabited.Contains(map))
                shard.EmptySince = null;
            else
                shard.EmptySince ??= _timing.CurTime;

            if (shard.EmptySince is { } since && _timing.CurTime - since >= TimeSpan.FromSeconds(_emptySeconds))
            {
                shard.Goal = WGShardGoal.Stored;
                Steer(shard);
                continue;
            }

            if (_blinkMinutes <= 0)
                continue;

            shard.NextBlink ??= _timing.CurTime + TimeSpan.FromMinutes(_blinkMinutes);
            if (_timing.CurTime >= shard.NextBlink)
                Blink(shard);
        }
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
        shard.NextBlink = null;
        SetState(shard, WGShardState.Awake);
    }

    private void Forget(WGShard shard)
    {
        _store.RemoveAll(shard.Id);
        shard.Files.Clear();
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
        shard.NextBlink = null;
        if (shard.File == null || shard.Goal == WGShardGoal.Gone)
        {
            Forget(shard);
            return;
        }

        shard.Goal = WGShardGoal.Stored;
        SetState(shard, WGShardState.Stored);
    }

    /// <summary>A new round deletes every map without asking.</summary>
    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        DropJobs();
        _nextLook = TimeSpan.Zero;
        _looked.Clear();
        _looked.AddRange(_shards.Values);
        foreach (var shard in _looked)
        {
            if (shard.Map != null)
                Log.Warning($"The round ended while {shard} was in memory; what happened since its last save is lost.");

            FallBack(shard);
        }
    }
}
