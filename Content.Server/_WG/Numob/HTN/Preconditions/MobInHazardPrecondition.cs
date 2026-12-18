using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;
using Robust.Shared.Map;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Checks for hazardous ground or recent environmental damage.</summary>
[NumobRequires(typeof(MobHazardComponent))]
public sealed partial class MobInHazardPrecondition : HTNPrecondition
{
    [Dependency] private IEntityManager _entManager = default!;

    private MobHazardSystem _hazard = default!;

    /// <summary>Met only when the mob burns on a safe tile, so rolling puts it out.</summary>
    [DataField]
    public bool BurningOnSafe;

    /// <summary>Asks about the coordinates under this blackboard key in place of the mob's own tile.</summary>
    [DataField]
    public string? TargetKey;

    [DataField]
    public bool Invert;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _hazard = sysManager.GetEntitySystem<MobHazardSystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (TargetKey != null)
        {
            return blackboard.TryGetValue<EntityCoordinates>(TargetKey, out var target, _entManager)
                   && _hazard.IsHazard(owner, target) != Invert;
        }

        return (BurningOnSafe ? _hazard.ShouldResistFire(owner) : _hazard.InHazard(owner)) != Invert;
    }
}
