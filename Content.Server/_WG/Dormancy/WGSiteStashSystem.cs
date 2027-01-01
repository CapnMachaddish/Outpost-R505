using System.Numerics;
using System.Runtime.InteropServices;
using Content.Server.Atmos.Components;
using Content.Server.Explosion.Components;
using Content.Server.Power.Components;
using System.Linq;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Vehicles.Core;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Parallax.Biomes;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Dormancy;

/// <summary>
/// Pauses a world's sites, wrecks, camps and city blocks where they stand while nobody is near, and wakes them before
/// anyone can see them. A paused entity keeps everything about it, its NPCs' memories included, and costs nothing a
/// tick; waking it is cheap, so a site is never seen half there.
/// </summary>
public sealed partial class WGSiteStashSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private WGDormancySystem _dormancy = default!;

    /// <summary>SharedBiomeSystem.ChunkSize, which is protected.</summary>
    private const int BiomeChunk = 8;

    /// <summary>Entities paused or woken between two looks at the clock.</summary>
    private const int Slice = 32;

    private static readonly TimeSpan EvaluateEvery = TimeSpan.FromSeconds(0.25);
    private static readonly TimeSpan SweepEvery = TimeSpan.FromSeconds(60);

    private readonly List<WGStashRegion> _regions = new();
    private readonly List<WGStashRegion> _work = new();

    /// <summary>Everyone on the planet whose regions are being looked at.</summary>
    private readonly List<Vector2> _viewers = new();

    /// <summary>Whether a region is waking or being paused, and whether the paused ones are still to be swept since the last look.</summary>
    private bool _working;
    private bool _sweeping;

    /// <summary>The awake loose mobs in the world this tick, by what they stand on.</summary>
    private readonly Dictionary<EntityUid, List<(EntityUid Uid, Vector2 At)>> _roaming = new();
    private GameTick _roamingTick;
    private readonly HashSet<EntityUid> _found = new();
    private readonly List<EntityUid> _tree = new();
    private readonly System.Diagnostics.Stopwatch _watch = new();
    private TimeSpan _nextEvaluate;

    private bool _enabled;
    private float _idle;
    private float _restoreRange;
    private float _stashRange;
    private float _budget;
    private float _pvsRange;

    private EntityQuery<TransformComponent> _xformQuery;
    private EntityQuery<MetaDataComponent> _metaQuery;
    private EntityQuery<MobStateComponent> _mobQuery;
    private EntityQuery<BiomeComponent> _biomeQuery;
    private EntityQuery<PhysicsComponent> _physicsQuery;

    /// <summary>Awake bodies put to sleep before being paused, since the round began.</summary>
    public int BodiesSlept;

    /// <summary>Entities paused here whose bodies were awake, to be woken with them.</summary>
    private readonly HashSet<EntityUid> _slept = new();

    /// <summary>Every region being watched, for tests and the admin.</summary>
    public IReadOnlyList<WGStashRegion> Regions => _regions;

    /// <summary>The worst time one tick spent pausing and waking, since it was last reset.</summary>
    public double WorstTickMs;

    /// <summary>What the worst tick was doing: registering a world, waking, pausing or sweeping.</summary>
    public string WorstTickWork = string.Empty;

    private string _tickWork = string.Empty;

    public override void Initialize()
    {
        base.Initialize();

        _xformQuery = GetEntityQuery<TransformComponent>();
        _metaQuery = GetEntityQuery<MetaDataComponent>();
        _mobQuery = GetEntityQuery<MobStateComponent>();
        _biomeQuery = GetEntityQuery<BiomeComponent>();
        _physicsQuery = GetEntityQuery<PhysicsComponent>();

        Subs.CVar(_cfg, PlanetCVars.SiteStash, OnEnabled, true);
        Subs.CVar(_cfg, PlanetCVars.SiteStashIdle, value => _idle = value, true);
        Subs.CVar(_cfg, PlanetCVars.SiteRestoreRange, value => _restoreRange = value, true);
        Subs.CVar(_cfg, PlanetCVars.SiteStashRange, value => _stashRange = value, true);
        Subs.CVar(_cfg, PlanetCVars.SiteStashBudget, value => _budget = value, true);
        Subs.CVar(_cfg, CVars.NetMaxUpdateRange, value => _pvsRange = value, true);

        InitializeRegions();
        SubscribeLocalEvent<EntityTerminatingEvent>(OnTerminating);
    }

    /// <summary>Forgets a paused body that is deleted before it is woken, as with a wreck cleaned up in stasis.</summary>
    private void OnTerminating(ref EntityTerminatingEvent args)
    {
        _slept.Remove(args.Entity.Owner);
    }

    /// <summary>Turned off, everything paused wakes at once and nothing is watched any more.</summary>
    private void OnEnabled(bool enabled)
    {
        _enabled = enabled;
        if (enabled)
            return;

        foreach (var region in _regions)
        {
            foreach (var uid in region.Paused)
            {
                WakeEntity(uid);
            }
        }

        _regions.Clear();
        _registered.Clear();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!_enabled)
            return;

        _watch.Restart();
        _tickWork = string.Empty;
        if (_timing.CurTime >= _nextEvaluate)
        {
            _nextEvaluate = _timing.CurTime + EvaluateEvery;
            RegisterPreloaded();
            Evaluate();
        }

        DoWork();
        if (_watch.Elapsed.TotalMilliseconds > WorstTickMs)
        {
            WorstTickMs = _watch.Elapsed.TotalMilliseconds;
            WorstTickWork = _tickWork;
        }
    }

    /// <summary>Decides, from where everyone is, which regions to wake and which have been left alone long enough to pause.</summary>
    private void Evaluate()
    {
        var now = _timing.CurTime;
        _sweeping = true;

        // A planet's regions sit together, so its ground and viewers are looked up once.
        var ground = EntityUid.Invalid;
        var network = EntityUid.Invalid;
        var gone = false;
        _viewers.Clear();
        for (var i = _regions.Count - 1; i >= 0; i--)
        {
            var region = _regions[i];
            if (region.Ground != ground)
            {
                ground = region.Ground;
                gone = TerminatingOrDeleted(ground);
            }

            if (gone)
            {
                _regions.RemoveAt(i);
                continue;
            }

            if (region.Network != network)
            {
                network = region.Network;
                _viewers.Clear();
                _viewers.AddRange(_dormancy.Viewers(network));
            }

            region.Distance = Nearest(region.Box, _viewers);
            switch (region.State)
            {
                case WGStashState.Awake:
                    if (region.Protected || region.Distance <= _stashRange)
                    {
                        region.IdleSince = null;
                        region.StashNow = false;
                    }
                    else if (region.StashNow || region.IdleSince is { } since && (now - since).TotalSeconds >= _idle)
                    {
                        region.State = WGStashState.Stashing;
                        region.Pending.Clear();
                        region.Paused.Clear();
                        region.Cursor = 0;
                        region.Gathered = false;
                    }
                    else
                    {
                        region.IdleSince ??= now;
                    }
                    break;
                case WGStashState.Stashing:
                case WGStashState.Stashed:
                    if (region.Distance <= _restoreRange)
                    {
                        region.State = WGStashState.Waking;
                        region.Pending.Clear();
                        region.Cursor = 0;
                    }
                    break;
            }

            _working |= region.State is WGStashState.Stashing or WGStashState.Waking;
        }
    }

    /// <summary>Wakes regions nearest first, then pauses and sweeps, within the tick's budget.</summary>
    private void DoWork()
    {
        if (_working)
        {
            WakeAndPause();
            if (_working)
                return;
        }

        if (_sweeping)
            SweepPaused();
    }

    /// <summary>Wakes and pauses what the last look decided to; <see cref="_working"/> stays on if the budget ran out first.</summary>
    private void WakeAndPause()
    {
        _work.Clear();
        foreach (var region in _regions)
        {
            if (region.State == WGStashState.Waking)
                _work.Add(region);
        }

        _work.Sort(static (a, b) => a.Distance.CompareTo(b.Distance));

        // Someone about to see a region gets all of it this tick, whatever it costs.
        var urgent = _pvsRange + BiomeChunk;
        foreach (var region in _work)
        {
            _tickWork += $" wake {region.Label};";
            var now = region.Distance <= urgent;
            while (region.Cursor < region.Paused.Count)
            {
                if (!now && OverBudget())
                    return;

                var end = Math.Min(region.Paused.Count, region.Cursor + Slice);
                for (; region.Cursor < end; region.Cursor++)
                {
                    WakeEntity(region.Paused[region.Cursor]);
                }
            }

            region.State = WGStashState.Awake;
            region.Paused.Clear();
            region.Cursor = 0;
            region.IdleSince = null;
            region.StashNow = false;
        }

        foreach (var region in _regions)
        {
            if (region.State != WGStashState.Stashing)
                continue;

            if (OverBudget())
                return;

            _tickWork += $" pause {region.Label};";
            if (!region.Gathered)
            {
                Gather(region);
                region.Gathered = true;
            }

            while (region.Cursor < region.Pending.Count)
            {
                if (OverBudget())
                    return;

                var end = Math.Min(region.Pending.Count, region.Cursor + Slice);
                for (; region.Cursor < end; region.Cursor++)
                {
                    Pause(region, region.Pending[region.Cursor]);
                }
            }

            region.State = WGStashState.Stashed;
            region.Pending.Clear();
            region.Cursor = 0;
            region.NextSweep = _timing.CurTime + SweepEvery;
        }

        _working = false;
    }

    /// <summary>
    /// Whatever has turned up in a paused region since, such as an event's spawn, is paused with it.
    /// <see cref="_sweeping"/> stays on if the budget ran out first.
    /// </summary>
    private void SweepPaused()
    {
        foreach (var region in _regions)
        {
            if (region.State != WGStashState.Stashed || _timing.CurTime < region.NextSweep)
                continue;

            if (OverBudget())
                return;

            region.NextSweep = _timing.CurTime + SweepEvery;
            _tickWork += $" sweep {region.Label};";
            Gather(region);
            foreach (var uid in region.Pending)
            {
                Pause(region, uid);
            }

            region.Pending.Clear();
        }

        _sweeping = false;
    }

    private bool OverBudget()
    {
        return _watch.Elapsed.TotalMilliseconds >= _budget;
    }

    /// <summary>The latest a paused time field may be: far enough that a round's worth of pauses can be added to it.</summary>
    private static readonly TimeSpan Farthest = TimeSpan.FromDays(36500);

    /// <summary>Pauses one entity and remembers it; one paused already, by its map or anyone else, is left to them.</summary>
    internal void Pause(WGStashRegion region, EntityUid uid)
    {
        if (PauseEntity(uid))
            region.Paused.Add(uid);
    }

    /// <summary>Pauses one entity, which puts its body to sleep; false if it is going or paused already, by its map or anyone else.</summary>
    public bool PauseEntity(EntityUid uid)
    {
        if (!_metaQuery.TryComp(uid, out var meta) || meta.EntityLifeStage >= EntityLifeStage.Terminating || meta.EntityPaused)
            return false;

        // A proximity trigger's times can sit at the end of time (the trigger parks them there, and the offset serializer
        // caps them there), and the pause is added to them on waking: that addition overflowed and threw out of the wake.
        if (TryComp<TriggerOnProximityComponent>(uid, out var proximity))
        {
            if (proximity.NextTrigger > Farthest)
                proximity.NextTrigger = Farthest;

            if (proximity.NextVisualUpdate > Farthest)
                proximity.NextVisualUpdate = Farthest;
        }

        var awake = _physicsQuery.TryComp(uid, out var body) && body.Awake && !body.IgnorePaused;
        _meta.SetEntityPaused(uid, true, meta);
        if (awake)
        {
            BodiesSlept++;
            _slept.Add(uid);

            // With physics.sleep_paused_bodies off it would keep its contacts in the solver for the whole pause.
            if (body!.Awake)
                _physics.SetAwake((uid, body), false);
        }

        return true;
    }

    /// <summary>Unpauses one entity; false if it is going, or on a paused map, which unpauses it when it resumes.</summary>
    public bool WakeEntity(EntityUid uid)
    {
        var slept = _slept.Remove(uid);
        if (!_metaQuery.TryComp(uid, out var meta) || meta.EntityLifeStage >= EntityLifeStage.Terminating)
            return false;

        if (_xformQuery.TryComp(uid, out var xform) && xform.MapUid is { } map && map != uid && _metaQuery.TryComp(map, out var mapMeta) && mapMeta.EntityPaused)
            return false;

        _meta.SetEntityPaused(uid, false, meta);

        // The engine wakes the bodies it put to sleep, but not an item on a grid, which stops colliding as it sleeps. Left
        // so, it would lie still on a running belt.
        if (slept && _physicsQuery.TryComp(uid, out var body) && !body.Awake)
            _physics.WakeBody(uid, body: body);

        return true;
    }

    /// <summary>
    /// Lists what a region pauses: everything standing in its box on its layers and grids, and its own hulls whole,
    /// with what each holds; mobs last, so they wake last. Walls and cables, which do nothing a tick, stay as they are.
    /// </summary>
    private void Gather(WGStashRegion region)
    {
        region.Pending.Clear();
        var mobs = new List<EntityUid>();
        var tops = new List<EntityUid>();

        if (region.MobsOnly)
        {
            ListRoaming();
            foreach (var parent in region.Parents)
            {
                if (!_roaming.TryGetValue(parent, out var roaming))
                    continue;

                foreach (var (uid, at) in roaming)
                {
                    if (region.Box.Contains(at) && !region.Claimed.Any(box => box.Contains(at)))
                        mobs.Add(uid);
                }
            }

            foreach (var mob in mobs)
            {
                AddTree(region, mob);
            }

            return;
        }

        // Every parent sits at its map's origin unturned, a layer or a city level, so the box is its own coordinates.
        foreach (var parent in region.Parents)
        {
            if (TerminatingOrDeleted(parent))
                continue;

            _found.Clear();
            _lookup.GetLocalEntitiesIntersecting(parent, region.Box, _found, LookupFlags.Uncontained | LookupFlags.Approximate);
            _biomeQuery.TryComp(parent, out var biome);
            foreach (var uid in _found)
            {
                if (!_xformQuery.TryComp(uid, out var xform)
                    || xform.ParentUid != parent
                    || !region.Box.Contains(xform.LocalPosition)
                    || HasComp<MapGridComponent>(uid)
                    || IsInert(uid, xform)
                    || biome != null && IsBiomeGrown(biome, uid, xform))
                    continue;

                (_mobQuery.HasComp(uid) ? mobs : tops).Add(uid);
            }
        }

        foreach (var hull in region.Hulls)
        {
            if (!TerminatingOrDeleted(hull))
                tops.Add(hull);
        }

        foreach (var top in tops)
        {
            AddTree(region, top);
        }

        foreach (var mob in mobs)
        {
            AddTree(region, mob);
        }
    }

    /// <summary>
    /// Lists the loose mobs once a tick, as many squares of open world come up for pausing or sweeping together. One
    /// paused since is passed over when it comes to be paused again.
    /// </summary>
    private void ListRoaming()
    {
        if (_roamingTick == _timing.CurTick)
            return;

        _roamingTick = _timing.CurTick;
        _roaming.Clear();
        var query = EntityQueryEnumerator<MobStateComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.Anchored)
                continue;

            if (!_roaming.TryGetValue(xform.ParentUid, out var list))
                _roaming[xform.ParentUid] = list = new List<(EntityUid, Vector2)>();
            list.Add((uid, xform.LocalPosition));
        }
    }

    /// <summary>
    /// Adds an entity and all it holds, unless someone is in it: a player, a mind, or a vehicle with a cabin, whose
    /// crew is elsewhere and drives it, stays awake.
    /// </summary>
    private void AddTree(WGStashRegion region, EntityUid root)
    {
        _tree.Clear();
        _tree.Add(root);
        for (var i = 0; i < _tree.Count; i++)
        {
            var uid = _tree[i];
            if (Blocks(uid))
                return;

            var children = Transform(uid).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                _tree.Add(child);
            }
        }

        foreach (var uid in _tree)
        {
            if (uid == root || !IsInert(uid, Transform(uid)))
                region.Pending.Add(uid);
        }
    }

    /// <summary>Whether an entity keeps the whole thing it is part of awake.</summary>
    public bool Blocks(EntityUid uid)
    {
        return HasComp<ActorComponent>(uid)
               || TryComp<MindContainerComponent>(uid, out var mind) && mind.HasMind
               || HasComp<VehicleInteriorComponent>(uid)
               || HasComp<VehicleEnterComponent>(uid);
    }

    /// <summary>An anchored wall, window, door or cable: nothing to pause, as it does nothing a tick.</summary>
    public bool IsInert(EntityUid uid, TransformComponent xform)
    {
        return xform.Anchored && (HasComp<AirtightComponent>(uid) || HasComp<CableComponent>(uid));
    }

    /// <summary>Whether the biome keeps this entity as one of a chunk's own, which the terrain stash looks after.</summary>
    private static bool IsBiomeGrown(BiomeComponent biome, EntityUid uid, TransformComponent xform)
    {
        var tile = xform.LocalPosition.Floored();
        var chunk = new Vector2i(
            (int) MathF.Floor(tile.X / (float) BiomeChunk) * BiomeChunk,
            (int) MathF.Floor(tile.Y / (float) BiomeChunk) * BiomeChunk);
        var all = biome.LoadedEntities;
        return all.TryGetValue(chunk, out var loaded) && loaded.ContainsKey(uid);
    }

    /// <summary>Metres from a region's box to the nearest viewer.</summary>
    private static float Nearest(Box2 box, List<Vector2> viewers)
    {
        if (viewers.Count == 0)
            return float.MaxValue;

        var nearest = float.PositiveInfinity;
        foreach (var viewer in CollectionsMarshal.AsSpan(viewers))
        {
            var dx = MathF.Max(0f, MathF.Max(box.Left - viewer.X, viewer.X - box.Right));
            var dy = MathF.Max(0f, MathF.Max(box.Bottom - viewer.Y, viewer.Y - box.Top));
            nearest = MathF.Min(nearest, dx * dx + dy * dy);
        }

        return MathF.Sqrt(nearest);
    }
}

/// <summary>Where a stash region is between awake and paused.</summary>
public enum WGStashState : byte
{
    Awake,
    Stashing,
    Stashed,
    Waking,
}

/// <summary>
/// One part of a world that sleeps as a whole: a site, a wreck, a camp or a city block on every level. It holds what
/// stands in its box on its layers and grids, and its own hulls whole.
/// </summary>
public sealed class WGStashRegion
{
    public EntityUid Network;
    public EntityUid Ground;
    public string Label = string.Empty;

    /// <summary>The box, in the coordinates every layer of the planet shares.</summary>
    public Box2 Box;

    /// <summary>Layers and grids whose own entities in the box belong to the region.</summary>
    public List<EntityUid> Parents = new();

    /// <summary>Grids that belong to the region whole, such as a wreck's or a camp's ship.</summary>
    public List<EntityUid> Hulls = new();

    /// <summary>Never paused: players spawn in or near it.</summary>
    public bool Protected;

    /// <summary>Holds only the mobs in its box, and none inside <see cref="Claimed"/>: a square of open world.</summary>
    public bool MobsOnly;

    /// <summary>Boxes other regions look after, which a <see cref="MobsOnly"/> region leaves alone.</summary>
    public List<Box2> Claimed = new();

    public WGStashState State;

    /// <summary>Since when nobody has been within stash range; null while someone is.</summary>
    public TimeSpan? IdleSince;

    /// <summary>Paused at the next look if nobody is near, without waiting out the idle time; set when the world forms.</summary>
    public bool StashNow;

    /// <summary>Metres to the nearest viewer at the last look.</summary>
    public float Distance;

    /// <summary>What this region paused, in the order it went: mobs last.</summary>
    public readonly List<EntityUid> Paused = new();

    public readonly List<EntityUid> Pending = new();
    public int Cursor;
    public bool Gathered;
    public TimeSpan NextSweep;
}
