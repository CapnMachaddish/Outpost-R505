using Content.Server.Power.EntitySystems;
using Content.Shared._WG.MeleeCombat;
using Content.Shared.Power.Components;
using Content.Shared.PowerCell.Components;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.MeleeCombat;

/// <summary>A cyborg pays for its melee swings from its power cell, as a fighter pays stamina.</summary>
[TestFixture]
public sealed class WGMeleeCellTest
{
    private const string Borg = "BorgChassisGeneric";
    private const string Cell = "PowerCellMedium";
    private const string Weapon = "Machete";

    [Test]
    public async Task BorgSwingsCostCharge()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var combat = entMan.System<WGMeleeCombatSystem>();
            var borg = entMan.SpawnAttachedTo(Borg, map.GridCoords);
            var cell = entMan.SpawnAttachedTo(Cell, map.GridCoords);
            var weapon = entMan.SpawnAttachedTo(Weapon, map.GridCoords);

            Assert.That(entMan.HasComponent<WGMeleeCellPoweredComponent>(borg), $"{Borg} doesn't pay swings from its cell.");
            var slot = entMan.GetComponent<PowerCellSlotComponent>(borg).CellSlotId;
            // Forced, as a closed panel locks the slot.
            var containers = entMan.System<SharedContainerSystem>();
            Assert.That(containers.Insert(cell, containers.GetContainer(borg, slot), force: true), "The cell didn't go in.");

            // A miss into the air: no target, so not a wall or rock, which would be free.
            var swing = new LightAttackEvent(null, entMan.GetNetEntity(weapon),
                entMan.GetNetCoordinates(entMan.GetComponent<TransformComponent>(borg).Coordinates));

            var powered = entMan.GetComponent<WGMeleeCellPoweredComponent>(borg);
            var expected = combat.CellSwingCost((borg, powered), weapon, swing, 1) * powered.ChargePerStamina;
            Assert.That(expected, Is.GreaterThan(0f), "A light swing costs the borg nothing.");

            var battery = entMan.GetComponent<BatteryComponent>(cell);
            var before = battery.CurrentCharge;
            Assert.That(combat.CanSwing(borg, weapon, swing, true), "A charged borg can't swing.");
            combat.OnSwing(borg, weapon, swing, 1);
            Assert.That(before - battery.CurrentCharge, Is.EqualTo(expected).Within(0.01f),
                "The swing didn't take its cost out of the cell.");

            var chained = combat.CellSwingCost((borg, powered), weapon, swing, 1) * powered.ChargePerStamina;
            Assert.That(chained, Is.GreaterThanOrEqualTo(expected), "A chained swing costs less than the first.");

            entMan.System<BatterySystem>().SetCharge(cell, 0f, battery);
            Assert.That(combat.CanSwing(borg, weapon, swing, true), Is.False, "A borg with a flat cell still swings.");
        });

        await pair.CleanReturnAsync();
    }
}
