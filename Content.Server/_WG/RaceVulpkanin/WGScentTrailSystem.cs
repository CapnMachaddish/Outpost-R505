using System.Numerics;
using Content.Server._CE.ZLevels.Core;
using Content.Server._WG.BioAugments;
using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Shared._WG.AdminObserver;
using Content.Shared._WG.Liquids;
using Content.Shared._WG.RaceVulpkanin;
using Content.Shared._WG.Stealth;
using Content.Shared.Eye;
using Content.Shared.Forensics.Components;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Gravity;
using Content.Shared.Hands;
using Content.Shared.Inventory;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Mobs.Components;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceVulpkanin;

/// <summary>
/// Remembers where each body with a scent has walked, by tile, for ten minutes. A mark is laid on the tile a body
/// leaves, never on the one it stands on, only on maps a tracker is on, and each trail holds a fixed number of tiles.
/// </summary>
public sealed partial class WGScentTrailSystem : EntitySystem
{
    [Dependency] private CEZLevelsSystem _zLevels = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private WGCloakSystem _cloak = default!;

    /// <summary>Tiles one trail holds before its oldest are dropped.</summary>
    public const int MaxMarks = 600;

    /// <summary>People an item remembers.</summary>
    public const int MaxHolders = 3;

    /// <summary>Tiles from a pool of blood a trail can pass and still be the bleeder's.</summary>
    public const int BloodRange = 2;

    /// <summary>Water this deep washes a scent off.</summary>
    public const float WadeDepth = 0.3f;

    /// <summary>Trails tidied each second.</summary>
    private const int SweepBatch = 8;

    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    /// <summary>A mark younger than this can't be smelled, so a trail never gives away someone standing close by.</summary>
    public static readonly TimeSpan Settle = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan SweepInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan TrackerInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan CreatureInterval = TimeSpan.FromMinutes(1);

    private readonly Dictionary<int, WGScentTrail> _trails = new();
    private readonly Queue<int> _sweep = new();
    private readonly HashSet<EntityUid> _trackedMaps = new();
    private readonly List<(TimeSpan At, WGScentCell Cell)> _oldest = new();
    private readonly List<WGScentCell> _stale = new();
    private int _lastScent;
    private TimeSpan _nextSweep;
    private TimeSpan _nextTrackers;
    private TimeSpan _nextCreatures;

    /// <summary>Trails held now.</summary>
    public int TrailCount => _trails.Count;

    private readonly record struct WGScentCell(EntityUid Grid, Vector2i Tile);

    private sealed class WGScentTrail
    {
        /// <summary>The bleeder's DNA, or null for a creature that has none.</summary>
        public string? Dna;

        public readonly Dictionary<WGScentCell, TimeSpan> Marks = new();
    }

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        SubscribeLocalEvent<BloodstreamComponent, WGBloodLostEvent>(OnBloodLost);
        SubscribeLocalEvent<WGScentSourceComponent, ComponentStartup>(OnSourceStartup);
        SubscribeLocalEvent<WGScentSourceComponent, MoveEvent>(OnMove);
        SubscribeLocalEvent<WGScentSourceComponent, WGLiquidContactEvent>(OnLiquid);
        SubscribeLocalEvent<WGScentSourceComponent, DidEquipHandEvent>(OnPickup);
        SubscribeLocalEvent<WGScentSourceComponent, WGScentWashedEvent>(OnSourceWashed);
        SubscribeLocalEvent<WGItemScentComponent, WGScentWashedEvent>(OnItemWashed);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now >= _nextTrackers)
        {
            _nextTrackers = now + TrackerInterval;
            RefreshTrackedMaps();
        }

        if (now >= _nextSweep)
        {
            _nextSweep = now + SweepInterval;
            Sweep(now);
        }

        if (now >= _nextCreatures)
        {
            _nextCreatures = now + CreatureInterval;
            ForgetCreatures(now);
        }
    }

    /// <summary>Finds the maps a played tracker is on, with the other levels of the same world or ship.</summary>
    public void RefreshTrackedMaps()
    {
        _trackedMaps.Clear();
        var trackers = EntityQueryEnumerator<WGScentTrackerComponent, ActorComponent, TransformComponent>();
        while (trackers.MoveNext(out _, out _, out _, out var xform))
        {
            if (xform.MapUid is not { } map || !_trackedMaps.Add(map) || !_zLevels.TryGetMapNetwork(map, out var network))
                continue;

            foreach (var level in network.Comp.ZLevels.Values)
            {
                if (level is { } uid)
                    _trackedMaps.Add(uid);
            }
        }
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _trails.Clear();
        _sweep.Clear();
        _trackedMaps.Clear();
    }

    private void OnPlayerAttached(PlayerAttachedEvent args)
    {
        if (HasComp<MobStateComponent>(args.Entity) && HasComp<BloodstreamComponent>(args.Entity) && !IsSpirit(args.Entity))
            EnsureComp<WGScentSourceComponent>(args.Entity).Creature = false;
    }

    /// <summary>Gives a bleeding creature a trail of its own, starting where it bleeds once it moves on from there.</summary>
    private void OnBloodLost(Entity<BloodstreamComponent> ent, ref WGBloodLostEvent args)
    {
        if (args.Volume <= 0 || Transform(ent).MapUid is not { } map || !_trackedMaps.Contains(map))
            return;

        if (!TryComp<WGScentSourceComponent>(ent, out var source))
        {
            if (!HasComp<MobStateComponent>(ent) || IsSpirit(ent))
                return;

            source = AddComp<WGScentSourceComponent>(ent);
            source.Creature = true;
        }

        source.LastBled = _timing.CurTime;
    }

    private void OnSourceStartup(Entity<WGScentSourceComponent> ent, ref ComponentStartup args)
    {
        ent.Comp.Scent = ++_lastScent;
        var xform = Transform(ent);
        if (xform.GridUid is not { } grid || xform.ParentUid != grid)
            return;

        ent.Comp.LastGrid = grid;
        ent.Comp.LastTile = xform.LocalPosition.Floored();
    }

    private void OnMove(Entity<WGScentSourceComponent> ent, ref MoveEvent args)
    {
        // Only a body standing on the floor itself leaves anything: not one in a locker, a seat or someone's arms. Where
        // it got in stays unmarked, or it would show who is sitting there.
        var xform = args.Component;
        if (xform.GridUid is not { } grid || xform.ParentUid != grid)
        {
            ent.Comp.LastGrid = EntityUid.Invalid;
            return;
        }

        var tile = xform.LocalPosition.Floored();
        if (tile == ent.Comp.LastTile && grid == ent.Comp.LastGrid)
            return;

        if (ent.Comp.LastGrid.IsValid() && xform.MapUid is { } map)
            Lay(ent, map, new WGScentCell(ent.Comp.LastGrid, ent.Comp.LastTile));

        ent.Comp.LastTile = tile;
        ent.Comp.LastGrid = grid;
    }

    /// <summary>Marks a tile the body has just left. The time on it is when it left, not when it came.</summary>
    private void Lay(Entity<WGScentSourceComponent> ent, EntityUid map, WGScentCell left)
    {
        if (!_trackedMaps.Contains(map) || ent.Comp.Wading || IsUnseen(ent) || IsSealed(ent) || _gravity.IsWeightless(ent.Owner))
            return;

        if (!_trails.TryGetValue(ent.Comp.Scent, out var trail))
        {
            trail = new WGScentTrail { Dna = CompOrNull<DnaComponent>(ent)?.DNA };
            _trails[ent.Comp.Scent] = trail;
            _sweep.Enqueue(ent.Comp.Scent);
        }

        ent.Comp.Used = true;
        trail.Marks[left] = _timing.CurTime;
        if (trail.Marks.Count > MaxMarks)
            DropOldest(trail);
    }

    private void OnLiquid(Entity<WGScentSourceComponent> ent, ref WGLiquidContactEvent args)
    {
        ent.Comp.Wading = args.Column.Depth >= WadeDepth;
        if (ent.Comp.Wading)
            Wash(ent);
    }

    private void OnPickup(Entity<WGScentSourceComponent> ent, ref DidEquipHandEvent args)
    {
        if (HasComp<VirtualItemComponent>(args.Equipped) || IsUnseen(ent) || IsSealed(ent))
            return;

        ent.Comp.Used = true;
        var holders = EnsureComp<WGItemScentComponent>(args.Equipped).Holders;
        holders.Remove(ent.Comp.Scent);
        holders.Add(ent.Comp.Scent);
        if (holders.Count > MaxHolders)
            holders.RemoveAt(0);
    }

    private void OnSourceWashed(Entity<WGScentSourceComponent> ent, ref WGScentWashedEvent args)
    {
        Wash(ent);
    }

    private void OnItemWashed(Entity<WGItemScentComponent> ent, ref WGScentWashedEvent args)
    {
        RemCompDeferred(ent, ent.Comp);
    }

    /// <summary>Ends the body's trail where it is. What it touches and where it walks from now on smells of nobody known.</summary>
    private void Wash(Entity<WGScentSourceComponent> ent)
    {
        if (!ent.Comp.Used)
            return;

        ent.Comp.Scent = ++_lastScent;
        ent.Comp.Used = false;
        ent.Comp.LastGrid = EntityUid.Invalid;
    }

    /// <summary>Whether the body is a ghost or an observer, which never have a scent.</summary>
    private bool IsSpirit(EntityUid uid)
    {
        return HasComp<GhostComponent>(uid) || HasComp<WGAdminObserverComponent>(uid);
    }

    /// <summary>Whether the body is one players aren't shown now: a spirit, a cloaked one, or one off the normal layer.</summary>
    private bool IsUnseen(EntityUid uid)
    {
        return IsSpirit(uid)
               || _cloak.IsCloaked(uid)
               || TryComp<VisibilityComponent>(uid, out var visibility) && (visibility.Layer & (int) VisibilityFlags.Normal) == 0;
    }

    /// <summary>Whether the body is shut in a pressure suit and its helmet.</summary>
    public bool IsSealed(EntityUid uid)
    {
        return _inventory.TryGetSlotEntity(uid, "outerClothing", out var suit) && HasComp<PressureProtectionComponent>(suit)
               && _inventory.TryGetSlotEntity(uid, "head", out var helmet) && HasComp<PressureProtectionComponent>(helmet);
    }

    /// <summary>The scent of a body, or null for one that gives none off now.</summary>
    public int? BodyScent(EntityUid uid)
    {
        if (!TryComp<WGScentSourceComponent>(uid, out var source) || IsUnseen(uid) || IsSealed(uid))
            return null;

        // Picked up, it has to be replaced by the next wash.
        source.Used = true;
        return source.Scent;
    }

    /// <summary>The scent of the last person who held an item, other than whoever is smelling it.</summary>
    public int? ItemScent(EntityUid item, EntityUid smeller)
    {
        if (!TryComp<WGItemScentComponent>(item, out var scents))
            return null;

        var own = CompOrNull<WGScentSourceComponent>(smeller)?.Scent;
        for (var i = scents.Holders.Count - 1; i >= 0; i--)
        {
            if (scents.Holders[i] != own)
                return scents.Holders[i];
        }

        return null;
    }

    /// <summary>The scent of whoever bled into a pool, by the freshest trail of a bleeder that passes it.</summary>
    public int? BloodScent(EntityUid pool, List<string> dna)
    {
        var xform = Transform(pool);
        if (dna.Count == 0 || xform.GridUid is not { } grid)
            return null;

        // A creature's blood carries this in place of DNA.
        var creature = dna.Contains(Loc.GetString("forensics-dna-unknown"));
        var tile = xform.LocalPosition.Floored();
        int? best = null;
        var newest = TimeSpan.Zero;
        foreach (var (scent, trail) in _trails)
        {
            if (trail.Dna == null ? !creature : !dna.Contains(trail.Dna))
                continue;

            for (var x = -BloodRange; x <= BloodRange; x++)
            for (var y = -BloodRange; y <= BloodRange; y++)
            {
                if (!trail.Marks.TryGetValue(new WGScentCell(grid, tile + new Vector2i(x, y)), out var at)
                    || _timing.CurTime - at > Lifetime || best != null && at <= newest)
                    continue;

                best = scent;
                newest = at;
            }
        }

        return best;
    }

    /// <summary>Adds the wisps of a scent that lie within a range of a spot on a grid.</summary>
    public void GetWisps(int scent, EntityUid grid, Vector2 position, int range, List<WGWisp> wisps)
    {
        if (!_trails.TryGetValue(scent, out var trail))
            return;

        var centre = position.Floored();
        for (var x = -range; x <= range; x++)
        for (var y = -range; y <= range; y++)
        {
            var tile = centre + new Vector2i(x, y);
            if (x * x + y * y > range * range || !trail.Marks.TryGetValue(new WGScentCell(grid, tile), out var at))
                continue;

            var age = _timing.CurTime - at;
            if (age >= Settle && age < Lifetime)
                wisps.Add(new WGWisp(new Vector2(tile.X + 0.5f, tile.Y + 0.5f), Strength(age)));
        }
    }

    /// <summary>Tiles a scent is on.</summary>
    public int CountMarks(int scent)
    {
        return _trails.TryGetValue(scent, out var trail) ? trail.Marks.Count : 0;
    }

    /// <summary>In four steps, so a trail is only sent again when it has visibly faded.</summary>
    private static float Strength(TimeSpan age)
    {
        if (age < TimeSpan.FromMinutes(1))
            return 1f;
        if (age < TimeSpan.FromMinutes(3))
            return 0.75f;
        return age < TimeSpan.FromMinutes(6) ? 0.5f : 0.25f;
    }

    /// <summary>Drops a quarter of a full trail, its oldest tiles, so this runs once in many steps.</summary>
    private void DropOldest(WGScentTrail trail)
    {
        _oldest.Clear();
        foreach (var (cell, at) in trail.Marks)
        {
            _oldest.Add((at, cell));
        }

        _oldest.Sort(static (a, b) => a.At.CompareTo(b.At));
        for (var i = 0; i < MaxMarks / 4; i++)
        {
            trail.Marks.Remove(_oldest[i].Cell);
        }
    }

    /// <summary>Drops expired marks a few trails at a time, and the trails that held nothing else.</summary>
    private void Sweep(TimeSpan now)
    {
        for (var i = Math.Min(SweepBatch, _sweep.Count); i > 0; i--)
        {
            var scent = _sweep.Dequeue();
            if (!_trails.TryGetValue(scent, out var trail))
                continue;

            _stale.Clear();
            foreach (var (cell, at) in trail.Marks)
            {
                if (now - at >= Lifetime)
                    _stale.Add(cell);
            }

            foreach (var cell in _stale)
            {
                trail.Marks.Remove(cell);
            }

            if (trail.Marks.Count == 0)
                _trails.Remove(scent);
            else
                _sweep.Enqueue(scent);
        }
    }

    private void ForgetCreatures(TimeSpan now)
    {
        var sources = EntityQueryEnumerator<WGScentSourceComponent>();
        while (sources.MoveNext(out var uid, out var source))
        {
            if (source.Creature && now - source.LastBled >= Lifetime)
                RemCompDeferred(uid, source);
        }
    }
}
