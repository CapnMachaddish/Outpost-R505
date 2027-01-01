using Content.Server._WG.Dormancy;
using Content.Server._WG.NpcCrew.Components;
using Content.Shared._Mono.ShipRepair.Components;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Damage;
using Content.Shared.Mobs.Components;
using Content.Shared.Repairable;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.NpcCrew.Systems;

/// <summary>
/// Standing repair: a ship that loses a tile or a recorded structure, or has something repairable damaged, is marked,
/// and its crew's hands able to repair mend it with no order queued until nothing is left to do. A marked ship is
/// looked at once every few seconds and a crew works at most <see cref="ConcurrentJobs"/> jobs, however much is broken.
/// </summary>
public sealed partial class WGCrewWorkSystem
{
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private WGDormancySystem _dormancy = default!;

    /// <summary>Seconds between looks at a marked ship, one ship a look, so a fleet's repair scans never share a tick.</summary>
    private const float StandingEvery = 0.5f;

    /// <summary>
    /// How long after the first hit a ship is first looked at, so a salvo makes one look and not one per hit.
    /// </summary>
    private static readonly TimeSpan StandingSettle = TimeSpan.FromSeconds(3);

    /// <summary>How long a ship with work still left waits for its next look.</summary>
    private static readonly TimeSpan StandingRetry = TimeSpan.FromSeconds(5);

    /// <summary>Marked ships and when each is next looked at.</summary>
    private readonly Dictionary<EntityUid, TimeSpan> _damaged = new();
    private readonly List<EntityUid> _standing = new();
    private readonly HashSet<string> _standingGroups = new();
    private bool _standingRepair;
    private float _standingTimer;
    private readonly Stack<EntityUid> _hurtWalk = new();

    /// <summary>Repairable things that took damage and may still have it, wherever they are.</summary>
    private readonly HashSet<EntityUid> _hurt = new();

    /// <summary>Ships whose things damaged before <see cref="_hurt"/> could hear of it, as on a saved ship, were looked up.</summary>
    private readonly HashSet<EntityUid> _hurtRead = new();

    /// <summary>The damaged things of <see cref="_hurtOnGrid"/>, read once per <see cref="Advance"/>.</summary>
    private readonly List<EntityUid> _hurtOn = new();
    private EntityUid? _hurtOnGrid;
    private readonly List<EntityUid> _hurtGone = new();

    private void InitializeStanding()
    {
        Subs.CVar(_config, NpcCrewCVars.StandingRepair, value => _standingRepair = value, true);
        SubscribeLocalEvent<TileChangedEvent>(OnStandingTileChanged);
        SubscribeLocalEvent<ShipRepairableComponent, EntityTerminatingEvent>(OnStandingStructureGone);
        SubscribeLocalEvent<RepairableComponent, DamageChangedEvent>(OnStandingDamaged);
    }

    private void OnStandingTileChanged(ref TileChangedEvent args)
    {
        MarkDamaged(args.Entity);
    }

    private void OnStandingStructureGone(Entity<ShipRepairableComponent> ent, ref EntityTerminatingEvent args)
    {
        MarkDamaged(Transform(ent).GridUid);
    }

    private void OnStandingDamaged(Entity<RepairableComponent> ent, ref DamageChangedEvent args)
    {
        if (HasComp<MobStateComponent>(ent))
            return;

        // Damage set outright carries no delta, so what it has now is read.
        if (args.Damageable.TotalDamage > 0)
            _hurt.Add(ent);

        if (args.DamageIncreased)
            MarkDamaged(Transform(ent).GridUid);
    }

    /// <summary>
    /// The repairable things on the ship that have damage, from those heard to take it. All that is aboard is walked
    /// only once per ship, for damage older than this system. Read once per <see cref="Advance"/>.
    /// </summary>
    private List<EntityUid> HurtOn(EntityUid grid)
    {
        if (_hurtOnGrid == grid)
            return _hurtOn;

        _hurtOnGrid = grid;
        _hurtOn.Clear();
        if (_hurtRead.Add(grid))
        {
            _hurtWalk.Clear();
            _hurtWalk.Push(grid);
            while (_hurtWalk.TryPop(out var parent))
            {
                var children = Transform(parent).ChildEnumerator;
                while (children.MoveNext(out var uid))
                {
                    _hurtWalk.Push(uid);
                    if (HasComp<RepairableComponent>(uid) && TryComp<DamageableComponent>(uid, out var hurt) && hurt.TotalDamage > 0
                        && !HasComp<MobStateComponent>(uid))
                        _hurt.Add(uid);
                }
            }
        }

        _hurtGone.Clear();
        foreach (var uid in _hurt)
        {
            if (TerminatingOrDeleted(uid) || !HasComp<RepairableComponent>(uid)
                || !TryComp<DamageableComponent>(uid, out var damage) || damage.TotalDamage <= 0)
            {
                _hurtGone.Add(uid);
                continue;
            }

            if (!Paused(uid) && Transform(uid).GridUid == grid)
                _hurtOn.Add(uid);
        }

        foreach (var uid in _hurtGone)
        {
            _hurt.Remove(uid);
        }

        return _hurtOn;
    }

    /// <summary>Marks a ship with a repair record as having something to mend.</summary>
    private void MarkDamaged(EntityUid? grid)
    {
        if (_standingRepair && grid is { } uid && !_damaged.ContainsKey(uid) && HasComp<ShipRepairDataComponent>(uid)
            && MetaData(uid).EntityLifeStage == EntityLifeStage.MapInitialized)
            _damaged[uid] = _timing.CurTime + StandingSettle;
    }

    /// <summary>
    /// Hands the crews of marked ships repair jobs, and unmarks a ship once nothing is left or nobody can.
    /// </summary>
    private void UpdateStanding()
    {
        if (!_standingRepair)
        {
            _damaged.Clear();
            _standing.Clear();
            return;
        }

        var now = _timing.CurTime;
        if (_standing.Count == 0)
        {
            foreach (var (marked, due) in _damaged)
            {
                if (now >= due)
                    _standing.Add(marked);
            }
        }

        var objectives = EntityManager.System<WGCrewObjectiveSystem>();
        // One ship a look; one that turns out to have gone, or was mended meanwhile, doesn't count.
        while (_standing.Count > 0)
        {
            var grid = _standing[^1];
            _standing.RemoveAt(_standing.Count - 1);
            if (!_damaged.ContainsKey(grid))
                continue;

            if (TerminatingOrDeleted(grid) || !HasComp<MapGridComponent>(grid))
            {
                _damaged.Remove(grid);
                _hurtRead.Remove(grid);
                continue;
            }

            _damaged[grid] = now + StandingRetry;
            if (!_dormancy.IsActive(grid))
                continue;

            _standingGroups.Clear();
            var query = EntityQueryEnumerator<WGCrewComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var crew, out var xform))
            {
                if ((crew.Post?.EntityId ?? xform.GridUid) == grid && _mobs.IsAlive(uid)
                    && (_capabilities.Has(uid, WorkSkill) || _capabilities.Has(uid, RepairSkill)))
                    _standingGroups.Add(crew.Group);
            }

            var left = false;
            foreach (var group in _standingGroups)
            {
                // A queued work order already hands out this crew's jobs.
                if (objectives.TryGetQueue(grid, group, out var queue) && queue.Count > 0
                    && queue[0].Kind is WGCrewObjectiveKind.Repair or WGCrewObjectiveKind.Resupply
                        or WGCrewObjectiveKind.Salvage or WGCrewObjectiveKind.Loot)
                {
                    left = true;
                    continue;
                }

                var status = Advance(grid, group, WGCrewObjectiveKind.Repair, grid);
                if (_numob.Tracing)
                    _numob.TraceEntity(grid, "repair", $"{group} {status}");
                if (status != "complete")
                    left = true;
            }

            if (!left)
                _damaged.Remove(grid);
            return;
        }
    }
}
