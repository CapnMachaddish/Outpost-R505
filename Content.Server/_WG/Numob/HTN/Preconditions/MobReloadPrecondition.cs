using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Checks whether the gun needs reloading, readying or storage.</summary>
public sealed partial class MobReloadPrecondition : HTNPrecondition, INumobRequirements
{
    private MobInventorySystem _inventory = default!;

    /// <summary>Checks for a dry gun in place of one to reload or ready.</summary>
    [DataField]
    public bool Dry;

    /// <summary>With dry, also needs a worn bag that takes the gun.</summary>
    [DataField]
    public bool Stow;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _inventory = sysManager.GetEntitySystem<MobInventorySystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        return Dry
            ? Stow ? _inventory.CanStowGun(owner) : _inventory.IsDry(owner)
            : _inventory.CanReload(owner) || _inventory.NeedsReady(owner);
    }

    public void GetRequirements(List<Type> required)
    {
        if (Dry && Stow)
            required.Add(typeof(MobInventoryComponent));
    }
}
