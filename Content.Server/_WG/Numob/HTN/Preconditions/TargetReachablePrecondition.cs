using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;
using Content.Shared.Interaction;
using Content.Shared.Weapons.Melee;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Checks reachability, optionally accepting line of sight.</summary>
[NumobRequires]
public sealed partial class TargetReachablePrecondition : HTNPrecondition
{
    [Dependency] private IEntityManager _entManager = default!;
    private NumobSystem _ai = default!;
    private MobSensesSystem _senses = default!;
    private SharedTransformSystem _transform = default!;
    private SharedInteractionSystem _interaction = default!;

    /// <summary>Blackboard key of the target.</summary>
    [DataField]
    public string TargetKey = NumobBlackboard.Target;

    /// <summary>Also met when the target is out of reach but in sight within vision range.</summary>
    [DataField]
    public bool AllowLineOfSight;

    /// <summary>Blackboard key of the range within which the target counts as reached with no path.</summary>
    [DataField]
    public string TouchRangeKey = NumobBlackboard.MeleeRange;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _ai = sysManager.GetEntitySystem<NumobSystem>();
        _senses = sysManager.GetEntitySystem<MobSensesSystem>();
        _transform = sysManager.GetEntitySystem<SharedTransformSystem>();
        _interaction = sysManager.GetEntitySystem<SharedInteractionSystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        if (!blackboard.TryGetValue<EntityUid>(TargetKey, out var target, _entManager)
            || !_entManager.EntityExists(target))
            return false;

        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        var targetPosition = _transform.GetMapCoordinates(target);

        if (_ai.CanReach(owner, targetPosition))
            return true;

        // A target the mob can hit from where it stands needs no path, which a mob on a blocked tile never gets.
        // Something solid between the two, such as a window, still counts as out of reach.
        var touch = blackboard.GetValueOrDefault<float>(TouchRangeKey, _entManager);
        if (_entManager.TryGetComponent<MeleeWeaponComponent>(owner, out var weapon))
            touch = MathF.Max(touch, weapon.Range);

        if (touch > 0f && _interaction.InRangeUnobstructed(owner, target, touch))
            return true;

        if (!AllowLineOfSight)
            return false;

        var vision = blackboard.GetValueOrDefault<float>(blackboard.GetVisionRadiusKey(_entManager), _entManager);
        return _senses.CanSeeEntity(owner, target, vision);
    }
}
