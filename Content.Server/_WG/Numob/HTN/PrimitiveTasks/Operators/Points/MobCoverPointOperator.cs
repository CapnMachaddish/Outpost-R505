using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Points;

/// <summary>Picks a point by <see cref="MobTacticsSystem.PickCoverPoint"/>, claims it and tells the squad.</summary>
public abstract partial class MobCoverPointOperator : MobPointOperator
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    private MobBarkSystem _bark = default!;
    private MobErrandSystem _errands = default!;
    private MobSquadSystem _squad = default!;
    private SharedMapSystem _map = default!;

    /// <summary>Set on the plan when the point is a new pick, so it is remembered only if the plan runs.</summary>
    private const string PickedKey = "NumobCoverPicked";
    private const string RefusedKey = "NumobCoverRefused";

    protected override NumobStat PickStat => NumobStat.CoverPicks;

    /// <summary>Score lost per path tile a squad mate is already walking.</summary>
    [DataField]
    public float SharedPathWeight = 0.5f;

    /// <summary>The kind of point this operator picks.</summary>
    protected abstract CoverPointMode Mode { get; }

    protected virtual float SideBonus => 0f;

    protected virtual float LaneWeight => 0f;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _bark = sysManager.GetEntitySystem<MobBarkSystem>();
        _errands = sysManager.GetEntitySystem<MobErrandSystem>();
        _squad = sysManager.GetEntitySystem<MobSquadSystem>();
        _map = sysManager.GetEntitySystem<SharedMapSystem>();
    }

    protected override async Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        var weights = new CoverPickWeights(SideBonus, LaneWeight, SharedPathWeight);
        if (await Tactics.PickCoverPoint(owner, Mode, weights, blackboard, cancelToken) is not { } pick)
            return (false, null);

        var effects = new Dictionary<string, object> { { TargetKey, pick.Target } };
        if (pick.Path != null)
            effects[PathfindKey] = pick.Path;

        if (pick.Picked)
            effects[PickedKey] = true;

        return (true, effects);
    }

    public override void Startup(NPCBlackboard blackboard)
    {
        base.Startup(blackboard);

        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        var picked = blackboard.TryGetValue<bool>(PickedKey, out var isPick, EntManager) && isPick;
        blackboard.Remove<bool>(PickedKey);
        if (!blackboard.TryGetValue<EntityCoordinates>(TargetKey, out var target, EntManager)
            || !EntManager.TryGetComponent<MobCoverComponent>(owner, out var cover)
            || TransformSystem.GetGrid(target) is not { } gridUid
            || !EntManager.TryGetComponent<MapGridComponent>(gridUid, out var grid))
            return;

        if (picked)
            Tactics.Remember((owner, cover), Mode, target);

        // Another mob holds the tile: this point is not ours, and Update fails the plan so it picks again.
        if (!_errands.TryClaimTile(owner, gridUid, _map.LocalToTile(gridUid, grid, target), cover.ClaimTime))
        {
            blackboard.SetValue(RefusedKey, true);
            return;
        }

        if (Mode is CoverPointMode.Flank or CoverPointMode.Approach)
            _squad.RequestSupport(owner);

        if (Mode is CoverPointMode.Flank or CoverPointMode.Fire or CoverPointMode.Clear)
        {
            _squad.StartMove(owner);
            _squad.EndWait(owner);
        }

        if (Mode == CoverPointMode.Flank && EntManager.TryGetComponent<MobFlankComponent>(owner, out var flank))
        {
            flank.NextFlank = _timing.CurTime + TimeSpan.FromSeconds(_random.NextFloat(flank.CooldownMin, flank.CooldownMax));
            _bark.TryBark(owner, MobBarkKind.Flank);
        }
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        return blackboard.Remove<bool>(RefusedKey) ? HTNOperatorStatus.Failed : base.Update(blackboard, frameTime);
    }
}

/// <summary>Find cover from the target.</summary>
[NumobRequires(typeof(MobCoverComponent), typeof(MobSensesComponent))]
public sealed partial class MobPickCoverOperator : MobCoverPointOperator
{
    protected override CoverPointMode Mode => CoverPointMode.Cover;
}

/// <summary>Choose a flanking position on the assigned side.</summary>
[NumobRequires(typeof(MobCoverComponent), typeof(MobSensesComponent), typeof(MobFlankComponent))]
public sealed partial class MobPickFlankOperator : MobCoverPointOperator
{
    /// <summary>Score a flanker gets for a point on the side its squad gave it.</summary>
    [DataField("sideBonus")]
    public float SideBonusScore = 6f;

    protected override CoverPointMode Mode => CoverPointMode.Flank;

    protected override float SideBonus => SideBonusScore;
}

/// <summary>Find a tile closer to the threat.</summary>
[NumobRequires(typeof(MobCoverComponent), typeof(MobSensesComponent), typeof(MobFlankComponent))]
public sealed partial class MobPickApproachOperator : MobCoverPointOperator
{
    protected override CoverPointMode Mode => CoverPointMode.Approach;
}

/// <summary>Choose a firing position near the assigned lane.</summary>
[NumobRequires(typeof(MobCoverComponent), typeof(MobSensesComponent))]
public sealed partial class MobPickFirePointOperator : MobCoverPointOperator
{
    /// <summary>Score lost per tile a line holder's point is off its lane.</summary>
    [DataField("laneWeight")]
    public float LaneWeightScore = 1f;

    protected override CoverPointMode Mode => CoverPointMode.Fire;

    protected override float LaneWeight => LaneWeightScore;
}

/// <summary>Find a clear shot past allies.</summary>
[NumobRequires(typeof(MobCoverComponent), typeof(MobSensesComponent), typeof(MobAimComponent))]
public sealed partial class MobPickClearPointOperator : MobCoverPointOperator
{
    protected override CoverPointMode Mode => CoverPointMode.Clear;
}

/// <summary>Find a concealed waiting spot without moving closer.</summary>
[NumobRequires(typeof(MobCoverComponent), typeof(MobSensesComponent))]
public sealed partial class MobPickWaitPointOperator : MobCoverPointOperator
{
    protected override CoverPointMode Mode => CoverPointMode.Wait;
}
