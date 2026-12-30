#nullable enable
using Content.Server.Disposal.Unit;
using Content.Shared.Disposal.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.TradeGoods;

/// <summary>Report 3125: a disposal unit took any number of full cargo crates.</summary>
[TestFixture]
public sealed class CrateDisposalTest
{
    [Test]
    public async Task DisposalUnitRefusesACargoCrate()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var disposal = entMan.System<DisposalUnitSystem>();
            var unit = entMan.SpawnAtPosition("DisposalUnit", map.GridCoords);
            var comp = entMan.GetComponent<DisposalUnitComponent>(unit);
            var wrench = entMan.SpawnAtPosition("Wrench", map.GridCoords);
            var crate = entMan.SpawnAtPosition("TradeGoodSupplies", map.GridCoords);

            Assert.That(disposal.CanInsert(unit, comp, wrench), Is.True, "Precondition: the unit takes ordinary items.");
            Assert.That(disposal.CanInsert(unit, comp, crate), Is.False, "The unit would take a cargo crate.");
        });

        await pair.CleanReturnAsync();
    }
}
