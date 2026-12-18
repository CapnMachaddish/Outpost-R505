using System.Linq;
using Content.Server.Body.Systems;
using Content.Server.NPC.Pathfinding;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;
using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Robust.Shared.Map;
using Robust.Shared.Random;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Points;

/// <summary>Select the highest-rated patrol point.</summary>
[NumobRequires(typeof(MobPatrolComponent))]
public sealed partial class MobPickPatrolOperator : MobPointOperator, IMobStroll
{
    private readonly List<EntityCoordinates> _points = new();
    private readonly List<Vector2i> _roomTiles = new();
    private readonly List<(EntityCoordinates At, Vector2i Area, double Score)> _roomPicks = new();

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    private MobMemorySystem _memory = default!;
    private MobPatrolSystem _patrol = default!;
    private MobRoomsSystem _rooms = default!;
    private MobEvaSystem _eva = default!;
    private MobEvaGearSystem _gear = default!;
    private InternalsSystem _internals = default!;
    private SharedMapSystem _map = default!;
    private const double NeverWalked = 3600;

    /// <summary>Rooms weighed per whole-grid pick.</summary>
    private const int RoomSamples = 12;

    /// <summary>Seconds of staleness a tile of walk is worth, so a far room has to be much staler to win.</summary>
    private const double RoomWalkCost = 2;

    /// <summary>A room nearer than this, in tiles, is where the mob already is.</summary>
    private const float MinRoomStep = 4f;
    private const string RoofedKey = "PatrolRoofed";
    [DataField] public int Samples = 6;
    [DataField] public int Limit = 200;

    /// <summary>Best-scored rooms of a whole-grid pick whose way is checked, best first, before the path sampler.</summary>
    [DataField] public int RoomPathChecks = 3;

    /// <summary>How long a room the patrol found no way to is passed over.</summary>
    [DataField] public TimeSpan UnreachableTime = TimeSpan.FromSeconds(120);

    /// <summary>Patrol walks failed in a row before the mob rests in place.</summary>
    private const int FailedWalkLimit = 3;

    /// <summary>How long a mob whose patrol walks keep failing rests before it picks again.</summary>
    private static readonly TimeSpan FailedWalkRest = TimeSpan.FromSeconds(60);

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _memory = sysManager.GetEntitySystem<MobMemorySystem>();
        _patrol = sysManager.GetEntitySystem<MobPatrolSystem>();
        _rooms = sysManager.GetEntitySystem<MobRoomsSystem>();
        _eva = sysManager.GetEntitySystem<MobEvaSystem>();
        _gear = sysManager.GetEntitySystem<MobEvaGearSystem>();
        _internals = sysManager.GetEntitySystem<InternalsSystem>();
        _map = sysManager.GetEntitySystem<SharedMapSystem>();
    }

    protected override async Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        _points.Clear();
        var given = new MobPatrolPointsEvent(_points);
        EntManager.EventBus.RaiseLocalEvent(owner, ref given);
        if (_points.Count > 0)
            return Target(_points[0]);

        // A system that answered with no point has decided the mob doesn't patrol now, as a crewman not yet due.
        if (given.Handled)
            return (false, null);

        // Crew, like fixed routes, have their own destinations even when none are free.
        var patrol = EntManager.GetComponent<MobPatrolComponent>(owner);
        if (!patrol.Roam || patrol.Route.Count != 0)
            return (false, null);

        return await PlanPatrol(owner, blackboard, cancelToken);
    }

    /// <summary>Tells the module which point the mob set out for.</summary>
    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!blackboard.TryGetValue<EntityCoordinates>(TargetKey, out var target, EntManager))
            return HTNOperatorStatus.Failed;

        var picked = new MobPatrolPickedEvent(target);
        EntManager.EventBus.RaiseLocalEvent(owner, ref picked);
        if (picked.Cancelled)
            return HTNOperatorStatus.Failed;

        StartPatrol(owner, blackboard);
        return HTNOperatorStatus.Finished;
    }

    private async Task<(bool Valid, Dictionary<string, object>? Effects)> PlanPatrol(EntityUid owner,
        NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        if (!EntManager.TryGetComponent<MobPatrolComponent>(owner, out var patrol))
            return (false, null);

        var xform = EntManager.GetComponent<TransformComponent>(owner);
        var own = TransformSystem.GetMapCoordinates(owner, xform);
        if (patrol.WholeGrid && xform.GridUid is { } grid
            && EntManager.TryGetComponent<MobLeashComponent>(owner, out var leash) && leash.HomeGrid == grid
            && await TryPickRoom(owner, blackboard, patrol, grid, own, cancelToken) is { } room)
            return room;

        if (cancelToken.IsCancellationRequested)
            return (false, null);

        if (!Ai.IsInsideLeash(owner, xform.GridUid, own))
            return await GoHome(owner, blackboard, cancelToken);

        var now = _timing.CurTime;
        var flags = Pathfinding.GetFlags(blackboard);
        var record = _patrol.Get(owner);
        PathResultEvent? bestPath = null;
        EntityCoordinates bestTarget = default;
        var bestAge = -1d;
        var bestDistance = -1f;
        var bestOther = false;
        var hasLast = blackboard.TryGetValue<bool>(RoofedKey, out var lastRoofed, EntManager);
        var biased = _memory.TryGetPatrolBias(owner, out var contact, out var biasRange, out var bias);

        for (var i = 0; i < Samples; i++)
        {
            var sample = await RandomPathEnd(owner, Limit, flags, cancelToken);
            if (cancelToken.IsCancellationRequested)
                return (false, null);
            if (sample is not { } found)
                continue;

            var (path, end, endMap, endGrid) = found;
            if (!TryGetArea(patrol, end, out var area)
                || record.Unreachable.TryGetValue((patrol.AreaSize, area), out var noWay) && now < noWay)
                continue;

            var age = record.Visited.TryGetValue((patrol.AreaSize, area), out var visited)
                ? (now - visited).TotalSeconds
                : NeverWalked;
            if (endGrid is { } matterGrid && _patrol.Matters(record, matterGrid, patrol.AreaSize, area))
                age *= 2;

            if (biased && contact.MapId == endMap.MapId && (contact.Position - endMap.Position).Length() <= biasRange)
                age *= bias;

            var other = hasLast
                && endGrid is { } roofGrid
                && _patrol.Roofed(record, roofGrid, patrol.AreaSize, area) != lastRoofed;
            var distance = (endMap.Position - own.Position).Length();
            if (other != bestOther ? bestOther : age < bestAge || age.Equals(bestAge) && distance <= bestDistance)
                continue;

            bestOther = other;
            bestAge = age;
            bestDistance = distance;
            bestPath = path;
            bestTarget = end;
        }

        return Result(bestPath, bestTarget);
    }

    /// <summary>
    /// A room of the grid to walk to and the path there, by how long since its area was walked less the walk there, so
    /// the patrol spreads over the whole grid and squadmates, who share the record, split up. Only a room the mob has a
    /// path to with its own way of getting about (doors it can open, tools it carries) is taken; one with none is passed
    /// over for <see cref="UnreachableTime"/>. Rooms with bad air are skipped only by a mob that bad air hurts and that
    /// is neither sealed nor on working internals. Null when no room checked has a way.
    /// </summary>
    private async Task<(bool Valid, Dictionary<string, object>? Effects)?> TryPickRoom(EntityUid owner,
        NPCBlackboard blackboard, MobPatrolComponent patrol, EntityUid grid, MapCoordinates own,
        CancellationToken cancelToken)
    {
        _roomTiles.Clear();
        _roomPicks.Clear();
        if (!EntManager.TryGetComponent<MapGridComponent>(grid, out var comp)
            || !_rooms.TryGetRooms(grid, _roomTiles) || _roomTiles.Count < 2)
            return null;

        var record = _patrol.Get(owner);
        var now = _timing.CurTime;
        var avoidsBadAir = _eva.HurtByBadAir(owner) && !_gear.IsSealed(owner) && !_internals.AreInternalsWorking(owner);
        for (var i = 0; i < RoomSamples; i++)
        {
            var tile = _roomTiles[_random.Next(_roomTiles.Count)];
            var at = _map.GridTileToLocal(grid, comp, tile);
            var distance = (TransformSystem.ToMapCoordinates(at).Position - own.Position).Length();
            if (distance < MinRoomStep || avoidsBadAir && _rooms.Breathable(grid, tile) == false
                || !TryGetArea(patrol, at, out var area)
                || record.Unreachable.TryGetValue((patrol.AreaSize, area), out var until) && now < until)
                continue;

            var age = record.Visited.TryGetValue((patrol.AreaSize, area), out var visited)
                ? (now - visited).TotalSeconds
                : NeverWalked;
            _roomPicks.Add((at, area, age - distance * RoomWalkCost));
        }

        _roomPicks.Sort(static (a, b) => b.Score.CompareTo(a.Score));
        var picks = _roomPicks.Take(RoomPathChecks).ToArray();
        var flags = Pathfinding.GetFlags(blackboard);
        var start = EntManager.GetComponent<TransformComponent>(owner).Coordinates;
        foreach (var (at, area, _) in picks)
        {
            var path = await PathTo(owner, start, at, 1f, flags, cancelToken);
            if (cancelToken.IsCancellationRequested)
                return null;
            if (path.Result == PathResult.Path)
                return Result(path, at);

            record.Unreachable[(patrol.AreaSize, area)] = _timing.CurTime + UnreachableTime;
        }

        return null;
    }

    /// <summary>A walk to a patrol point that failed marks its area as having no way, as a failed check does.</summary>
    public override void PlanShutdown(NPCBlackboard blackboard)
    {
        base.PlanShutdown(blackboard);
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!blackboard.TryGetValue<EntityCoordinates>(TargetKey, out var target, EntManager)
            || !EntManager.TryGetComponent<MobPatrolComponent>(owner, out var patrol))
            return;

        var record = _patrol.Get(owner);
        if (!PlanFailed(blackboard))
        {
            record.FailedWalks = 0;
            return;
        }

        // A few failed walks in a row: it rests where it is a while rather than trying room after room.
        if (++record.FailedWalks >= FailedWalkLimit)
        {
            record.FailedWalks = 0;
            HoldRetry(owner, FailedWalkRest);
        }

        if (TryGetArea(patrol, target, out var area))
            record.Unreachable[(patrol.AreaSize, area)] = _timing.CurTime + UnreachableTime;
    }

    private bool TryGetArea(MobPatrolComponent patrol, EntityCoordinates coordinates, out Vector2i area)
    {
        area = default;
        if (TransformSystem.GetGrid(coordinates) is not { } gridUid
            || !EntManager.TryGetComponent<MapGridComponent>(gridUid, out var grid))
            return false;

        var tile = _map.LocalToTile(gridUid, grid, coordinates);
        var size = (float) Math.Max(1, patrol.AreaSize);
        area = new Vector2i((int) MathF.Floor(tile.X / size), (int) MathF.Floor(tile.Y / size));
        return true;
    }

    private void StartPatrol(EntityUid owner, NPCBlackboard blackboard)
    {
        if (!EntManager.TryGetComponent<MobPatrolComponent>(owner, out var patrol)
            || !blackboard.TryGetValue<EntityCoordinates>(TargetKey, out var target, EntManager)
            || !TryGetArea(patrol, target, out var area))
            return;

        var now = _timing.CurTime;
        var record = _patrol.Get(owner);
        var walked = record.Visited;
        var age = walked.TryGetValue((patrol.AreaSize, area), out var visited)
            ? (float) (now - visited).TotalSeconds
            : -1f;
        if (TryGetArea(patrol, EntManager.GetComponent<TransformComponent>(owner).Coordinates, out var current))
            walked[(patrol.AreaSize, current)] = now;

        walked[(patrol.AreaSize, area)] = now;
        if (TransformSystem.GetGrid(target) is { } grid)
            blackboard.SetValue(RoofedKey, _patrol.Roofed(record, grid, patrol.AreaSize, area));

        while (walked.Count > Math.Max(1, patrol.MaxAreas))
        {
            walked.Remove(walked.MinBy(static pair => pair.Value).Key);
        }

        Ai.Log(owner, MobDecisionKind.Patrol, TransformSystem.ToMapCoordinates(target), age);
    }
}
