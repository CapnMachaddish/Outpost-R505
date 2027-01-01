using Content.Shared._Goobstation.Factory.Slots;
using Content.Shared.Power.EntitySystems;

namespace Content.Shared._WG.Lathe;

/// <summary>Lets a robotic arm feed a parts silo. Parts can't be taken out this way.</summary>
public sealed partial class AutomatedPartsSilo : AutomationSlot
{
    private SharedFabricationSiloSystem _silo = default!;
    private SharedPowerReceiverSystem _power = default!;

    private EntityQuery<FabricationSiloComponent> _siloQuery;

    public override void Initialize()
    {
        base.Initialize();
        _silo = EntMan.System<SharedFabricationSiloSystem>();
        _power = EntMan.System<SharedPowerReceiverSystem>();
        _siloQuery = EntMan.GetEntityQuery<FabricationSiloComponent>();
    }

    public override bool Insert(EntityUid item)
    {
        return CanInsert(item) && _siloQuery.TryComp(Owner, out var silo) && _silo.TryStorePart((Owner, silo), item);
    }

    public override bool CanInsert(EntityUid item)
    {
        return base.CanInsert(item) &&
               _power.IsPowered(Owner) &&
               _siloQuery.TryComp(Owner, out var silo) &&
               _silo.CanStorePart((Owner, silo), item);
    }
}
