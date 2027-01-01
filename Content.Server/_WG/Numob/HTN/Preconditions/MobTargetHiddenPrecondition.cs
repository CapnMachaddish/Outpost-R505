using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Checks how long the target has been out of sight.</summary>
[NumobRequires(typeof(MobSensesComponent))]
public sealed partial class MobTargetHiddenPrecondition : HTNPrecondition
{
    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private IGameTiming _timing = default!;
    private NumobSystem _ai = default!;
    private MobSensesSystem _senses = default!;
    private SharedTransformSystem _transform = default!;

    /// <summary>Seconds the hostile must have been out of sight.</summary>
    [DataField]
    public float MinHidden;

    /// <summary>Seconds out of sight at which the window closes, or the mob's suppress window when unset.</summary>
    [DataField]
    public float? MaxHidden;

    /// <summary>How far the mob must be from where it last saw the hostile, or 0 for no limit.</summary>
    [DataField]
    public float MinDistance;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _ai = sysManager.GetEntitySystem<NumobSystem>();
        _senses = sysManager.GetEntitySystem<MobSensesSystem>();
        _transform = sysManager.GetEntitySystem<SharedTransformSystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (_senses.Sense(owner) is not { Hostile: not null, HostileVisible: false } senses
            || senses.LastSeen <= TimeSpan.Zero)
            return false;

        var max = MaxHidden;
        if (max == null && _entManager.TryGetComponent<MobAimComponent>(owner, out var aim))
            max = (float) aim.SuppressWindow.TotalSeconds;

        var hidden = (_timing.CurTime - senses.LastSeen).TotalSeconds;
        if (max == null || hidden < MinHidden || hidden >= max)
            return false;

        if (MinDistance <= 0f)
            return true;

        var own = _transform.GetMapCoordinates(owner);
        var seen = _ai.ToMap(senses.LastSeenPosition);
        return seen.MapId != own.MapId || (own.Position - seen.Position).Length() >= MinDistance;
    }
}
