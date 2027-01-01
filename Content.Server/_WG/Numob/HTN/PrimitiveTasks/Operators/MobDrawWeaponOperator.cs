using Content.Server.NPC;
using Content.Server.NPC.HTN;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>Draw the best available weapon.</summary>
[NumobRequires]
public sealed partial class MobDrawWeaponOperator : MobOperator
{
    private MobInventorySystem _inventory = default!;
    private MobSensesSystem _senses = default!;

    /// <summary>Also readies the drawn gun.</summary>
    [DataField]
    public bool Ready;

    /// <summary>Fails when no weapon came out.</summary>
    [DataField]
    public bool Require;

    /// <summary>
    /// When set, draws only for a mob in contact or that lost contact within this long, as the holster's own window,
    /// so a calm treatment or reload planned through the fight layer leaves the weapon put away.
    /// </summary>
    [DataField]
    public TimeSpan ContactWithin;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _inventory = sysManager.GetEntitySystem<MobInventorySystem>();
        _senses = sysManager.GetEntitySystem<MobSensesSystem>();
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (ContactWithin > TimeSpan.Zero && !_senses.InContact(owner, ContactWithin))
            return Require ? HTNOperatorStatus.Failed : HTNOperatorStatus.Finished;

        var drawn = _inventory.TryDraw(owner);
        if (drawn && Ready)
            _inventory.TryReady(owner);
        return drawn || !Require ? HTNOperatorStatus.Finished : HTNOperatorStatus.Failed;
    }
}
