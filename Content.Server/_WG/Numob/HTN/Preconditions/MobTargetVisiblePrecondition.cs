using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Checks visibility and optionally requires a clear shot.</summary>
public sealed partial class MobTargetVisiblePrecondition : HTNPrecondition, INumobRequirements
{
    [Dependency] private IEntityManager _entities = default!;
    private MobCombatSystem _combat = default!;
    private MobSensesSystem _senses = default!;
    private SharedTransformSystem _transform = default!;

    /// <summary>Met when the target is not visible instead.</summary>
    [DataField]
    public bool Invert;

    /// <summary>Also needs a clear shot, the line the gun system checks, so glass between counts as hidden.</summary>
    [DataField]
    public bool ClearShot;

    /// <summary>Also met for a hostile this close, seen or not, as one felt at the mob's back.</summary>
    [DataField]
    public float Within;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _combat = sysManager.GetEntitySystem<MobCombatSystem>();
        _senses = sysManager.GetEntitySystem<MobSensesSystem>();
        _transform = sysManager.GetEntitySystem<SharedTransformSystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        return IsVisible(owner) != Invert;
    }

    private bool IsVisible(EntityUid owner)
    {
        // The hostile can disappear between the last sense pass and this plan.
        if (_senses.Sense(owner) is not { Hostile: { } hostile } senses
            || !_entities.TryGetComponent<TransformComponent>(hostile, out var target))
            return false;

        // Measured to where the hostile is, not to where it was last seen.
        if (!senses.HostileVisible)
        {
            if (Within <= 0f)
                return false;

            var own = _transform.GetMapCoordinates(owner);
            var there = _transform.GetMapCoordinates(target);
            return own.MapId == there.MapId && (own.Position - there.Position).LengthSquared() <= Within * Within;
        }

        return !ClearShot || _combat.HasClearShot(owner, hostile);
    }

    public void GetRequirements(List<Type> required)
    {
        if (!Invert)
            required.Add(typeof(MobSensesComponent));
    }
}
