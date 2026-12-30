using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;
using Content.Shared.Weapons.Melee;
using Robust.Shared.Map;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>
/// Met when the target is within the range or exactly at it, which is where a move with that range stops.
/// </summary>
[NumobRequires]
public sealed partial class MobTargetInReachPrecondition : HTNPrecondition
{
    [Dependency] private IEntityManager _entManager = default!;
    private NumobSystem _ai = default!;
    private SharedMeleeWeaponSystem _melee = default!;
    private SharedTransformSystem _transform = default!;

    /// <summary>Blackboard key of the target.</summary>
    [DataField]
    public string TargetKey = NumobBlackboard.Target;

    /// <summary>Blackboard key of the range.</summary>
    [DataField]
    public string RangeKey = NumobBlackboard.MeleeRange;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _ai = sysManager.GetEntitySystem<NumobSystem>();
        _melee = sysManager.GetEntitySystem<SharedMeleeWeaponSystem>();
        _transform = sysManager.GetEntitySystem<SharedTransformSystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        // In planning the owner's coordinates are where the move before this step ends, not where the mob stands.
        if (!blackboard.TryGetValue<EntityCoordinates>(NPCBlackboard.OwnerCoordinates, out var coordinates, _entManager)
            || !blackboard.TryGetValue<EntityUid>(TargetKey, out var target, _entManager)
            || !_entManager.EntityExists(target))
            return false;

        // A mob that cannot move ends no move at its target, so it reaches only from where it stands, as far as its
        // weapon goes.
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        var walks = _ai.CanWalk(owner);
        var own = walks ? _transform.ToMapCoordinates(coordinates) : _transform.GetMapCoordinates(owner);
        var there = _transform.GetMapCoordinates(target);
        var range = blackboard.GetValueOrDefault<float>(RangeKey, _entManager);
        if (!walks && _melee.TryGetWeapon(owner, out _, out var weapon))
            range = MathF.Max(range, weapon.Range);

        return own.MapId == there.MapId && (there.Position - own.Position).Length() <= range;
    }
}
