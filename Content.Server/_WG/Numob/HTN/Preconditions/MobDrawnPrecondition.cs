using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Checks for a weapon drawn from storage.</summary>
[NumobRequires(typeof(MobInventoryComponent))]
public sealed partial class MobDrawnPrecondition : HTNPrecondition
{
    private MobInventorySystem _inventory = default!;

    /// <summary>Met while nothing is drawn instead.</summary>
    [DataField]
    public bool Invert;

    /// <summary>Met instead while nothing is drawn but a weapon could be (<see cref="MobInventorySystem.CanDraw"/>).</summary>
    [DataField]
    public bool Drawable;

    /// <summary>Met instead while drawn with a place to put it away (<see cref="MobInventorySystem.CanHolster"/>).</summary>
    [DataField]
    public bool Holsterable;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _inventory = sysManager.GetEntitySystem<MobInventorySystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        var met = Drawable ? _inventory.CanDraw(owner)
            : Holsterable ? _inventory.CanHolster(owner)
            : _inventory.IsDrawn(owner);
        return met != Invert;
    }
}
