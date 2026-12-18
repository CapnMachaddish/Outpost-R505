using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Checks the wary state the mob acts on (<see cref="MobWarySystem.GetActingState"/>).</summary>
public sealed partial class MobWaryPrecondition : HTNPrecondition, INumobRequirements
{
    private MobWarySystem _wary = default!;

    /// <summary>The wary states that meet it.</summary>
    [DataField(required: true)]
    public List<MobWaryState> States = new();

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _wary = sysManager.GetEntitySystem<MobWarySystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        return States.Contains(_wary.GetActingState(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner)));
    }

    public void GetRequirements(List<Type> required)
    {
        // A mob without wariness is always Calm.
        if (!States.Contains(MobWaryState.Calm))
            required.Add(typeof(MobWaryComponent));
    }
}
