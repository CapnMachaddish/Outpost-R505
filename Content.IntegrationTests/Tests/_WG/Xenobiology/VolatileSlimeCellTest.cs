#nullable enable
using Content.Server.Power.EntitySystems;
using Content.Shared.Power.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Xenobiology;

/// <summary>Report 2946: the volatile slime cell says it slowly refills itself, so a drained one has to.</summary>
[TestFixture]
public sealed class VolatileSlimeCellTest
{
    private const string Cell = "XenobioVolatileOrgan";

    [Test]
    public async Task DrainedCellRefills()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        BatteryComponent battery = default!;

        await server.WaitAssertion(() =>
        {
            var cell = server.EntMan.SpawnAttachedTo(Cell, map.GridCoords);
            battery = server.EntMan.GetComponent<BatteryComponent>(cell);
            server.System<BatterySystem>().SetCharge(cell, 0f, battery);
            Assert.That(battery.CurrentCharge, Is.Zero, "Precondition: the cell is empty.");
        });

        await pair.RunSeconds(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(battery.CurrentCharge, Is.GreaterThan(0f), "the drained cell stayed empty");
            Assert.That(battery.CurrentCharge, Is.LessThan(battery.MaxCharge), "the cell filled at once");
        });

        await pair.CleanReturnAsync();
    }
}
