namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>Select compatible ammo for the held gun.</summary>
[NumobRequires]
public sealed partial class MobFindAmmoOperator : MobFindItemBaseOperator
{
    private MobInventorySystem _inventory = default!;

    /// <summary>Looks for an ammo box to refill the magazine from instead of ammo to reload with.</summary>
    [DataField]
    public bool Refill;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _inventory = sysManager.GetEntitySystem<MobInventorySystem>();
    }

    protected override bool TryFind(EntityUid owner, out EntityUid item)
    {
        if (Refill)
            return _inventory.TryFindRefill(owner, out item, out _);

        if (!_inventory.TryGetHeldGun(owner, out item))
            return false;

        var gun = item;
        return !_inventory.NeedsAmmo(gun) && !_inventory.ReloadsEarly(owner, gun) || _inventory.TryFindAmmo(owner, gun, out item);
    }
}
