using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>
/// Met while a merciful mob has a downed foe to disarm, or with <see cref="Cuffs"/> one to cuff too, or with
/// <see cref="Stash"/> taken weapons to bring to an armoury.
/// </summary>
[NumobRequires(typeof(MobMercyComponent))]
public sealed partial class MobMercyPrecondition : HTNPrecondition
{
    private MobMercySystem _mercy = default!;

    /// <summary>Met only when the mob has cuffs for the foe, which it then fetches first.</summary>
    [DataField]
    public bool Cuffs;

    /// <summary>Asks whether the mob has taken weapons and an armoury to bring them to.</summary>
    [DataField]
    public bool Stash;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _mercy = sysManager.GetEntitySystem<MobMercySystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        return Stash ? _mercy.CanStash(owner) : _mercy.CanSubdue(owner, Cuffs);
    }
}
