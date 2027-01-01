using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Checks the morale state the mob acts on (<see cref="MobMoraleSystem.GetActingState"/>).</summary>
public sealed partial class MobMoralePrecondition : HTNPrecondition, INumobRequirements
{
    private MobMoraleSystem _morale = default!;

    /// <summary>The morale state to match.</summary>
    [DataField(required: true)]
    public MobMoraleState State;

    /// <summary>Also met by any worse state.</summary>
    [DataField]
    public bool OrWorse;

    /// <summary>Met when the state doesn't match instead.</summary>
    [DataField]
    public bool Invert;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _morale = sysManager.GetEntitySystem<MobMoraleSystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        var state = _morale.GetActingState(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner));
        var met = OrWorse ? state >= State : state == State;
        return met != Invert;
    }

    public void GetRequirements(List<Type> required)
    {
        // A mob without morale is always Steady.
        var steady = OrWorse ? MobMoraleState.Steady >= State : State == MobMoraleState.Steady;
        if (steady == Invert)
            required.Add(typeof(MobMoraleComponent));
    }
}
