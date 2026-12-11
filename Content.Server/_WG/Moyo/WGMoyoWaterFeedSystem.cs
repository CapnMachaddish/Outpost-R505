using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.SuitTank;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Robust.Shared.Timing;

namespace Content.Server._WG.Moyo;

/// <summary>
/// Waters a Moyo from the water vapour tanks in the suit it wears (<see cref="WGMoyoWaterFeedComponent"/>).
/// </summary>
public sealed class WGMoyoWaterFeedSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private GasTankSystem _gasTank = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private ThirstSystem _thirst = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private WGSuitTankStorageSystem _suitTanks = default!;

    private const string SuitSlot = "outerClothing";
    private const string SuitStorageSlot = "suitstorage";

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGMoyoWaterFeedComponent>();
        while (query.MoveNext(out var uid, out var feed))
        {
            if (now < feed.NextFeed)
                continue;

            feed.NextFeed = now + feed.Interval;
            Feed((uid, feed));
        }
    }

    private void Feed(Entity<WGMoyoWaterFeedComponent> suit)
    {
        var wearer = Transform(suit).ParentUid;
        if (!_inventory.TryGetSlotEntity(wearer, SuitSlot, out var worn)
            || worn != suit.Owner
            || !HasComp<WGSealedMembraneComponent>(wearer)
            || !TryComp<ThirstComponent>(wearer, out var thirst)
            || _mobState.IsDead(wearer))
        {
            return;
        }

        var need = MathF.Min(thirst.ThirstThresholds[ThirstThreshold.Okay] - thirst.CurrentThirst,
            suit.Comp.ThirstPerSecond * (float) suit.Comp.Interval.TotalSeconds);
        if (need <= 0f)
            return;

        var wanted = need / suit.Comp.ThirstPerMole;
        var left = wanted;
        foreach (var tank in Tanks(suit, wearer))
        {
            var take = MathF.Min(tank.Comp.Air.GetMoles(Gas.WaterVapor), left);
            if (take <= 0f)
                continue;

            tank.Comp.Air.AdjustMoles(Gas.WaterVapor, -take);
            // The gas tank system only refreshes an open window for a connected or venting tank.
            if (_ui.IsUiOpen(tank.Owner, SharedGasTankUiKey.Key))
                _gasTank.UpdateUserInterface(tank);
            left -= take;
            if (left <= 0f)
                break;
        }

        var drawn = wanted - left;
        if (drawn > 0f)
            _thirst.ModifyThirst(wearer, thirst, drawn * suit.Comp.ThirstPerMole);
    }

    /// <summary>The tanks the suit holds in its tank storage, then the one in the wearer's suit storage slot.</summary>
    private IEnumerable<Entity<GasTankComponent>> Tanks(EntityUid suit, EntityUid wearer)
    {
        foreach (var tank in _suitTanks.GetTanks(suit))
            yield return tank;

        if (_inventory.TryGetSlotEntity(wearer, SuitStorageSlot, out var stored)
            && TryComp<GasTankComponent>(stored, out var gas))
        {
            yield return (stored.Value, gas);
        }
    }
}
