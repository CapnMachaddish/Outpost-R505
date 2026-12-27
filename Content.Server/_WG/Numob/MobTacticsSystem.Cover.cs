using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Pathfinding;
using Content.Shared.NPC;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>The kind of cover point to look for, in the order of MobDecisionKind's pick and fail entries.</summary>
public enum CoverPointMode : byte
{
    Cover,
    Flank,
    Approach,
    Fire,
    Clear,
    Wait,
}

/// <summary>Score weights a cover point search takes from its operator.</summary>
/// <param name="SideBonus">Score a flanker gets for a point on the side its squad gave it.</param>
/// <param name="LaneWeight">Score lost per tile a line holder's fire point is off its lane.</param>
/// <param name="SharedPathWeight">Score lost per path tile a squad mate is already walking.</param>
public readonly record struct CoverPickWeights(float SideBonus, float LaneWeight, float SharedPathWeight);

/// <summary>A cover point search's result: where to go, the path there, and whether it is a new pick or staying put.</summary>
public readonly record struct CoverPick(EntityCoordinates Target, PathResultEvent? Path, bool Picked);

public sealed partial class MobTacticsSystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private NumobSystem _ai = default!;
    [Dependency] private MobCombatSystem _combat = default!;
    [Dependency] private MobBarkSystem _bark = default!;
    [Dependency] private MobCoverSystem _cover = default!;
    [Dependency] private MobErrandSystem _errands = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private MobSquadSystem _squad = default!;

    /// <summary>Score lost per path tile a squad mate walks, for a fall back pick: MobPickCoverOperator's default.</summary>
    private const float FallBackSharedPathWeight = 0.5f;

    /// <summary>Candidates best first, ties in scan order, so filtering them lazily keeps the same order.</summary>
    private static readonly Comparison<(float Score, int Order, Vector2i Tile, EntityCoordinates Coordinates)> ByScore =
        (a, b) => b.Score != a.Score ? b.Score.CompareTo(a.Score) : a.Order.CompareTo(b.Order);

    /// <summary>
    /// Sight-line rays all cover searches together may cast in one tick. A search that runs out waits for the next
    /// tick and goes on where it stopped, so a crowd of searches spreads over a few ticks instead of one.
    /// </summary>
    private const int RaysPerTick = 600;

    /// <summary>Spare search states. A search awaits paths, so searches interleave and each rents its own.</summary>
    private readonly Stack<CoverSearch> _searches = new();

    /// <summary>Completed by the next tick's update, for searches waiting on the ray budget.</summary>
    private TaskCompletionSource? _nextTick;

    /// <summary>Rays cast before the budget last opened, in this system's update.</summary>
    private long _raysAtWake;

    /// <summary>
    /// Failure effects of a planning pass's searches (a wait, the no-cover bark), applied only if the plan that pass
    /// made is the one the mob starts.
    /// </summary>
    private readonly Dictionary<EntityUid, (HTNPlanJob Job, bool Wait, bool Bark)> _failEffects = new();

    /// <summary>Scores tiles near the mob or its hostile and paths to the best point for the mode, or null.</summary>
    public async Task<CoverPick?> PickCoverPoint(EntityUid owner, CoverPointMode mode, CoverPickWeights weights,
        NPCBlackboard blackboard, CancellationToken cancelToken)
    {
        if (!TryComp<MobCoverComponent>(owner, out var cover)
            || !_senses.TryGetThreatPosition(owner, out var threat))
            return null;

        var sensed = _senses.Sense(owner);
        var beams = _cover.FiresBeams(sensed != null && _timing.CurTime < sensed.ThreatUntil ? sensed.Threat : sensed?.Hostile);
        return await Pick((owner, cover), mode, threat, beams, weights, false, blackboard, cancelToken);
    }

    /// <summary>
    /// A cover point from one hostile, scored and pathed as <see cref="CoverPointMode.Cover"/>: hidden from it and
    /// from the other guns the mob knows of, off hazards and claims and out of allies' fire, or where the mob stands
    /// when it already is. For a mob breaking contact by its own rules, such as wounded crew: the search ignores and
    /// starts no cover cooldown, and finding nothing leaves the mob as it was.
    /// </summary>
    public async Task<CoverPick?> PickFallBackPoint(EntityUid owner, EntityUid hostile, NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        if (!TryComp<MobCoverComponent>(owner, out var cover) || TerminatingOrDeleted(hostile))
            return null;

        var weights = new CoverPickWeights(0f, 0f, FallBackSharedPathWeight);
        return await Pick((owner, cover), CoverPointMode.Cover, _transform.GetMapCoordinates(hostile),
            _cover.FiresBeams(hostile), weights, true, blackboard, cancelToken);
    }

    /// <summary>Runs one search on a rented state. Quiet searches skip the mode's cooldown and failure effects.</summary>
    private async Task<CoverPick?> Pick(Entity<MobCoverComponent> mob, CoverPointMode mode, MapCoordinates threat,
        bool beams, CoverPickWeights weights, bool quiet, NPCBlackboard blackboard, CancellationToken cancelToken)
    {
        var search = _searches.TryPop(out var spare) ? spare : new CoverSearch();
        try
        {
            return await Search(mob, mode, threat, beams, weights, quiet, search, blackboard, cancelToken);
        }
        finally
        {
            search.Clear();
            _searches.Push(search);
        }
    }

    private async Task<CoverPick?> Search(Entity<MobCoverComponent> mob, CoverPointMode mode, MapCoordinates threat,
        bool beams, CoverPickWeights weights, bool quiet, CoverSearch search, NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = mob.Owner;
        var cover = mob.Comp;
        MobFlankComponent? flank = null;
        if (mode is CoverPointMode.Flank or CoverPointMode.Approach && !TryComp(owner, out flank))
            return null;

        var xform = Transform(owner);
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return null;

        var own = _transform.GetMapCoordinates(owner, xform);
        var ownTile = _map.LocalToTile(gridUid, grid, xform.Coordinates);
        var now = _timing.CurTime;
        var others = search.Others;
        if (mode is not (CoverPointMode.Fire or CoverPointMode.Clear or CoverPointMode.Wait))
            _senses.GetGunThreats(owner, threat, cover.MaxThreats, others);

        MobAimComponent? aim = null;
        var clear = mode == CoverPointMode.Clear;
        if (clear && !TryComp(owner, out aim))
            return null;

        var peek = clear && _senses.Sense(owner) is { Guns: > 0 };

        if (mode is CoverPointMode.Flank or CoverPointMode.Fire or CoverPointMode.Clear && !_squad.CanMove(owner))
        {
            if (clear || mode == CoverPointMode.Fire)
                DeferFail(owner, true, false);

            return null;
        }

        var stay = false;
        var onHazard = _hazard.IsHazard(owner, xform.Coordinates);

        switch (mode)
        {
            case CoverPointMode.Cover:
                stay = !onHazard && !_cover.IsExposed(threat, own, beams);
                if (stay && (others.Count == 0 || !quiet && now < cover.NextSearch || HiddenFromAll(others, own, cover.Margin)))
                    return new CoverPick(xform.Coordinates, null, false);

                if (quiet)
                    break;

                if (now < cover.NextSearch)
                    return null;

                cover.NextSearch = now + cover.SearchCooldown;
                break;
            case CoverPointMode.Flank:
                if (now < flank!.NextFlank || now < flank.NextSearch)
                    return null;

                if (TryComp<MobSquadComponent>(owner, out var flankSquad)
                    && flankSquad.Role is not (MobSquadRole.None or MobSquadRole.Flank))
                    return null;

                flank.NextSearch = now + cover.SearchCooldown;
                break;
            case CoverPointMode.Approach:
                if (now < flank!.RushUntil)
                    return null;

                flank.RushUntil = now + cover.SearchCooldown;
                break;
            case CoverPointMode.Fire:
                if (now < cover.NextFireSearch)
                    return null;

                cover.NextFireSearch = now + cover.FireCooldown;
                break;
            case CoverPointMode.Clear:
                if (now < cover.NextClearSearch)
                    return null;

                cover.NextClearSearch = now + cover.ClearCooldown;
                break;
            case CoverPointMode.Wait:
                if (!onHazard && !_cover.IsExposed(threat, own, beams))
                    return new CoverPick(xform.Coordinates, null, false);

                if (now < cover.NextSearch)
                    return null;

                cover.NextSearch = now + cover.SearchCooldown;
                break;
        }

        var threatLocal = _transform.ToCoordinates(gridUid, threat).Position;
        var ownLocal = _transform.ToCoordinates(gridUid, own).Position;
        var ownBearing = ownLocal - threatLocal;
        var ownThreatDistance = ownBearing.Length();
        var minDistance = MathF.Max(cover.MinThreatDistance, ownThreatDistance - cover.MaxAdvance);
        var candidates = search.Candidates;
        TryComp<MobSquadComponent>(owner, out var squad);
        var fire = mode == CoverPointMode.Fire;
        var radius = fire ? (int) MathF.Ceiling(cover.MinThreatDistance + _combat.FireBand(owner, cover.FireBand)) : flank?.Radius ?? cover.Radius;
        var centre = fire ? _map.LocalToTile(gridUid, grid, _transform.ToCoordinates(gridUid, threat)) : ownTile;
        var stride = fire ? cover.FireStride : 1;
        var maxRays = fire ? cover.FireRays : cover.Rays;
        var keep = cover.LastPickGrid == gridUid && cover.LastPickMode == mode && now - cover.LastPickAt < cover.KeepTime;
        var avoid = search.Avoid;
        _cover.GetAvoid(owner, gridUid, own, radius + cover.SpreadRadius, avoid);
        var shooters = search.Shooters;
        _cover.GetShooters(owner, gridUid, own, radius + cover.SpreadRadius, shooters);
        // A negative radius spreads from nothing, as no distance is below it.
        var spreadSquared = cover.SpreadRadius >= 0f ? cover.SpreadRadius * cover.SpreadRadius : -1f;
        var pathLimit = mode switch
        {
            CoverPointMode.Flank or CoverPointMode.Fire => MathF.Min(cover.MinThreatDistance, ownThreatDistance - 0.5f),
            CoverPointMode.Clear => MathF.Min(cover.ClearPathDistance, ownThreatDistance - 0.5f),
            CoverPointMode.Approach => 0f,
            _ => ownThreatDistance - cover.MaxAdvance - 0.5f,
        };

        if (fire && !onHazard && FiresFromHere(owner, own, threat, ownThreatDistance, radius))
        {
            _ai.Log(owner, MobDecisionKind.FirePick, own, 0f);
            return new CoverPick(xform.Coordinates, null, false);
        }

        search.Set(owner, cover, xform.Coordinates, threat, gridUid, ownLocal, threatLocal, pathLimit, fire, weights,
            blackboard, GatherSquadPaths(owner, search.SquadPath));

        // Scores can only fall after the last bonus, unless a prototype rewards path crossings.
        var pathOnlyPenalizes = cover.PathFireLineWeight >= 0f && weights.SharedPathWeight >= 0f;
        var canPruneShooters = pathOnlyPenalizes && cover.FireLineWeight >= 0f && cover.DangerWeight >= 0f;
        var peekBonus = peek ? MathF.Max(0f, cover.ClearCoverBonus) : 0f;
        var attempts = mode == CoverPointMode.Cover && !stay ? 2 : 1;
        for (var attempt = 0; attempt < attempts; attempt++)
        {
            if (attempt == 1)
            {
                radius = (int) MathF.Ceiling(radius * cover.FallbackScale);
                stride = 2;
                maxRays /= 2;
                candidates.Clear();
            }

            for (var dx = -radius; dx <= radius; dx++)
            {
                for (var dy = -radius; dy <= radius; dy++)
                {
                    var tile = centre + new Vector2i(dx, dy);
                    var kept = keep && tile == cover.LastPickTile;
                    if (tile == ownTile || stride > 1 && !kept && (dx % stride != 0 || dy % stride != 0))
                        continue;

                    var coordinates = _map.GridTileToLocal(gridUid, grid, tile);
                    var distance = (coordinates.Position - ownLocal).Length();
                    var toThreat = threatLocal - coordinates.Position;
                    var threatDistance = toThreat.Length();
                    if (!fire && distance > radius)
                        continue;

                    float score;

                    switch (mode)
                    {
                        case CoverPointMode.Flank:
                            if (threatDistance < cover.MinThreatDistance || threatDistance > ownThreatDistance + flank!.MaxRetreat)
                                continue;

                            // A tile on the threat, or a mob standing on it, has no bearing to score.
                            if (threatDistance <= 0.001f || ownThreatDistance <= 0.001f)
                                continue;

                            var cos = Vector2.Dot(-toThreat, ownBearing) / (threatDistance * ownThreatDistance);
                            var angle = MathHelper.RadiansToDegrees(MathF.Acos(Math.Clamp(cos, -1f, 1f)));
                            if (angle < flank.MinAngle || angle > flank.MaxAngle)
                                continue;

                            var peak = MathF.Max(0f, 1f - MathF.Abs(angle - flank.IdealAngle) / flank.AngleFalloff);
                            score = flank.AngleWeight * flank.IdealAngle * peak - distance;
                            if (squad is { Role: MobSquadRole.Flank }
                                && MathF.Sign(ownBearing.X * -toThreat.Y - ownBearing.Y * -toThreat.X) == squad.FlankSide)
                                score += weights.SideBonus;
                            break;
                        case CoverPointMode.Approach:
                            if (threatDistance > ownThreatDistance - flank!.ApproachGain || threatDistance < flank.ApproachMinDistance)
                                continue;

                            score = -threatDistance;
                            break;
                        case CoverPointMode.Fire:
                            if (threatDistance < MathF.Min(cover.MinThreatDistance, ownThreatDistance)
                                || threatDistance > radius)
                                continue;

                            score = -distance - LaneMiss(squad, threat, coordinates, weights.LaneWeight);
                            break;
                        case CoverPointMode.Clear:
                            if (threatDistance < MathF.Min(cover.MinThreatDistance, ownThreatDistance))
                                continue;

                            score = -distance;
                            break;
                        case CoverPointMode.Wait:
                            if (threatDistance < ownThreatDistance - 1f)
                                continue;

                            score = -distance;
                            break;
                        default:
                            if (threatDistance < minDistance)
                                continue;

                            score = -distance;
                            break;
                    }

                    // Only arithmetic here: whether the tile is free, unclaimed and safe is asked of the candidates
                    // the search reaches, best first (NextValid).
                    foreach (var other in avoid)
                    {
                        if ((other - coordinates.Position).LengthSquared() <= spreadSquared)
                            score -= cover.SpreadWeight;
                    }

                    var keepBonus = kept ? cover.KeepBonus : 0f;
                    foreach (var shooter in shooters)
                    {
                        if (canPruneShooters && score + keepBonus + peekBonus < -cover.MaxMoveCost)
                            break;

                        if (SegmentDistance(shooter, ownLocal, coordinates.Position) <= cover.FireLineClearance
                            || SegmentsCross(ownLocal, coordinates.Position, shooter, threatLocal))
                            score -= cover.PathFireLineWeight;

                        if (mode != CoverPointMode.Cover
                            && (SegmentDistance(coordinates.Position, shooter, threatLocal) <= cover.FireLineClearance
                                || SegmentDistance(shooter, coordinates.Position, threatLocal) <= cover.FireLineClearance))
                            score -= cover.FireLineWeight;
                    }

                    score -= cover.DangerWeight * _cover.GetDanger(gridUid, tile, cover.DangerMemory);
                    score += keepBonus;
                    if (pathOnlyPenalizes && score + peekBonus < -cover.MaxMoveCost)
                        continue;

                    candidates.Add((score, candidates.Count, tile, coordinates));
                }
            }

            candidates.Sort(ByScore);
            var cursor = 0;
            if (clear)
            {
                var open = search.Open;
                for (var i = 0; i < maxRays && open.Count < cover.MaxPaths * 2 && NextValid(search, ref cursor, out var index); i++)
                {
                    if (!await WaitForRays(search, cancelToken))
                        return null;

                    var (score, _, tile, coordinates) = candidates[index];
                    var point = _transform.ToMapCoordinates(coordinates);
                    if (!_cover.IsExposed(threat, point)
                        || _senses.AllyInFireLine(owner, point, threat, aim!.FireLineRange, aim.FireLineSpread, aim.FireLineBody))
                        continue;

                    if (peek && HasCoverBeside(gridUid, grid, tile, threat))
                        score += cover.ClearCoverBonus;

                    open.Add((score, tile, coordinates));
                }

                open.Sort((a, b) => b.Score.CompareTo(a.Score));
                (float Total, EntityCoordinates Coordinates, PathResultEvent Path)? clearest = null;
                for (var i = 0; i < open.Count && i < cover.MaxPaths; i++)
                {
                    var (score, _, coordinates) = open[i];
                    if (pathOnlyPenalizes && clearest is { } current && score <= current.Total)
                        break;

                    var scored = await ScorePath(search, coordinates, score, cancelToken);
                    if (scored.Cancelled)
                        return null;

                    if (scored.Total is { } total && (clearest == null || total > clearest.Value.Total))
                        clearest = (total, coordinates, scored.Path!);
                }

                if (clearest is { } cleared)
                {
                    _ai.Log(owner, MobDecisionKind.ClearPick, _transform.ToMapCoordinates(cleared.Coordinates), cleared.Total);
                    return new CoverPick(cleared.Coordinates, cleared.Path, true);
                }

                break;
            }

            var paths = 0;
            (float Total, EntityCoordinates Coordinates, PathResultEvent Path)? best = null;
            var partial = search.Partial;
            partial.Clear();
            var passes = others.Count > 0 && !stay ? 2 : 1;
            var hidden = 0;
            // Sight lines stop once enough candidates are hidden: the best of those are what the paths try.
            for (var i = 0; i < maxRays
                 && paths < cover.MaxPaths
                 && (cover.EnoughHidden <= 0 || hidden < cover.EnoughHidden)
                 && NextValid(search, ref cursor, out var index); i++)
            {
                var (score, _, _, coordinates) = candidates[index];
                if (pathOnlyPenalizes && best is { } current && score <= current.Total)
                    break;

                if (!await WaitForRays(search, cancelToken))
                    return null;

                var point = _transform.ToMapCoordinates(coordinates);
                if (fire
                    ? !_cover.IsExposed(threat, point)
                    : !_cover.IsHidden(threat, point, cover.Margin, beams))
                    continue;

                hidden++;
                if (!HiddenFromAll(others, point, cover.Margin))
                {
                    if (passes > 1)
                        partial.Add(index);

                    continue;
                }

                paths++;
                var scored = await ScorePath(search, coordinates, score, cancelToken);
                if (scored.Cancelled)
                    return null;

                if (scored.Total is { } total && (best == null || total > best.Value.Total))
                    best = (total, coordinates, scored.Path!);
            }

            // Points hidden from only the main threat are a fallback, tried when none is hidden from all.
            var fallback = best == null ? partial.Count : 0;
            for (var i = 0; i < fallback && paths < cover.MaxPaths; i++)
            {
                var (score, _, _, coordinates) = candidates[partial[i]];
                if (pathOnlyPenalizes && best is { } current && score <= current.Total)
                    break;

                paths++;
                var scored = await ScorePath(search, coordinates, score, cancelToken);
                if (scored.Cancelled)
                    return null;

                if (scored.Total is { } total && (best == null || total > best.Value.Total))
                    best = (total, coordinates, scored.Path!);
            }

            if (best is { } picked)
            {
                _ai.Log(owner, MobDecisionKind.CoverPick + (byte) mode, _transform.ToMapCoordinates(picked.Coordinates), picked.Total);
                return new CoverPick(picked.Coordinates, picked.Path, true);
            }
        }

        if (stay)
            return new CoverPick(xform.Coordinates, null, false);

        if (quiet)
            return null;

        // The cooldowns and the no-cover hold are memos that keep the planner from repeating a lost search; the wait
        // and the bark change what the mob does, so they wait for the plan to start.
        _ai.Log(owner, MobDecisionKind.CoverFail + (byte) mode, own);
        if (mode == CoverPointMode.Fire)
            cover.NextFireSearch = now + cover.FireFailCooldown;

        if (mode == CoverPointMode.Approach)
            flank!.RushUntil = now + flank.RushCommit;
        else if (mode == CoverPointMode.Cover)
            cover.NoCoverUntil = now + cover.NoCoverHold;

        DeferFail(owner, clear || mode == CoverPointMode.Fire, mode == CoverPointMode.Cover);
        return null;
    }

    /// <summary>
    /// Holds a failed search's wait and bark until the plan its planning pass makes starts, so a plan the HTN drops
    /// leaves no trace. A search run outside planning applies them at once.
    /// </summary>
    private void DeferFail(EntityUid owner, bool wait, bool bark)
    {
        if (!wait && !bark)
            return;

        if (!TryComp<HTNComponent>(owner, out var htn) || htn.PlanningJob is not { } job)
        {
            ApplyFail(owner, wait, bark);
            return;
        }

        if (_failEffects.TryGetValue(owner, out var pending))
        {
            if (pending.Job == job)
            {
                wait |= pending.Wait;
                bark |= pending.Bark;
            }
            else
            {
                ResolveFail(owner, pending);
            }
        }

        _failEffects[owner] = (job, wait, bark);
    }

    /// <summary>Applies or drops each held failure whose planning pass is over.</summary>
    private void ResolveFailEffects()
    {
        if (_failEffects.Count == 0)
            return;

        foreach (var (owner, pending) in _failEffects)
        {
            if (ResolveFail(owner, pending))
                _failEffects.Remove(owner);
        }
    }

    /// <summary>Applies the failure if the plan its pass made is the mob's plan now. False while the pass still runs.</summary>
    private bool ResolveFail(EntityUid owner, (HTNPlanJob Job, bool Wait, bool Bark) pending)
    {
        if (!TryComp<HTNComponent>(owner, out var htn))
            return true;

        if (htn.PlanningJob == pending.Job)
            return false;

        if (htn.Plan != null && htn.Plan == pending.Job.Result)
            ApplyFail(owner, pending.Wait, pending.Bark);

        return true;
    }

    private void ApplyFail(EntityUid owner, bool wait, bool bark)
    {
        if (wait)
            _squad.StartWait(owner);

        if (bark)
            _bark.TryBark(owner, MobBarkKind.NoCover);
    }

    /// <summary>
    /// Waits for the next tick when this tick's sight-line budget is spent. A search that waited checks its next
    /// candidate whatever the budget, so a crowd of waiting searches still moves. False when the search should stop:
    /// cancelled, or the mob or its grid went away meanwhile.
    /// </summary>
    private async Task<bool> WaitForRays(CoverSearch search, CancellationToken cancelToken)
    {
        if (_cover.RaysCast - _raysAtWake < RaysPerTick)
            return true;

        await NextTick();
        return !cancelToken.IsCancellationRequested
            && !TerminatingOrDeleted(search.Owner)
            && !TerminatingOrDeleted(search.Grid);
    }

    /// <summary>A task that completes in the next tick's update.</summary>
    private Task NextTick()
    {
        return (_nextTick ??= new TaskCompletionSource()).Task;
    }

    /// <summary>Opens the next tick's ray budget and resumes the searches that ran out of this one.</summary>
    private void WakeSearches()
    {
        _raysAtWake = _cover.RaysCast;
        if (_nextTick is not { } next)
            return;

        _nextTick = null;
        next.SetResult();
    }

    /// <summary>
    /// Moves the cursor to the next candidate, best first, on a free tile no other mob claims and that wouldn't hurt
    /// the mob. Each candidate is asked at most once per search.
    /// </summary>
    private bool NextValid(CoverSearch search, ref int cursor, out int index)
    {
        var candidates = search.Candidates;
        while (cursor < candidates.Count)
        {
            index = cursor++;
            var (_, _, tile, coordinates) = candidates[index];
            // A tile the mob was refused a move to a moment ago is passed over until the refusal runs out.
            if (IsFree(coordinates)
                && !(search.Cover!.Refused.TryGetValue(tile, out var refused) && _timing.CurTime < refused)
                && !_errands.TileClaimedByOther(search.Owner, search.Grid, tile)
                && !_hazard.IsHazard(search.Owner, search.Grid, tile))
                return true;
        }

        index = -1;
        return false;
    }

    /// <summary>Paths to a candidate and adds the path's costs to its score; no total when the path won't do.</summary>
    private async Task<(bool Cancelled, float? Total, PathResultEvent? Path)> ScorePath(CoverSearch search,
        EntityCoordinates coordinates, float score, CancellationToken cancelToken)
    {
        var path = await _pathfinding.GetPath(search.Owner, search.Origin, coordinates, 0.5f, cancelToken,
            _pathfinding.GetFlags(search.Blackboard!));
        if (cancelToken.IsCancellationRequested)
            return (true, null, null);

        if (path.Result != PathResult.Path
            || search.PathLimit > 0f && _senses.PathApproaches(path, search.Threat, search.PathLimit)
            || _windowCare.PathBreaksVentingWindow(search.Owner, path)
            || _hazard.PathInBlast(search.Owner, path)
            || search.Fire && NeedsSmash(path))
            return (false, null, null);

        var cover = search.Cover!;
        var total = score
            - cover.PathFireLineWeight * PathCrossings(path, search.Grid, search.Shooters, search.OwnLocal, search.ThreatLocal, cover.FireLineClearance)
            - search.Weights.SharedPathWeight * SharedNodes(path, search.HasSquadPath ? search.SquadPath : null);
        return total >= -cover.MaxMoveCost ? (false, total, path) : (false, null, null);
    }

    /// <summary>One cover search's lists and settings, pooled so a search allocates none.</summary>
    private sealed class CoverSearch
    {
        public readonly List<MapCoordinates> Others = new();
        public readonly List<(float Score, int Order, Vector2i Tile, EntityCoordinates Coordinates)> Candidates = new();
        public readonly List<int> Partial = new();
        public readonly List<(float Score, Vector2i Tile, EntityCoordinates Coordinates)> Open = new();
        public readonly List<Vector2> Avoid = new();
        public readonly List<Vector2> Shooters = new();
        public readonly HashSet<Vector2i> SquadPath = new();

        public EntityUid Owner;
        public MobCoverComponent? Cover;
        public EntityCoordinates Origin;
        public MapCoordinates Threat;
        public EntityUid Grid;
        public Vector2 OwnLocal;
        public Vector2 ThreatLocal;
        public float PathLimit;
        public bool Fire;
        public CoverPickWeights Weights;
        public NPCBlackboard? Blackboard;
        public bool HasSquadPath;

        /// <summary>Notes what the path scoring needs, once the search knows it.</summary>
        public void Set(EntityUid owner, MobCoverComponent cover, EntityCoordinates origin, MapCoordinates threat,
            EntityUid grid, Vector2 ownLocal, Vector2 threatLocal, float pathLimit, bool fire, CoverPickWeights weights,
            NPCBlackboard blackboard, bool hasSquadPath)
        {
            Owner = owner;
            Cover = cover;
            Origin = origin;
            Threat = threat;
            Grid = grid;
            OwnLocal = ownLocal;
            ThreatLocal = threatLocal;
            PathLimit = pathLimit;
            Fire = fire;
            Weights = weights;
            Blackboard = blackboard;
            HasSquadPath = hasSquadPath;
        }

        public void Clear()
        {
            Others.Clear();
            Candidates.Clear();
            Partial.Clear();
            Open.Clear();
            Avoid.Clear();
            Shooters.Clear();
            SquadPath.Clear();
            Cover = null;
            Blackboard = null;
        }
    }

    /// <summary>Whether the path has to break through something solid, such as a grille or window.</summary>
    private static bool NeedsSmash(PathResultEvent path)
    {
        foreach (var node in path.Path)
        {
            if (node.Data.Damage > 0f
                && (node.Data.CollisionLayer & (int) CollisionGroup.Impassable) != 0
                && (node.Data.Flags & PathfindingBreadcrumbFlag.Door) == 0)
                return true;
        }

        return false;
    }

    /// <summary>Whether the mob stands in its gun's band with a clear shot, so it fires from where it is.</summary>
    private bool FiresFromHere(EntityUid owner, MapCoordinates own, MapCoordinates threat, float threatDistance, float radius)
    {
        if (threatDistance > radius
            || _senses.Sense(owner) is not { Hostile: { } hostile, HostileVisible: true }
            || !_combat.HasClearShot(owner, hostile)
            || !_cover.IsExposed(threat, own))
            return false;

        if (TryComp<MobKeepDistanceComponent>(owner, out var keep)
            && threatDistance < _combat.KeepDistance(owner, keep))
            return false;

        return !TryComp<MobAimComponent>(owner, out var aim)
            || !_senses.AllyInFireLine(owner, own, threat, aim.FireLineRange, aim.FireLineSpread, aim.FireLineBody);
    }

    /// <summary>Notes the picked point so the next search of this mode keeps it unless a point is clearly better.</summary>
    public void Remember(Entity<MobCoverComponent> mob, CoverPointMode mode, EntityCoordinates target)
    {
        if (_transform.GetGrid(target) is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
            return;

        mob.Comp.LastPickGrid = grid;
        mob.Comp.LastPickTile = _map.LocalToTile(grid, gridComp, target);
        mob.Comp.LastPickMode = mode;
        mob.Comp.LastPickAt = _timing.CurTime;
    }

    /// <summary>Whether the point is hidden from every one of the threats.</summary>
    private bool HiddenFromAll(List<MapCoordinates> threats, MapCoordinates point, float margin)
    {
        foreach (var threat in threats)
        {
            if (!_cover.IsHidden(threat, point, margin))
                return false;
        }

        return true;
    }

    /// <summary>Whether a free tile next to this one is hidden from the threat.</summary>
    private bool HasCoverBeside(EntityUid gridUid, MapGridComponent grid, Vector2i tile, MapCoordinates threat)
    {
        for (var dx = -1; dx <= 1; dx++)
        {
            for (var dy = -1; dy <= 1; dy++)
            {
                if (dx == 0 && dy == 0)
                    continue;

                var beside = _map.GridTileToLocal(gridUid, grid, tile + new Vector2i(dx, dy));
                if (IsFree(beside) && !_cover.IsExposed(threat, _transform.ToMapCoordinates(beside)))
                    return true;
            }
        }

        return false;
    }

    /// <summary>How far, sideways along the squad's line, a point is from the member's own lane.</summary>
    private float LaneMiss(MobSquadComponent? squad, MapCoordinates threat, EntityCoordinates coordinates, float laneWeight)
    {
        if (squad is not { Role: MobSquadRole.Line } || squad.LineAxis == Vector2.Zero)
            return 0f;

        var point = _transform.ToMapCoordinates(coordinates).Position - threat.Position;
        var across = new Vector2(-squad.LineAxis.Y, squad.LineAxis.X);
        return laneWeight * MathF.Abs(Vector2.Dot(point, across) - squad.LaneOffset);
    }

    /// <summary>Collects the path tiles squad mates are walking, so two members don't take the same route.</summary>
    private bool GatherSquadPaths(EntityUid owner, HashSet<Vector2i> tiles)
    {
        tiles.Clear();
        if (!_squad.TryGetGroup(owner, out var group) || group.Members.Count < 2)
            return false;

        foreach (var member in group.Members)
        {
            if (member == owner || !TryComp<NPCSteeringComponent>(member, out var steering))
                continue;

            foreach (var node in steering.CurrentPath)
            {
                var point = _transform.ToMapCoordinates(node.Coordinates).Position;
                tiles.Add(new Vector2i((int) MathF.Floor(point.X), (int) MathF.Floor(point.Y)));
            }
        }

        return true;
    }

    /// <summary>How many tiles of the path squad mates are already walking.</summary>
    private int SharedNodes(PathResultEvent path, HashSet<Vector2i>? squadPath)
    {
        if (squadPath == null || squadPath.Count == 0)
            return 0;

        var shared = 0;
        foreach (var node in path.Path)
        {
            var point = _transform.ToMapCoordinates(node.Coordinates).Position;
            if (squadPath.Contains(new Vector2i((int) MathF.Floor(point.X), (int) MathF.Floor(point.Y))))
                shared++;
        }

        return shared;
    }

    /// <summary>How many path nodes, away from the mob's start, lie in an ally's line of fire on the threat.</summary>
    private int PathCrossings(PathResultEvent path, EntityUid gridUid, List<Vector2> shooters, Vector2 ownLocal, Vector2 threatLocal, float clearance)
    {
        if (shooters.Count == 0)
            return 0;

        var crossings = 0;
        foreach (var node in path.Path)
        {
            var point = _transform.ToCoordinates(gridUid, _transform.ToMapCoordinates(node.Coordinates)).Position;
            if ((point - ownLocal).Length() < clearance)
                continue;

            foreach (var shooter in shooters)
            {
                if (SegmentDistance(point, shooter, threatLocal) > clearance)
                    continue;

                crossings++;
                break;
            }
        }

        return crossings;
    }

    /// <summary>Whether segment a-b properly crosses segment c-d.</summary>
    private static bool SegmentsCross(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        var first = Side(c, d, a) * Side(c, d, b);
        var second = Side(a, b, c) * Side(a, b, d);
        return first < 0f && second < 0f;
    }

    private static float Side(Vector2 from, Vector2 to, Vector2 point)
    {
        return (to.X - from.X) * (point.Y - from.Y) - (to.Y - from.Y) * (point.X - from.X);
    }

    /// <summary>The distance from a point to the closest point on a segment.</summary>
    private static float SegmentDistance(Vector2 point, Vector2 from, Vector2 to)
    {
        var line = to - from;
        var length = line.LengthSquared();
        if (length < 0.0001f)
            return (point - from).Length();

        var along = Math.Clamp(Vector2.Dot(point - from, line) / length, 0f, 1f);
        return (point - (from + line * along)).Length();
    }

    private bool IsFree(EntityCoordinates coordinates)
    {
        return _pathfinding.GetPoly(coordinates) is { } poly && poly.Data.IsFreeSpace;
    }
}
