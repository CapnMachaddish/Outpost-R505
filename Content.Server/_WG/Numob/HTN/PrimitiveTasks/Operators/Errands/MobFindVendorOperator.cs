using Content.Shared.VendingMachines;
using Robust.Shared.Map;
using Robust.Shared.Random;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Errands;

/// <summary>What a mob buys from a vending machine.</summary>
public enum MobVendKind : byte
{
    /// <summary>Food that needs no utensil.</summary>
    Snack,
    Drink,

    /// <summary>Something that heals, from a medical store.</summary>
    Medicine,
}

/// <summary>Find a working vending machine and pick an item in stock.</summary>
[NumobRequires]
public sealed partial class MobFindVendorOperator : MobFindOperator
{
    [Dependency] private IRobustRandom _random = default!;
    private MobVendorSystem _vending = default!;

    private readonly List<string> _items = new();

    [DataField]
    public MobVendKind Sells = MobVendKind.Snack;

    /// <summary>Blackboard key the prototype of the item to buy goes in.</summary>
    [DataField]
    public string ItemKey = NumobBlackboard.VendItem;

    public MobFindVendorOperator()
    {
        Key = NumobBlackboard.Vendor;
        CoordinatesKey = NumobBlackboard.VendorCoordinates;
    }

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _vending = sysManager.GetEntitySystem<MobVendorSystem>();
    }

    protected override bool MayPlan(EntityUid owner) => _vending.CanShop(owner);

    protected override IEnumerable<EntityUid> Candidates(EntityUid owner, TransformComponent xform, MapCoordinates origin)
    {
        return InRange<VendingMachineComponent>(origin, MobFindPlacement.Anchored);
    }

    protected override bool Accept(EntityUid owner, EntityUid candidate, TransformComponent xform)
    {
        return EntManager.TryGetComponent<VendingMachineComponent>(candidate, out var vending)
            && _vending.CanOrder(owner, candidate, vending) && Stock(owner, vending);
    }

    protected override void AddEffects(EntityUid owner, EntityUid found, Dictionary<string, object> effects)
    {
        if (EntManager.TryGetComponent<VendingMachineComponent>(found, out var vending) && Stock(owner, vending))
            effects[ItemKey] = _random.Pick(_items);
    }

    /// <summary>Fills the list with what the machine sells of the kind; false when it sells none.</summary>
    private bool Stock(EntityUid owner, VendingMachineComponent vending)
    {
        _items.Clear();
        foreach (var entry in vending.Inventory.Values)
        {
            if (entry.Amount > 0 && _vending.Product(owner, entry.ID) == Sells)
                _items.Add(entry.ID);
        }

        return _items.Count > 0;
    }
}
