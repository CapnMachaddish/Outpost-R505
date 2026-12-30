#nullable enable
using System.Linq;
using Content.Server._WG.TradeGoods.Components;
using Content.Server._WG.TradeGoods.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.TradeGoods;

/// <summary>A station's vendors stock different goods, so each good to buy in the Market app names who has it.</summary>
[TestFixture]
[TestOf(typeof(WGMarketCartridgeSystem))]
public sealed class MarketVendorNameTest
{
    private const string FusionFuel = "TradeGoodFusionFuel";
    private const string Luxuries = "TradeGoodLuxuries";

    [Test]
    public async Task EachGoodNamesTheVendorsThatHaveIt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var market = entMan.System<WGTradeMarketSystem>();
        var cartridge = entMan.System<WGMarketCartridgeSystem>();

        await server.WaitAssertion(() =>
        {
            var grid = map.Grid.Owner;
            entMan.System<MetaDataSystem>().SetEntityName(grid, "WG test port");
            entMan.EnsureComponent<WGTradeMarketMapComponent>(map.MapUid);
            var depot = entMan.SpawnAttachedTo("VendingMachineTraderDepot", map.GridCoords);
            var mall = entMan.SpawnAttachedTo("VendingMachineTraderTradeMall", map.GridCoords);
            foreach (var good in new[] { FusionFuel, Luxuries })
            {
                market.SetVendorStock(grid, good, market.Profile(grid).VendorStock);
            }

            var holder = entMan.SpawnAttachedTo(null, map.GridCoords);
            var station = cartridge.BuildState(entMan.SpawnAttachedTo(null, new EntityCoordinates(holder, 0f, 0f)))
                .Stations.Single(card => card.Name == TradeTestWorld.Name(entMan, grid));

            var fromDepot = TradeTestWorld.Name(entMan, depot);
            var fromMall = TradeTestWorld.Name(entMan, mall);
            Assert.That(station.Buys.Single(price => price.Good == market.GoodName(FusionFuel)).Vendors, Is.EqualTo(fromDepot));
            Assert.That(station.Buys.Single(price => price.Good == market.GoodName(Luxuries)).Vendors, Is.EqualTo($"{fromDepot}, {fromMall}"));
        });

        await pair.CleanReturnAsync();
    }
}
