using System.Numerics;
using Content.Server._WG.Dormancy;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Components.Fire;
using Content.Server._WG.Numob;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Fluids.Components;
using Content.Server.NPC.HTN;
using Content.Shared._WG.CCVar;
using Content.Shared.Atmos.Components;
using Content.Shared.Cabinet;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.CombatMode;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.NpcCrew.Systems;

/// <summary>
/// Crew fire fighting: a crewed ship with a fire on board sends its fire fighters (<see cref="WGCrewFireFighterComponent"/>)
/// to it. Each gets an extinguisher it carries, one lying about or one in a locker or wall cabinet, stands off the
/// flames, takes the safety off and sprays them the way a player clicks, until the fire is out. One from a wall
/// cabinet goes back in it.
/// </summary>
public sealed partial class WGCrewFireSystem : EntitySystem, IMobJob
{
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ItemToggleSystem _toggle = default!;
    [Dependency] private MobErrandSystem _errands = default!;
    [Dependency] private MobHazardSystem _hazard = default!;
    [Dependency] private WGCrewTaskBoardSystem _board = default!;
    [Dependency] private MobInventorySystem _mobInventory = default!;
    [Dependency] private MobItemUseSystem _items = default!;
    [Dependency] private MobNeedSystem _needs = default!;
    [Dependency] private MobJobSystem _mobJobs = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private NumobSystem _numob = default!;
    [Dependency] private OpenableSystem _openable = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCrewPlannerSystem _planner = default!;
    [Dependency] private WGCrewSystem _crew = default!;
    [Dependency] private WGCrewWeaponSystem _weapons = default!;
    [Dependency] private WGDormancySystem _dormancy = default!;
    [Dependency] private FlammableSystem _flammable = default!;

    private const string JobName = "CrewFire";
    private const string TraceKind = "crew-fire";

    /// <summary>Retry key of a fire fighter's search for an extinguisher.</summary>
    private const string ToolKey = "CrewFireTool";

    /// <summary>How near a fire fighter stands to take or put back an extinguisher.</summary>
    private const float Reach = SharedInteractionSystem.InteractionRange;

    /// <summary>How far past its stand range it still counts as arrived at a burning tile.</summary>
    private const float StandSlack = 0.25f;

    private static readonly IReadOnlyCollection<string> JobStages = MobJobSystem.StagesOf<WGCrewFireStage>();

    private readonly Dictionary<EntityUid, FireJob> _jobs = new();

    /// <summary>Cabinet extinguishers a fire fighter still holds after its job ended early, and their cabinets.</summary>
    private readonly Dictionary<EntityUid, (EntityUid Extinguisher, EntityUid Origin)> _owed = new();
    private readonly List<EntityUid> _owedScratch = new();

    /// <summary>Burning tiles a fire fighter could not reach, and until when it leaves each.</summary>
    private readonly Dictionary<(EntityUid Mob, EntityUid Grid, Vector2i Tile), TimeSpan> _skipped = new();

    private readonly List<EntityUid> _burning = new();
    private readonly List<Vector2i> _hot = new();

    /// <summary>The fire fighter whose extinguisher is being chosen, who braves the fire meanwhile.</summary>
    private EntityUid? _choosing;

    /// <summary>The last reason each crewman was left out of the fire jobs, so the trace names a reason once.</summary>
    private readonly Dictionary<EntityUid, string> _passedOver = new();

    /// <summary>Burning tiles by grid, from <see cref="RefreshFires"/>.</summary>
    private readonly Dictionary<EntityUid, List<Vector2i>> _fires = new();

    /// <summary>A burning thing on each burning tile, from <see cref="RefreshFires"/>: what a spray has to put out.</summary>
    private readonly Dictionary<(EntityUid Grid, Vector2i Tile), EntityUid> _fireAt = new();

    private readonly List<(EntityUid Uid, WGCrewFireFighterComponent Comp, WGCrewComponent Crew, TransformComponent Xform,
        float Distance)> _fighters = new();
    private readonly List<EntityUid> _staleFires = new();
    private GameTick _firesTick;
    private readonly List<(EntityUid Mob, FireJob Job)> _scratch = new();
    private readonly List<(EntityUid, EntityUid, Vector2i)> _expired = new();
    private float _sweep;
    private int _shipsPerSweep;
    private float _timer;
    private bool _phased;
    private int _nextId;

    string IMobJob.JobName => JobName;
    int IMobJob.Priority => 70;
    MobJobCategory IMobJob.Category => MobJobCategory.Emergency;
    MobAbility IMobJob.Requires(EntityUid mob) => MobAbility.Hands | MobAbility.Walks;

    /// <summary>A fire that has spread is more pressing: up to three times as much at ten burning tiles.</summary>
    float IMobJob.Urgency(EntityUid mob)
    {
        return _jobs.TryGetValue(mob, out var job) && _fires.TryGetValue(job.Grid, out var tiles)
            ? 1f + MathF.Min(tiles.Count, 10) / 5f
            : 1f;
    }
    IReadOnlyCollection<string> IMobJob.Stages => JobStages;
    string IMobJob.Stage(EntityUid mob) => Stage(mob).ToString();
    int IMobJob.Revision(EntityUid mob) => _jobs.TryGetValue(mob, out var job) ? job.Revision : 0;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_config, NpcCrewCVars.FireSweep, value => _sweep = value, true);
        Subs.CVar(_config, NpcCrewCVars.FireShipsPerSweep, value => _shipsPerSweep = value, true);
        SubscribeLocalEvent<WGCrewFireFighterComponent, PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<WGCrewFireFighterComponent, MobBravesFireEvent>(OnBravesFire);
        SubscribeLocalEvent<WGCrewFireFighterComponent, MobHazardAheadEvent>(OnHazardAhead);
        SubscribeLocalEvent<Content.Shared.GameTicking.RoundRestartCleanupEvent>(_ =>
        {
            _jobs.Clear();
            _owed.Clear();
            _skipped.Clear();
            _passedOver.Clear();
            _burning.Clear();
            _timer = 0f;
            _phased = false;
        });
    }

    private void OnPlayerAttached(Entity<WGCrewFireFighterComponent> ent, ref PlayerAttachedEvent args)
    {
        _owed.Remove(ent);
        if (_jobs.TryGetValue(ent, out var job))
            EndJob(ent, job, "player");
    }

    /// <summary>
    /// A fire fighter choosing or fetching an extinguisher may cross a tile fire and its heat and smoke, and one
    /// spraying may stand in the heat and smoke at the fire's edge. A crewman on fire braves nothing and gets out first.
    /// </summary>
    private void OnBravesFire(Entity<WGCrewFireFighterComponent> ent, ref MobBravesFireEvent args)
    {
        if (TryComp<FlammableComponent>(ent, out var flammable) && flammable.OnFire)
            return;

        var stage = Stage(ent);
        if (_choosing == ent.Owner || stage == WGCrewFireStage.Fetch)
        {
            args.Fire = true;
            args.Smoke = true;
        }
        else if (stage == WGCrewFireStage.Spray)
            args.Smoke = true;
    }

    /// <summary>A fire fighter held short of the fire with a burning tile in spray reach has arrived.</summary>
    private void OnHazardAhead(Entity<WGCrewFireFighterComponent> ent, ref MobHazardAheadEvent args)
    {
        if (Stage(ent) != WGCrewFireStage.Spray
            || !_jobs.TryGetValue(ent, out var job)
            || !TryComp<MapGridComponent>(job.Grid, out var grid))
            return;

        var reach = TryComp<SprayComponent>(job.Extinguisher, out var spray) ? spray.SprayDistance : job.StandRange;
        if (TryAim(ent, job.Grid, grid, reach, out _))
            args.Arrived = true;
    }

    /// <summary>Whether the crewman is on a fire job.</summary>
    public bool HasJob(EntityUid mob) => _jobs.ContainsKey(mob);

    /// <summary>Whether the ship burns, a fire on deck or a crewman on fire. Fills the tiles <see cref="MayFight"/> reads.</summary>
    public bool Burns(EntityUid grid) => FillHot(grid);

    /// <summary>Wake eligible firefighters when a ship burns, including before the first assignment.</summary>
    public bool NeedsFirefighter(EntityUid mob, EntityUid grid)
    {
        if (_sweep <= 0f || !CouldFight(mob, grid))
            return false;

        RefreshFires();
        return _fires.ContainsKey(grid);
    }

    /// <summary>How many crewmen fight fires on the ship.</summary>
    public int Hands(EntityUid grid)
    {
        var count = 0;
        foreach (var job in _jobs.Values)
        {
            if (job.Grid == grid && !job.Returning)
                count++;
        }

        return count;
    }

    /// <summary>Whether a crewman of this ship fights fires at all: a fire fighter on the ship, on no console duty.</summary>
    public bool CouldFight(EntityUid mob, EntityUid grid)
    {
        return TryComp<WGCrewFireFighterComponent>(mob, out var comp) && TryComp<WGCrewComponent>(mob, out var crew)
               && !comp.SkipDuties.Contains(crew.Duty) && Transform(mob).GridUid == grid
               && (crew.Post?.EntityId ?? grid) == grid;
    }

    /// <summary>
    /// Whether a free fire fighter of this ship has a burning tile that still wants hands, after <see cref="Burns"/>.
    /// </summary>
    public bool MayFight(EntityUid mob, EntityUid grid)
    {
        return TryComp<WGCrewFireFighterComponent>(mob, out var comp) && TryComp<WGCrewComponent>(mob, out var crew)
               && TryComp<MapGridComponent>(grid, out var gridComp) && !_jobs.ContainsKey(mob)
               && Transform(mob).GridUid == grid && (crew.Post?.EntityId ?? grid) == grid && Free(mob, comp, crew)
               && PickTile((mob, comp), grid, gridComp, Transform(mob), out _);
    }

    /// <summary>The step the crewman's fire job is at, None with none.</summary>
    public WGCrewFireStage Stage(EntityUid mob)
    {
        if (!_jobs.TryGetValue(mob, out var job))
            return WGCrewFireStage.None;

        if (job.Returning)
            return WGCrewFireStage.Return;

        return _hands.IsHolding(mob, job.Extinguisher, out _) ? WGCrewFireStage.Spray : WGCrewFireStage.Fetch;
    }

    bool IMobJob.Goal(EntityUid mob, out EntityCoordinates goal, out float? range)
    {
        goal = default;
        range = Reach;
        if (!_jobs.TryGetValue(mob, out var job) || TerminatingOrDeleted(job.Extinguisher))
            return false;

        switch (Stage(mob))
        {
            case WGCrewFireStage.Fetch:
                goal = _items.TakeSpot(job.Extinguisher);
                // A cabinet sits a tile off its spot: the walk ends close enough to reach into it.
                range = _items.TakeRange(job.Extinguisher);
                return true;
            case WGCrewFireStage.Spray:
                if (!TryComp<MapGridComponent>(job.Grid, out var grid))
                    return false;

                goal = _maps.GridTileToLocal(job.Grid, grid, job.Tile);
                range = job.StandRange;
                return true;
            case WGCrewFireStage.Return:
                if (job.Origin is not { } origin || TerminatingOrDeleted(origin))
                    return false;

                goal = _items.PointSpot(origin);
                range = _items.PointRange(origin);
                return true;
        }

        return false;
    }

    HTNOperatorStatus IMobJob.Act(EntityUid mob, string stage)
    {
        if (!_jobs.TryGetValue(mob, out var job))
            return HTNOperatorStatus.Finished;

        switch (stage)
        {
            case nameof(WGCrewFireStage.Fetch):
                Fetch(mob, job);
                break;
            case nameof(WGCrewFireStage.Spray):
                return Spray(mob, job);
            case nameof(WGCrewFireStage.Return):
                PutBack(mob, job);
                break;
        }

        return HTNOperatorStatus.Finished;
    }

    void IMobJob.GoalUnreachable(EntityUid mob, MobJobFailure failure)
    {
        if (!_jobs.TryGetValue(mob, out var job))
            return;

        // An extinguisher it found no way to is passed over, so the next pick is another it can reach.
        if (failure == MobJobFailure.NoPath && !_hands.IsHolding(mob, job.Extinguisher, out _))
            _items.RejectUnreachable(mob, job.Extinguisher);

        Defer(mob, job, failure);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_sweep <= 0f)
            return;

        if (!_phased)
        {
            _phased = true;
            _timer = _random.NextFloat() * _sweep;
        }

        _timer += frameTime;
        if (_timer < _sweep)
            return;

        _timer = 0f;
        CheckJobs();
        ForgetSkipped();
        AssignJobs();
        ReturnOwed();
    }

    #region Assignment

    /// <summary>Hands fire jobs on burning ships, a few ships a sweep.</summary>
    private void AssignJobs()
    {
        if (_burning.Count == 0)
        {
            RefreshFires();
            _burning.AddRange(_fires.Keys);
        }

        for (var i = 0; i < _shipsPerSweep && _burning.Count > 0; i++)
        {
            var grid = _burning[^1];
            _burning.RemoveAt(_burning.Count - 1);
            if (!TerminatingOrDeleted(grid) && _dormancy.IsActive(grid))
                AssignGrid(grid);
        }
    }

    /// <summary>Gives each free fire fighter of the ship's crew a fire that still wants hands, and an extinguisher.</summary>
    private void AssignGrid(EntityUid grid)
    {
        if (!TryComp<MapGridComponent>(grid, out var gridComp) || !FillHot(grid))
            return;

        var now = _timing.CurTime;
        // The nearest free hand first, so the one beside the fire takes it before one across the ship. One shut in a
        // part of the ship it can't walk out of is left out.
        _fighters.Clear();
        var fires = _fires.TryGetValue(grid, out var burning) && burning.Count > 0 ? burning : null;
        var query = EntityQueryEnumerator<WGCrewFireFighterComponent, WGCrewComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var crew, out var xform))
        {
            if (xform.GridUid != grid || _jobs.ContainsKey(uid))
                continue;

            if ((crew.Post?.EntityId ?? grid) != grid)
            {
                PassedOver(uid, "posted to another grid");
                continue;
            }

            if (!_planner.Reachable(grid, xform.Coordinates))
            {
                PassedOver(uid, "shut in");
                continue;
            }

            var at = _maps.TileIndicesFor(grid, gridComp, xform.Coordinates);
            var nearest = float.MaxValue;
            if (fires != null)
            {
                foreach (var fire in fires)
                {
                    nearest = MathF.Min(nearest, (fire - at).LengthSquared);
                }
            }

            _fighters.Add((uid, comp, crew, xform, nearest));
        }

        _fighters.Sort((a, b) => a.Distance.CompareTo(b.Distance));
        foreach (var (uid, comp, crew, xform, _) in _fighters)
        {
            if (_jobs.ContainsKey(uid))
                continue;

            if (Unfit(uid, comp, crew) is { } unfit)
            {
                PassedOver(uid, unfit);
                continue;
            }

            if (!_errands.MayRetry(uid, ToolKey))
            {
                PassedOver(uid, "found no extinguisher a moment ago");
                continue;
            }

            if (!_board.MayTake(uid, WGCrewTask.Fire))
            {
                PassedOver(uid, "kept on another task");
                continue;
            }

            if (!PickTile((uid, comp), grid, gridComp, xform, out var tile))
            {
                PassedOver(uid, "every burning tile has its fighters");
                continue;
            }

            if (FindExtinguisher((uid, comp), grid, tile) is not { } extinguisher)
            {
                _errands.HoldRetry(uid, ToolKey, comp.NoToolRetry);
                PassedOver(uid, "no extinguisher");
                continue;
            }

            var reach = TryComp<SprayComponent>(extinguisher, out var spray) ? spray.SprayDistance : comp.StandRange;
            var job = new FireJob(++_nextId, grid, tile, extinguisher, now, MathF.Min(comp.StandRange, reach - 0.5f));
            if (!_errands.TryClaim(uid, extinguisher, MobClaimPurpose.Transport, revision: job.Id))
            {
                PassedOver(uid, $"extinguisher {GetNetEntity(extinguisher).Id} claimed by another");
                continue;
            }

            _passedOver.Remove(uid);

            // Still holding one it owes a cabinet: it goes back there once this fire is out.
            if (_owed.TryGetValue(uid, out var owed) && owed.Extinguisher == extinguisher)
            {
                job.Origin = owed.Origin;
                _owed.Remove(uid);
            }

            _jobs[uid] = job;
            _mobJobs.Invalidate(uid);
            _numob.TraceNote(uid, TraceKind, $"start {tile} with {GetNetEntity(extinguisher).Id}");
        }
    }

    /// <summary>
    /// Sends each fire fighter that still holds a cabinet extinguisher from a job that ended early, as by a fight, back
    /// to put it in its cabinet once it is free.
    /// </summary>
    private void ReturnOwed()
    {
        if (_owed.Count == 0)
            return;

        var now = _timing.CurTime;
        _owedScratch.Clear();
        _owedScratch.AddRange(_owed.Keys);
        foreach (var mob in _owedScratch)
        {
            var (extinguisher, origin) = _owed[mob];
            if (TerminatingOrDeleted(mob) || TerminatingOrDeleted(origin) || TerminatingOrDeleted(extinguisher)
                || !_hands.IsHolding(mob, extinguisher, out _) || HasComp<ActorComponent>(mob)
                || Transform(origin).GridUid is not { } grid)
            {
                _owed.Remove(mob);
                continue;
            }

            if (_jobs.ContainsKey(mob) || !TryComp<WGCrewFireFighterComponent>(mob, out var comp)
                || !TryComp<WGCrewComponent>(mob, out var crew) || !Free(mob, comp, crew))
                continue;

            var job = new FireJob(++_nextId, grid, default, extinguisher, now, comp.StandRange)
            {
                Origin = origin,
                Returning = true,
            };
            if (!_errands.TryClaim(mob, extinguisher, MobClaimPurpose.Transport, revision: job.Id))
                continue;

            _owed.Remove(mob);
            _jobs[mob] = job;
            _mobJobs.Invalidate(mob);
            _numob.TraceNote(mob, TraceKind, "putting back after an early end");
        }
    }

    /// <summary>Whether the crewman is free to fight a fire: awake, off the shuttle console and guns, not fighting or burning.</summary>
    private bool Free(EntityUid uid, WGCrewFireFighterComponent comp, WGCrewComponent crew)
    {
        return Unfit(uid, comp, crew) == null;
    }

    /// <summary>Why the crewman is not free to fight a fire, for the trace. Null when free.</summary>
    private string? Unfit(EntityUid uid, WGCrewFireFighterComponent comp, WGCrewComponent crew)
    {
        if (!_mobs.IsAlive(uid))
            return "not alive";
        if (HasComp<ActorComponent>(uid))
            return "a player";
        if (comp.SkipDuties.Contains(crew.Duty))
            return $"duty {crew.Duty}";
        if (!_crew.IsAwake(uid))
            return "asleep";
        if (_weapons.HasLiveThreat(uid))
            return "threatened";
        if (_mobJobs.Unsettled(uid))
            return "unsettled";
        return Alight(uid) ? "on fire" : null;
    }

    /// <summary>Traces why the crewman was left out of the fire jobs, once each time the reason changes.</summary>
    private void PassedOver(EntityUid uid, string reason)
    {
        if (!_numob.Tracing || _passedOver.TryGetValue(uid, out var last) && last == reason)
            return;

        _passedOver[uid] = reason;
        _numob.TraceNote(uid, TraceKind, $"passed over: {reason}");
    }

    /// <summary>A hostile to fight or a fright, which end a fire job.</summary>
    private bool Threatened(EntityUid uid)
    {
        return _weapons.HasLiveThreat(uid) || _mobJobs.Unsettled(uid);
    }

    /// <summary>Whether its own clothes are on fire.</summary>
    private bool Alight(EntityUid uid)
    {
        return TryComp<FlammableComponent>(uid, out var flammable) && flammable.OnFire;
    }

    /// <summary>The ship's burning tiles, and the tiles of its crewmen on fire, into <see cref="_hot"/>. False with none.</summary>
    private bool FillHot(EntityUid grid)
    {
        _hot.Clear();
        RefreshFires();
        if (_fires.TryGetValue(grid, out var tiles))
            _hot.AddRange(tiles);

        return _hot.Count > 0;
    }

    /// <summary>Whether the tile still burns: something on fire there that an extinguisher puts out.</summary>
    private bool Burning(EntityUid grid, Vector2i tile)
    {
        RefreshFires();
        return _fires.TryGetValue(grid, out var tiles) && tiles.Contains(tile);
    }

    /// <summary>
    /// The burning tiles of every grid, once a tick: a tile fire, anything else on fire, or a crewman on fire, as a
    /// player crew puts a burning crewmate out. A gas fire is not one: no extinguisher puts it out.
    /// </summary>
    private void RefreshFires()
    {
        if (_firesTick == _timing.CurTick)
            return;

        _firesTick = _timing.CurTick;
        _fireAt.Clear();
        foreach (var tiles in _fires.Values)
        {
            tiles.Clear();
        }

        if (_flammable.WgActiveFlammables is { } active)
        {
            foreach (var uid in active)
            {
                if (TryComp<FlammableComponent>(uid, out var comp) && comp.OnFire && !Paused(uid))
                    Record(uid, Transform(uid));
            }
        }
        else
        {
            var query = EntityQueryEnumerator<FlammableComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var flammable, out var xform))
            {
                if (flammable.OnFire)
                    Record(uid, xform);
            }
        }

        void Record(EntityUid uid, TransformComponent xform)
        {
            if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp)
                || HasComp<MobStateComponent>(uid) && !HasComp<WGCrewComponent>(uid))
                return;

            if (!_fires.TryGetValue(grid, out var tiles))
                _fires[grid] = tiles = new List<Vector2i>();

            var tile = _maps.TileIndicesFor(grid, gridComp, xform.Coordinates);
            if (!tiles.Contains(tile))
                tiles.Add(tile);
            // The fire itself before a crewman burning on it.
            if (!_fireAt.TryGetValue((grid, tile), out var known) || HasComp<MobStateComponent>(known))
                _fireAt[(grid, tile)] = uid;
        }

        foreach (var (grid, tiles) in _fires)
        {
            if (tiles.Count == 0)
                _staleFires.Add(grid);
        }

        foreach (var grid in _staleFires)
        {
            _fires.Remove(grid);
        }

        _staleFires.Clear();
    }

    /// <summary>
    /// The burning tile in <see cref="_hot"/> nearest the fire fighter whose fire has fewer than its
    /// <see cref="WGCrewFireFighterComponent.PerFire"/> on it, and that it has not given up as out of reach.
    /// </summary>
    private bool PickTile(Entity<WGCrewFireFighterComponent> mob, EntityUid grid, MapGridComponent gridComp,
        TransformComponent xform, out Vector2i tile, bool crowded = false)
    {
        tile = default;
        var at = _transform.WithEntityId(xform.Coordinates, grid).Position;
        var now = _timing.CurTime;
        var nearest = float.MaxValue;
        // With an extinguisher already in hand, a tile others work beats putting it back while the fire burns.
        var nearestCrowded = float.MaxValue;
        var crowdedTile = default(Vector2i);
        foreach (var hot in _hot)
        {
            var distance = (_maps.GridTileToLocal(grid, gridComp, hot).Position - at).LengthSquared();
            if (distance >= nearest && distance >= nearestCrowded
                || _skipped.TryGetValue((mob.Owner, grid, hot), out var until) && now < until)
                continue;

            if (OnFire(mob.Owner, grid, hot, mob.Comp.FireSpan) >= Cap(mob.Comp, hot))
            {
                if (crowded && distance < nearestCrowded)
                    (nearestCrowded, crowdedTile) = (distance, hot);
                continue;
            }

            if (distance >= nearest)
                continue;

            nearest = distance;
            tile = hot;
        }

        if (nearest == float.MaxValue && nearestCrowded < float.MaxValue)
        {
            tile = crowdedTile;
            return true;
        }

        return nearest < float.MaxValue;
    }

    /// <summary>
    /// Most fire fighters on the fire around the tile: <see cref="WGCrewFireFighterComponent.PerFire"/>, or one per
    /// <see cref="WGCrewFireFighterComponent.TilesPerFighter"/> of its burning tiles in span when that is more.
    /// </summary>
    private int Cap(WGCrewFireFighterComponent comp, Vector2i tile)
    {
        var span = comp.FireSpan * comp.FireSpan;
        var burning = 0;
        foreach (var hot in _hot)
        {
            var apart = hot - tile;
            if (apart.X * apart.X + apart.Y * apart.Y <= span)
                burning++;
        }

        return Math.Max(comp.PerFire, burning / Math.Max(1, comp.TilesPerFighter));
    }

    /// <summary>How many other fire fighters work burning tiles within the span of this one.</summary>
    private int OnFire(EntityUid mob, EntityUid grid, Vector2i tile, float span)
    {
        var count = 0;
        foreach (var (worker, job) in _jobs)
        {
            var apart = job.Tile - tile;
            if (worker != mob && job.Grid == grid && !job.Returning && apart.X * apart.X + apart.Y * apart.Y <= span * span)
                count++;
        }

        return count;
    }

    /// <summary>
    /// What puts out the fire on the tile, by the need layer: anything that sprays a reagent the fire reacts to, one it
    /// carries, else the nearest free one lying about, in a bag, a locker or a wall cabinet of its ship.
    /// </summary>
    private EntityUid? FindExtinguisher(Entity<WGCrewFireFighterComponent> mob, EntityUid grid, Vector2i tile)
    {
        var fire = _fireAt.TryGetValue((grid, tile), out var burning) ? burning : (EntityUid?) null;
        // It looks for one as it would fetch it, braving the fire's heat and smoke.
        _choosing = mob;
        try
        {
            return _needs.TryMeet(mob, mob.Comp.Need, fire, out var met) ? met.Item : null;
        }
        finally
        {
            _choosing = null;
        }
    }

    private bool Empty(EntityUid extinguisher)
    {
        return !_solutions.TryGetSolution(extinguisher, SprayComponent.SolutionName, out _, out var solution)
            || solution.Volume <= 0;
    }

    #endregion

    #region Steps

    /// <summary>Takes the extinguisher into a hand, out of its kit, a bag, a locker or a wall cabinet as a player would.</summary>
    private void Fetch(EntityUid mob, FireJob job)
    {
        var extinguisher = job.Extinguisher;
        if (_hands.IsHolding(mob, extinguisher, out _))
            return;

        if (!_items.IsFree(mob, extinguisher))
        {
            EndJob(mob, job, "taken");
            return;
        }

        var stored = _items.TryGetSupplyPoint(extinguisher, out var point);
        if (!_interaction.InRangeUnobstructed(mob, _items.ReachPoint(extinguisher), Reach))
        {
            Defer(mob, job, MobJobFailure.Blocked);
            return;
        }

        if (!_items.TryTake(mob, extinguisher))
        {
            _items.Reject(mob, extinguisher);
            EndJob(mob, job, "pickup");
            return;
        }

        if (stored && HasComp<ItemCabinetComponent>(point))
            job.Origin = point;

        _mobJobs.Invalidate(mob);
    }

    /// <summary>
    /// Sprays the nearest burning tile in reach every <see cref="WGCrewFireFighterComponent.SprayGap"/>, the safety
    /// taken off first. Continuing while it sprays. The job moves to the next tile or ends once its is out.
    /// </summary>
    private HTNOperatorStatus Spray(EntityUid mob, FireJob job)
    {
        var now = _timing.CurTime;
        if (now < job.NextSpray)
            return HTNOperatorStatus.Continuing;

        var extinguisher = job.Extinguisher;
        if (!TryComp<WGCrewFireFighterComponent>(mob, out var comp) || !TryComp<MapGridComponent>(job.Grid, out var grid))
        {
            EndJob(mob, job, "gone");
            return HTNOperatorStatus.Finished;
        }

        if (!_hands.IsHolding(mob, extinguisher, out var hand))
            return HTNOperatorStatus.Finished;

        if (Empty(extinguisher))
        {
            _items.Reject(mob, extinguisher);
            Done(mob, job, comp, "empty");
            return HTNOperatorStatus.Finished;
        }

        var reach = TryComp<SprayComponent>(extinguisher, out var spray) ? spray.SprayDistance : job.StandRange;
        if (!TryAim(mob, job.Grid, grid, reach, out var aim))
        {
            // Out of reach of its tile: the walk is planned again. With its tile out, the next one or the end.
            if (!Burning(job.Grid, job.Tile))
                Retarget(mob, job, comp);
            // In place with no clear line to it, such as a fire behind a window: the tile is left a while.
            else if (InStandRange(mob, job, grid))
                Defer(mob, job, MobJobFailure.Blocked);

            return HTNOperatorStatus.Finished;
        }

        job.NextSpray = now + comp.SprayGap;
        _hands.TrySetActiveHand(mob, hand.Name);
        _combat.SetInCombatMode(mob, false);
        if (!_toggle.IsActivated(extinguisher))
        {
            _interaction.UseInHandInteraction(mob, extinguisher);
            return HTNOperatorStatus.Continuing;
        }

        _interaction.UserInteraction(mob, aim, null);
        return HTNOperatorStatus.Continuing;
    }

    /// <summary>The nearest burning tile within the spray's reach that nothing stands between it and.</summary>
    private bool TryAim(EntityUid mob, EntityUid grid, MapGridComponent gridComp, float reach, out EntityCoordinates aim)
    {
        aim = default;
        var xform = Transform(mob);
        if (xform.GridUid != grid || !FillHot(grid))
            return false;

        var at = _transform.WithEntityId(xform.Coordinates, grid).Position;
        var nearest = reach * reach;
        var found = false;
        foreach (var hot in _hot)
        {
            var spot = _maps.GridTileToLocal(grid, gridComp, hot);
            var distance = (spot.Position - at).LengthSquared();
            if (distance > nearest || !_interaction.InRangeUnobstructed(mob, spot, reach))
                continue;

            nearest = distance;
            aim = spot;
            found = true;
        }

        return found;
    }

    /// <summary>Puts the extinguisher back in its wall cabinet with a click, and shuts the cabinet.</summary>
    private void PutBack(EntityUid mob, FireJob job)
    {
        var extinguisher = job.Extinguisher;
        // One stowed in its bag on the way, to free a hand, comes out again as a player would take it out.
        if (!_hands.IsHolding(mob, extinguisher, out _) && _items.IsCarried(mob, extinguisher))
        {
            _mobInventory.FreeHand(mob);
            _mobInventory.Unstow(extinguisher);
            _hands.TryPickupAnyHand(mob, extinguisher);
        }

        if (job.Origin is not { } origin || TerminatingOrDeleted(origin) || !_hands.IsHolding(mob, extinguisher, out _)
            || !_interaction.InRangeUnobstructed(mob, origin, Reach))
        {
            EndJob(mob, job, "kept");
            return;
        }

        TryComp<OpenableComponent>(origin, out var openable);
        if (openable != null)
            _items.OpenCabinet(mob, (origin, openable));

        _hands.TrySelect(mob, extinguisher);
        _interaction.InteractUsing(mob, extinguisher, origin, Transform(origin).Coordinates);
        if (openable != null && !_hands.IsHolding(mob, extinguisher, out _))
            _openable.TryClose(origin, openable, mob);

        EndJob(mob, job, "returned");
    }

    #endregion

    #region Upkeep

    /// <summary>Ends jobs whose fire fighter can't go on, moves on from a tile that is out and gives up a stalled walk.</summary>
    private void CheckJobs()
    {
        _scratch.Clear();
        foreach (var (mob, job) in _jobs)
        {
            _scratch.Add((mob, job));
        }

        var now = _timing.CurTime;
        foreach (var (mob, job) in _scratch)
        {
            if (TerminatingOrDeleted(mob) || TerminatingOrDeleted(job.Grid) || TerminatingOrDeleted(job.Extinguisher)
                || !TryComp<WGCrewFireFighterComponent>(mob, out var comp) || !_mobs.IsAlive(mob)
                || HasComp<ActorComponent>(mob))
            {
                EndJob(mob, job, "gone");
                continue;
            }

            if (Threatened(mob))
            {
                EndJob(mob, job, "distracted");
                continue;
            }

            // Burning pauses the job: it keeps the extinguisher, rolls it out, then goes on, up to its limit.
            if (Alight(mob))
            {
                if (!job.Burning && ++job.Burns > comp.MaxBurns)
                {
                    EndJob(mob, job, "burned");
                    continue;
                }

                job.Burning = true;
                continue;
            }

            job.Burning = false;

            if (now - job.Started > comp.JobTime)
            {
                EndJob(mob, job, "time");
                continue;
            }

            var stage = Stage(mob);
            if (stage == WGCrewFireStage.Fetch && !_items.IsFree(mob, job.Extinguisher))
            {
                EndJob(mob, job, "taken");
                continue;
            }

            if (stage == WGCrewFireStage.Spray && !Burning(job.Grid, job.Tile))
                Retarget(mob, job, comp);

            if (_jobs.ContainsKey(mob))
                CheckProgress(mob, job, comp);
        }
    }

    /// <summary>Gives the job up when its fire fighter, walking to it, has come no nearer for a while.</summary>
    private void CheckProgress(EntityUid mob, FireJob job, WGCrewFireFighterComponent comp)
    {
        if (!_mobJobs.IsWalking(mob, this) || !((IMobJob) this).Goal(mob, out var goal, out var range))
        {
            _mobJobs.ClearProgress(mob, JobName);
            return;
        }

        var working = _transform.InRange(Transform(mob).Coordinates, goal, (range ?? Reach) + 0.1f);
        if (_mobJobs.Stalled(mob, JobName, goal, comp.StallTime, working))
            Defer(mob, job, MobJobFailure.Stalled);
    }

    /// <summary>Moves the fire fighter to the nearest tile still burning, or ends its part with the fire out.</summary>
    private void Retarget(EntityUid mob, FireJob job, WGCrewFireFighterComponent comp)
    {
        if (TryComp<MapGridComponent>(job.Grid, out var grid) && FillHot(job.Grid)
            && PickTile((mob, comp), job.Grid, grid, Transform(mob), out var tile, crowded: true))
        {
            job.Tile = tile;
            job.Revision = ++_nextId;
            _mobJobs.Invalidate(mob);
            return;
        }

        Done(mob, job, comp, "out");
    }

    /// <summary>The fire is out or its extinguisher is spent: it puts one from a wall cabinet back, else ends.</summary>
    private void Done(EntityUid mob, FireJob job, WGCrewFireFighterComponent comp, string reason)
    {
        if (comp.ReturnTool && job.Origin is { } origin && !TerminatingOrDeleted(origin)
            && _hands.IsHolding(mob, job.Extinguisher, out _))
        {
            job.Returning = true;
            job.Revision = ++_nextId;
            _mobJobs.Invalidate(mob);
            _numob.TraceNote(mob, TraceKind, $"{reason}, putting back");
            return;
        }

        EndJob(mob, job, reason);
    }

    /// <summary>Whether it stands where the walk to its tile ends, so walking again gets it no nearer.</summary>
    private bool InStandRange(EntityUid mob, FireJob job, MapGridComponent grid)
    {
        var xform = Transform(mob);
        if (xform.GridUid != job.Grid)
            return false;

        var spot = _maps.GridTileToLocal(job.Grid, grid, job.Tile);
        var at = _transform.WithEntityId(xform.Coordinates, job.Grid).Position;
        return (spot.Position - at).Length() <= job.StandRange + StandSlack;
    }

    /// <summary>Has the fire fighter leave what it could not reach for the failure's cooldown, and ends its job.</summary>
    private void Defer(EntityUid mob, FireJob job, MobJobFailure failure)
    {
        var cooldown = MobJobSystem.Cooldown(failure);
        switch (Stage(mob))
        {
            case WGCrewFireStage.Fetch:
                var source = _items.TryGetSupplyPoint(job.Extinguisher, out var point) ? point : job.Extinguisher;
                _items.Reject(mob, source, cooldown);
                // No way there at all is no way for its crewmates either: they go for another. Not when it stood in
                // the fire itself, where its own way failed and theirs may not.
                if (failure == MobJobFailure.NoPath && !_hazard.InHazard(mob))
                    _errands.Reject(source, CompOrNull<WGCrewFireFighterComponent>(mob)?.NoPathSkip ?? cooldown);
                break;
            case WGCrewFireStage.Spray:
                _skipped[(mob, job.Grid, job.Tile)] = _timing.CurTime + cooldown;
                // With the extinguisher in hand it tries another burning tile, or puts it back when none is left.
                if (TryComp<WGCrewFireFighterComponent>(mob, out var comp))
                {
                    _numob.TraceNote(mob, TraceKind, $"tile {job.Tile} unreachable {failure}, next");
                    Retarget(mob, job, comp);
                    return;
                }

                break;
        }

        EndJob(mob, job, $"unreachable {failure} at {Stage(mob)}");
    }

    /// <summary>The single exit for a job.</summary>
    private void EndJob(EntityUid mob, FireJob job, string reason)
    {
        if (!_jobs.TryGetValue(mob, out var current) || current != job)
            return;

        _jobs.Remove(mob);
        _mobJobs.Invalidate(mob);
        _mobJobs.ClearProgress(mob, JobName);
        _errands.Release(mob, job.Extinguisher, job.Id);
        // Ended early with a cabinet's extinguisher in hand: it takes it back later, unless the cabinet is what it
        // could not reach or put it in.
        if (job.Origin is { } origin && !TerminatingOrDeleted(origin) && !TerminatingOrDeleted(mob)
            && _hands.IsHolding(mob, job.Extinguisher, out _)
            && TryComp<WGCrewFireFighterComponent>(mob, out var fighter) && fighter.ReturnTool
            && reason is not ("returned" or "kept" or "player" or "gone")
            && !(job.Returning && reason.StartsWith("unreachable")))
            _owed[mob] = (job.Extinguisher, origin);
        if (!TerminatingOrDeleted(mob))
            _numob.TraceNote(mob, TraceKind, $"end {reason}");
    }

    private void ForgetSkipped()
    {
        var now = _timing.CurTime;
        _expired.Clear();
        foreach (var (key, until) in _skipped)
        {
            if (now >= until)
                _expired.Add(key);
        }

        foreach (var key in _expired)
        {
            _skipped.Remove(key);
        }
    }

    #endregion

    private sealed class FireJob(int id, EntityUid grid, Vector2i tile, EntityUid extinguisher, TimeSpan started,
        float standRange)
    {
        public readonly int Id = id;
        public readonly EntityUid Grid = grid;
        public readonly EntityUid Extinguisher = extinguisher;
        public readonly TimeSpan Started = started;
        public readonly float StandRange = standRange;
        public Vector2i Tile = tile;
        public int Revision = id;

        /// <summary>The wall cabinet the extinguisher came out of.</summary>
        public EntityUid? Origin;

        public bool Returning;
        public TimeSpan NextSpray;

        /// <summary>Times it caught fire on this job, and whether it is burning now.</summary>
        public int Burns;
        public bool Burning;
    }
}

/// <summary>The steps of a crew fire job.</summary>
public enum WGCrewFireStage : byte
{
    None,

    /// <summary>Walk to the extinguisher and take it.</summary>
    Fetch,

    /// <summary>Stand off the fire and spray it.</summary>
    Spray,

    /// <summary>Put the extinguisher back in its wall cabinet.</summary>
    Return,
}
