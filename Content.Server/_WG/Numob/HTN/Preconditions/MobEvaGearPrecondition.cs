using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>
/// Met while a mob has a reason to fetch pressure gear, or with <see cref="Return"/> to put it back.
/// </summary>
public sealed partial class MobEvaGearPrecondition : HTNPrecondition, INumobRequirements
{
    private MobEvaGearSystem _eva = default!;

    /// <summary>Asks whether gear it took from storage should go back.</summary>
    [DataField]
    public bool Return;

    /// <summary>Met only when the reason is a hostile the mob cannot walk to.</summary>
    [DataField]
    public bool Away;

    /// <summary>Met only when the reason is bad air on the mob's own tile.</summary>
    [DataField]
    public bool Air;

    /// <summary>Met only while the mob is off any grid, whatever it wears.</summary>
    [DataField]
    public bool Adrift;

    [Dependency] private IEntityManager _entManager = default!;

    public void GetRequirements(List<Type> required)
    {
        if (!Adrift)
            required.Add(typeof(MobEvaGearComponent));
    }

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _eva = sysManager.GetEntitySystem<MobEvaGearSystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (Adrift)
            return _entManager.System<NumobSystem>().IsAdrift(owner);

        if (Away)
            return _eva.WantsGearAway(owner);

        if (Air)
            return _eva.WantsGearForAir(owner);

        return Return ? _eva.ShouldReturn(owner) : _eva.WantsGear(owner);
    }
}
