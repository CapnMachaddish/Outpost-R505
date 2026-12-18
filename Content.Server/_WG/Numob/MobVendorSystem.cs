using Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Errands;
using Content.Server.Medical.Components;
using Content.Server.Nutrition.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.ActionBlocker;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Nutrition.Components;
using Content.Shared.VendingMachines;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Numob;

/// <summary>Checks both planned and actual orders against the mob's hands, access and needs.</summary>
public sealed class MobVendorSystem : EntitySystem
{
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private MobItemUseSystem _items = default!;
    [Dependency] private MobErrandSystem _errands = default!;

    /// <summary>A failed collection holds off every vending branch, even at another machine.</summary>
    public bool CanShop(EntityUid mob)
    {
        return _errands.MayRetry(mob, typeof(MobVendOperator)) && _hands.TryGetEmptyHand(mob, out _);
    }

    /// <summary>NPCs have no shopping budget and must leave credits in the machine for their owner.</summary>
    public bool CanOrder(EntityUid mob, EntityUid machine, VendingMachineComponent vendor)
    {
        return !vendor.RequiresCash && !vendor.Broken && !vendor.Ejecting && Transform(machine).Anchored
            && this.IsPowered(machine, EntityManager) && _blocker.CanInteract(mob, machine)
            && (!TryComp<AccessReaderComponent>(machine, out var reader) || _access.IsAllowed(mob, machine, reader));
    }

    /// <summary>Ordinary refreshments only. Fuel tanks can be drunk from and some species eat clothing.</summary>
    public MobVendKind? Product(EntityUid mob, string id)
    {
        if (!_prototypes.TryIndex<EntityPrototype>(id, out var proto))
            return null;

        if (proto.TryGetComponent<FoodComponent>(out var food, _factory)
            && !food.UtensilRequired && !food.RequiresSpecialDigestion
            && id is "FoodSnackRaisins" or "FoodSnackChocolate" or "FoodSnackCnDs" or "FoodSnackPistachios"
                or "FoodSnackSemki" or "FoodSnackChips" or "FoodSnackBoritos" or "FoodSnackPopcorn")
            return MobVendKind.Snack;

        if (proto.TryGetComponent<DrinkComponent>(out _, _factory)
            && id is "DrinkWaterBottleFull" or "DrinkColaCan" or "DrinkGrapeCan" or "DrinkRootBeerCan"
                or "DrinkIcedTeaCan" or "DrinkSolDryCan" or "DrinkLemonLimeCan" or "DrinkLemonLimeCranberryCan"
                or "WGDrinkIrnBruCan" or "WGDrinkDandelionBurdockCan" or "DrinkHotCoffee" or "DrinkCafeLatte"
                or "DrinkTeacup" or "DrinkGreenTea" or "WGDrinkEarlGreyTea" or "DrinkHotCoco")
            return MobVendKind.Drink;

        return proto.TryGetComponent<HealingComponent>(out var healing, _factory) && _items.Treats(healing, mob)
            ? MobVendKind.Medicine
            : null;
    }
}
