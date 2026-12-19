#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._Mono.Store.Components;
using Content.Server._WG.BulkCargo;
using Content.Server._WG.CodaSites;
using Content.Server._WG.Contracts;
using Content.Server._WG.TradeGoods.Systems;
using Content.Shared._Mono.Store;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.TradeGoods;
using Content.Shared.Cargo.Events;
using Content.Shared.FixedPoint;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Store.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Feedback;

/// <summary>
/// Contract and cargo reports from the 2026-12-05 feedback export. Planetside placement (#1582, #1749, #1613, #1734) and
/// offers kept with no free site (#1591, #1645) are checked on a real world in ContractPlanetTest, and MMC stocking
/// Hokkaido's silo (#1623) in ContractFlowTest.
/// </summary>
[TestFixture]
public sealed class WGFeedbackBatch1205ContractsTest
{
    private const string Currency = "FederationMilitaryCredit";

    /// <summary>#1696: practice, rubber and beanbag magazines and boxes don't count toward an ammunition drive.</summary>
    [Test]
    public async Task AmmoDrivesRefuseNonLethalRoundsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var storage = em.System<SharedEntityStorageSystem>();
            var crate = em.SpawnAttachedTo("CrateGenericSteel", map.GridCoords);
            foreach (var item in new[] { "Magazine9x19mmPistolFMJ", "Magazine9x19mmPistolPractice", "Magazine9x19mmPistolRubber", "AmmoBox12_gaugeBeanbag" })
            {
                Assert.That(storage.Insert(em.SpawnAttachedTo(item, map.GridCoords), crate), Is.True, $"{item} didn't fit the crate.");
            }

            var ammo = new WGContract { Prototype = "WGContractTSFFactionAmmo", Goods = { (0, 6) } };
            Assert.That(em.System<WGContractSystem>().Packed(ammo, crate).Single(), Is.EqualTo(1),
                "Only the FMJ magazine should count; practice, rubber and beanbag rounds did.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>#1617: one buyer takes only so many luxury crates from a station, and supply grows with players.</summary>
    [Test]
    public async Task LuxuryBuyerCapAndPopulationScaleTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        // A second player of their own, so the cap is shown to be kept per buyer and not shared.
        var other = await server.AddDummySession();
        EntityUid buyer = default, stranger = default;

        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var market = em.System<WGTradeMarketSystem>();
            var grid = map.Grid.Owner;
            var profile = market.Profile(grid);
            buyer = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, buyer);
            stranger = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(other, stranger);
            Assert.That(em.HasComponent<ActorComponent>(stranger), Is.True, "Precondition: the second buyer is a player.");
            var vendor = em.SpawnAttachedTo(null, map.GridCoords);

            Assert.Multiple(() =>
            {
                Assert.That(market.BuyerAllowance(buyer, grid, "TradeGoodLuxuries"), Is.EqualTo(profile.BuyerCap));
                market.RecordBuy(buyer, grid, "TradeGoodLuxuries", profile.BuyerCap);
                Assert.That(market.BuyerAllowance(buyer, grid, "TradeGoodLuxuries"), Is.Zero, "The cap didn't count the buyer's crates.");
                Assert.That(market.BuyerCapRefuses(vendor, buyer, "TradeGoodLuxuries"), Is.True, "A capped buyer was sold another luxury crate.");
                Assert.That(market.BuyerAllowance(buyer, grid, "TradeGoodSupplies"), Is.EqualTo(int.MaxValue), "An everyday good was capped.");
                Assert.That(market.BuyerAllowance(stranger, grid, "TradeGoodLuxuries"), Is.EqualTo(profile.BuyerCap),
                    "One buyer's crates counted against another.");
                Assert.That(market.BuyerCapRefuses(vendor, stranger, "TradeGoodLuxuries"), Is.False, "One buyer's cap held back another.");

                Assert.That(WGTradeEconomySystem.PopulationScale(profile, profile.PopulationBase), Is.EqualTo(1f));
                Assert.That(WGTradeEconomySystem.PopulationScale(profile, profile.PopulationBase + 10), Is.GreaterThan(1f),
                    "Supply didn't grow with the server's population.");
                Assert.That(WGTradeEconomySystem.PopulationScale(profile, 1000), Is.EqualTo(profile.PopulationMax));
            });
        });

        await server.WaitPost(() =>
        {
            server.PlayerMan.SetAttachedEntity(other, null);
            server.PlayerMan.SetAttachedEntity(pair.Player!, null);
            server.EntMan.DeleteEntity(buyer);
            server.EntMan.DeleteEntity(stranger);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>#1664: station zones stand near a trade vendor, and only the placer's crew or company may take them down.</summary>
    [Test]
    public async Task StationZonesNearVendorAndPlacersOwnTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        // A stranger who is a player of their own, so the refusal is about the record and not about being no player.
        var other = await server.AddDummySession();
        EntityUid placer = default, stranger = default;

        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var projectors = em.System<WGCargoZoneProjectorSystem>();
            var grid = map.Grid.Owner;
            // Floor under the corner: one spawned off the test map's single tile drops onto the map, off the station.
            var maps = em.System<SharedMapSystem>();
            for (var x = 0; x < 5; x++)
                maps.SetTile(grid, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);
            var near = new EntityCoordinates(grid, 3.5f, 0.5f);
            var far = new EntityCoordinates(grid, 30.5f, 0.5f);
            Assert.That(projectors.MayPlace(grid, far, 10f), Is.True, "A grid with no vendor turned a zone away.");

            var vendor = em.SpawnAttachedTo(null, map.GridCoords);
            em.AddComponent<WGTradeVendorComponent>(vendor);
            Assert.That(projectors.MayPlace(grid, near, 10f), Is.True, "A zone beside the vendor was refused.");
            Assert.That(projectors.MayPlace(grid, far, 10f), Is.False, "A station zone far from any vendor was placed.");

            placer = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, 0.5f, 0.5f));
            server.PlayerMan.SetAttachedEntity(pair.Player!, placer);
            stranger = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, 1.5f, 0.5f));
            server.PlayerMan.SetAttachedEntity(other, stranger);
            Assert.That(em.HasComponent<ActorComponent>(stranger), Is.True, "Precondition: the stranger is a player.");

            var corner = em.SpawnAttachedTo("WGCargoZoneCorner", near);
            Assert.That(em.GetComponent<TransformComponent>(corner).GridUid, Is.EqualTo(grid), "Precondition: the corner stands on the station.");
            em.GetComponent<WGCargoZoneCornerComponent>(corner).Placer = pair.Player!.UserId;
            Assert.That(projectors.MayRemove(corner, stranger), Is.False, "A stranger took down someone else's station zone.");
            Assert.That(projectors.MayRemove(corner, placer), Is.True, "The placer couldn't take down their own zone.");

            // A corner nobody is on record for stays anyone's to take down.
            em.GetComponent<WGCargoZoneCornerComponent>(corner).Placer = null;
            Assert.That(projectors.MayRemove(corner, stranger), Is.True, "A corner with no placer on record couldn't be removed.");
        });

        await server.WaitPost(() =>
        {
            server.PlayerMan.SetAttachedEntity(other, null);
            server.PlayerMan.SetAttachedEntity(pair.Player!, null);
            server.EntMan.DeleteEntity(placer);
            server.EntMan.DeleteEntity(stranger);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>#1770: goods sold inside something on the pallet send their currency as they do loose.</summary>
    [Test]
    public async Task ContainedGoodsSendCurrencyTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var pad = new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f);
            void Anchor(EntityUid uid)
            {
                var xform = em.GetComponent<TransformComponent>(uid);
                if (!xform.Anchored)
                    em.System<SharedTransformSystem>().AnchorEntity((uid, xform));
            }

            var pallet = em.SpawnAttachedTo("CargoPalletSell", pad);
            Anchor(pallet);
            var console = em.SpawnAttachedTo("ComputerPalletConsole", pad);
            // Anchored, so the pallet leaves it be.
            var uplink = em.SpawnAttachedTo("VendingMachineTSFMCUplink", pad);
            Anchor(uplink);
            FixedPoint2 Balance() => em.GetComponent<StoreComponent>(uplink).Balance.GetValueOrDefault(Currency);

            var crate = em.SpawnAttachedTo("CrateGenericSteel", pad);
            var good = em.SpawnAttachedTo("SheetSteel", pad);
            em.AddComponent<CurrencyInjectionOnSellComponent>(good).Injection = new CurrencyInjection
            {
                Company = "TSF",
                Amount = new Dictionary<string, FixedPoint2> { [Currency] = 10 },
            };
            Assert.That(em.System<SharedEntityStorageSystem>().Insert(good, crate), Is.True);

            var before = Balance();
            em.EventBus.RaiseLocalEvent(console, new CargoPalletSellMessage());
            Assert.That(em.EntityExists(crate), Is.False, "the crate was not sold.");
            Assert.That(Balance() - before, Is.EqualTo(FixedPoint2.New(10)), "a crated good sent no currency.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>#1628, #1755, #1665: Central's echo keeps no trade chute, trader or ghost role.</summary>
    [Test]
    public async Task EchoKeepsNoMarketOrGhostRolesTest()
    {
        // Dirty: NPCs are switched off for it.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        EntityUid chute = default, trader = default, punpun = default;

        await server.WaitPost(() =>
        {
            // Pun Pun wandering, or shoved by the solid trader spawned on the same spot, would walk off a one-tile grid
            // onto the map, where the echo's decay never looks.
            server.CfgMan.SetCVar(Content.Shared.CCVar.CCVars.NPCEnabled, false);
            var maps = em.System<SharedMapSystem>();
            var grid = map.Grid.Owner;
            for (var x = 0; x < 8; x++)
            for (var y = 0; y < 3; y++)
                maps.SetTile(grid, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);

            chute = em.SpawnAttachedTo("CargoChuteZvezda", new EntityCoordinates(grid, 1.5f, 1.5f));
            trader = em.SpawnAttachedTo("WGTraderFuelTechnician", new EntityCoordinates(grid, 3.5f, 1.5f));
            punpun = em.SpawnAttachedTo("MobMonkeyPunpun", new EntityCoordinates(grid, 6.5f, 1.5f));
            em.EnsureComponent<WGEchoStationComponent>(grid);
        });
        await pair.RunSeconds(2.5f);

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(Content.Shared.CCVar.CCVars.NPCEnabled, true);
            Assert.Multiple(() =>
            {
                Assert.That(em.EntityExists(chute), Is.False, "#1628/#1755: the echo kept its trade chute.");
                Assert.That(em.EntityExists(trader), Is.False, "#1628: the echo kept its trader.");
                Assert.That(em.EntityExists(punpun), Is.False, "#1665: the echo kept a ghost role.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Prototype fixes: #1650 and #1685.</summary>
    [Test]
    public async Task PrototypeFixesTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var proto = server.ProtoMan;
            Assert.Multiple(() =>
            {
                var claim = proto.Index<WGContractPrototype>("WGContractOutpostClaim");
                var contracts = server.System<WGContractSystem>();
                Assert.That(contracts.RankForTier(claim.Tier), Is.LessThanOrEqualTo(contracts.RankOf(0)),
                    "#1650: a new character can't take the Colonial Development Office's first contract.");
            });
        });

        // Clickable is a client-only component, so only the client's prototypes carry it.
        await pair.Client.WaitAssertion(() =>
            Assert.That(pair.Client.ProtoMan.Index<EntityPrototype>("WGCargoZoneCorner").Components.ContainsKey("Clickable"), Is.True,
                "#1685: a cargo zone corner can't be clicked to remove it."));

        await pair.CleanReturnAsync();
    }
}
