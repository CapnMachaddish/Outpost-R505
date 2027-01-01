#nullable enable
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Contracts;
using Content.Server._WG.Contracts;
using Content.Server.Cargo.Systems;
using Content.Shared.Cargo.BUI;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Events;
using Content.Shared.Cargo;
using Content.Shared.Mind;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.CargoSales;

/// <summary>The sale console pays the seller what it showed them, whatever their standing with the station.</summary>
[TestFixture]
[TestOf(typeof(CargoSystem))]
public sealed class PalletQuoteTest
{
    private const string Contractor = "WGContractorSevastopol";

    [Test]
    [TestCase(-3000)]
    [TestCase(0)]
    [TestCase(4000)]
    public async Task QuoteEqualsPayout(int standing)
    {
        // Dirty: the test builds a station the next test should not inherit.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var station = ContractFlowTest.Station(server, map, new Vector2(4000f, 0f), "Sevastopol");
            var grid = ContractFlowTest.Largest(server, station);
            var pad = new EntityCoordinates(grid, 2.5f, 2.5f);
            var pallet = entMan.SpawnAttachedTo("CargoPalletSell", pad);
            var xform = entMan.GetComponent<TransformComponent>(pallet);
            if (!xform.Anchored)
                entMan.System<SharedTransformSystem>().AnchorEntity((pallet, xform));

            var console = entMan.SpawnAttachedTo("ComputerPalletConsole", new EntityCoordinates(grid, 4.5f, 2.5f));
            var seller = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, 4.5f, 4.5f));
            var minds = entMan.System<SharedMindSystem>();
            minds.TransferTo(minds.CreateMind(pair.Player!.UserId, "Test Seller").Owner, seller);

            var contracts = entMan.System<WGContractSystem>();
            contracts.GrantStanding(contracts.HolderOf(seller)!.Value, Contractor, standing);

            entMan.SpawnAttachedTo("SheetSteel", pad);
            entMan.EventBus.RaiseLocalEvent(console, new CargoPalletAppraiseMessage { Actor = seller });
            Assert.That(entMan.System<SharedUserInterfaceSystem>().TryGetUiState<CargoPalletConsoleInterfaceState>(console,
                CargoPalletConsoleUiKey.Sale, out var state), Is.True);
            Assert.That(state!.Appraisal, Is.GreaterThan(0));
            Assert.That(state.WgCompanyCut, Is.Zero, "The seller is in no company.");

            entMan.EventBus.RaiseLocalEvent(console, new CargoPalletSellMessage { Actor = seller });
            Assert.That(Cash(entMan, grid), Is.EqualTo(state.Appraisal), "The console paid something other than it showed.");
        });

        await pair.CleanReturnAsync();
    }

    private static int Cash(IEntityManager entMan, EntityUid grid)
    {
        var total = 0;
        var query = entMan.EntityQueryEnumerator<CashComponent, StackComponent, TransformComponent>();
        while (query.MoveNext(out _, out var stack, out var xform))
        {
            if (xform.GridUid == grid)
                total += stack.Count;
        }

        return total;
    }
}
