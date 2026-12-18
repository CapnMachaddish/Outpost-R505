using Robust.Shared.Timing;
using Content.Shared.Interaction;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Map;
using Robust.Shared.Random;
using System.Threading;
using System.Threading.Tasks;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>Suppress the target's last known position.</summary>
public sealed partial class MobSuppressOperator : MobOperator, INumobRequirements
{
    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;
    private NumobSystem _ai = default!;
    private MobCombatSystem _combat = default!;
    private MobCoverSystem _cover = default!;
    private MobSquadSystem _squad = default!;
    private MobSensesSystem _senses = default!;
    private RotateToFaceSystem _rotate = default!;
    private SharedGunSystem _gun = default!;
    private SharedTransformSystem _transform = default!;
    private MobWindowCareSystem _windowCare = default!;

    private const string ShotsKey = "SuppressShots";
    private const string TimeKey = "SuppressTime";
    private const double FacingTolerance = 2;

    /// <summary>Shortest time to fire.</summary>
    [DataField]
    public TimeSpan Min = TimeSpan.FromSeconds(1.5);

    /// <summary>Longest time to fire. A value below <see cref="Min"/> counts as Min.</summary>
    [DataField]
    public TimeSpan Max = TimeSpan.FromSeconds(3);

    /// <summary>Fires at a visible hostile, else at where a hidden hostile was last seen.</summary>
    [DataField]
    public bool Visible;

    /// <summary>Runs while the mob has a suppress order instead of on a timer, at whichever position applies.</summary>
    [DataField]
    public bool Order;

    /// <summary>Fires at a visible hostile through grille or glass until the shot is clear, unless it vents.</summary>
    [DataField]
    public bool Blocked;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _ai = sysManager.GetEntitySystem<NumobSystem>();
        _combat = sysManager.GetEntitySystem<MobCombatSystem>();
        _cover = sysManager.GetEntitySystem<MobCoverSystem>();
        _squad = sysManager.GetEntitySystem<MobSquadSystem>();
        _senses = sysManager.GetEntitySystem<MobSensesSystem>();
        _rotate = sysManager.GetEntitySystem<RotateToFaceSystem>();
        _gun = sysManager.GetEntitySystem<SharedGunSystem>();
        _transform = sysManager.GetEntitySystem<SharedTransformSystem>();
        _windowCare = sysManager.GetEntitySystem<MobWindowCareSystem>();
    }

    protected override Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        // Update fails at once without a gun, which would replan into this task every tick.
        if (!_gun.TryGetGun(owner, out _))
            return Task.FromResult<(bool Valid, Dictionary<string, object>? Effects)>((false, null));

        if (Blocked)
            return Task.FromResult<(bool Valid, Dictionary<string, object>? Effects)>((CanBreakThrough(owner), null));

        var aim = _entManager.GetComponent<MobAimComponent>(owner);
        var valid = _entManager.TryGetComponent<MobSensesComponent>(owner, out var senses)
            && _ai.ToMap(senses.LastSeenPosition) is var lastSeen
            && lastSeen.MapId != MapId.Nullspace
            && (senses.HostileVisible
                ? Visible || Order
                : !Visible && _cover.IsExposed(lastSeen, _transform.GetMapCoordinates(owner)));
        if (valid && !Order && !senses!.HostileVisible
            && _timing.CurTime < aim.NextBlindFire
            && senses.LastSeen <= aim.BlindFireSeen)
            valid = false;

        // Fire around a visible hostile comes in short runs with a wait between them.
        if (valid && Visible && !Order && _timing.CurTime < aim.NextPressure)
            valid = false;

        return Task.FromResult<(bool Valid, Dictionary<string, object>? Effects)>((valid, null));
    }

    public override void Startup(NPCBlackboard blackboard)
    {
        base.Startup(blackboard);
        if (Order)
            return;

        var min = (float) Min.TotalSeconds;
        blackboard.SetValue(TimeKey, _random.NextFloat(min, MathF.Max(min, (float) Max.TotalSeconds)));
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        var timer = 0f;
        if (!Order && !blackboard.TryGetValue(TimeKey, out timer, _entManager)
            || !_entManager.TryGetComponent<MobSensesComponent>(owner, out var senses)
            || !_entManager.TryGetComponent<MobAimComponent>(owner, out var aim)
            || !Order && senses.HostileVisible != (Visible || Blocked)
            || _ai.ToMap(senses.LastSeenPosition).MapId == MapId.Nullspace
            || !_gun.TryGetGun(owner, out var gunEnt))
            return HTNOperatorStatus.Failed;

        if (Blocked && senses.Hostile is { } hostile && _combat.HasClearShot(owner, hostile))
            return HTNOperatorStatus.Finished;

        var gunUid = gunEnt.Owner;
        var gun = gunEnt.Comp;

        if (Order)
        {
            if (_squad.GetOrder(owner) != MobSquadOrderKind.Suppress)
                return HTNOperatorStatus.Finished;
        }
        else
        {
            timer -= frameTime;
            blackboard.SetValue(TimeKey, timer);
            if (timer <= 0f)
                return HTNOperatorStatus.Finished;
        }

        var xform = _entManager.GetComponent<TransformComponent>(owner);
        var own = _transform.GetMapCoordinates(owner, xform);
        var visible = Order ? senses.HostileVisible : Visible || Blocked;
        var target = _ai.ToMap(visible ? senses.HostilePosition : senses.LastSeenPosition);
        if (own.MapId != target.MapId)
            return HTNOperatorStatus.Failed;

        var goal = (target.Position - own.Position).ToWorldAngle();
        var facing = _transform.GetWorldRotation(xform);
        if (Math.Abs(Angle.ShortestDistance(facing, goal).Degrees) > FacingTolerance
            && !_rotate.TryRotateTo(owner, goal, frameTime, Angle.FromDegrees(30), float.MaxValue, xform)
            || !_gun.CanShoot(gun))
            return HTNOperatorStatus.Continuing;

        var shots = blackboard.GetValueOrDefault<int>(ShotsKey, _entManager);
        if (shots >= aim.SuppressRounds)
            return HTNOperatorStatus.Finished;

        var scatter = visible ? _random.NextVector2(aim.PressureMissMin, aim.PressureMissMax) : _random.NextVector2(aim.SuppressScatter);
        var scattered = new MapCoordinates(target.Position + scatter, target.MapId);
        var fired = aim.Shots;
        _gun.AttemptShoot(owner, gunUid, gun, _transform.ToCoordinates(scattered));
        if (aim.Shots != fired)
        {
            blackboard.SetValue(ShotsKey, shots + 1);
            if (Visible && !Order)
                aim.NextPressure = _timing.CurTime + aim.PressureCooldown;

            if (!visible)
            {
                aim.NextBlindFire = _timing.CurTime + aim.BlindFireCooldown;
                aim.BlindFireSeen = senses.LastSeen;
            }

            _ai.Tally(visible ? NumobStat.PressureShots : NumobStat.HiddenShots);
        }

        return HTNOperatorStatus.Continuing;
    }

    /// <summary>Whether the mob sees its hostile, has no clear shot and may shoot through what is in the way.</summary>
    private bool CanBreakThrough(EntityUid owner)
    {
        if (_senses.Sense(owner) is not { Hostile: { } hostile, HostileVisible: true } senses
            || _combat.HasClearShot(owner, hostile))
            return false;

        return !_windowCare.Cares(owner)
            || !_windowCare.VentingWindowOnLine(owner, _transform.GetMapCoordinates(owner), _ai.ToMap(senses.HostilePosition), 0f);
    }

    public override void TaskShutdown(NPCBlackboard blackboard, HTNOperatorStatus status)
    {
        base.TaskShutdown(blackboard, status);
        blackboard.Remove<int>(ShotsKey);
        if (Order)
            _squad.ClearOrder(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner));
        else
            blackboard.Remove<float>(TimeKey);
    }

    public void GetRequirements(List<Type> required)
    {
        required.Add(typeof(MobAimComponent));
        required.Add(typeof(MobSensesComponent));
        if (Order)
            required.Add(typeof(MobSquadComponent));
    }
}
