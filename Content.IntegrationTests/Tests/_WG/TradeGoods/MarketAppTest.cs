#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.TradeGoods;
using Content.Shared._WG.TradeGoods;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.TradeGoods;

/// <summary>The Market PDA app builds every tab on the client from a server state, with live strings.</summary>
[TestFixture]
[TestOf(typeof(MarketUiFragment))]
public sealed class MarketAppTest
{
    [Test]
    public async Task MarketAppShowsPricesAlertsAndHold()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var station = new WGMarketStation { Name = "Halcyon", Faction = "Trans-Solarian Federation" };
            station.Prices.Add(new WGMarketPrice("medical supplies", 9500, 1.9f, "blockade", 1f, true));
            station.Prices.Add(new WGMarketPrice("metals", 2000, 0.5f, "glutted", 5f, false));
            station.Buys.Add(new WGMarketPrice("fabric", 1130, 1.13f, "scarce", 1f, false, 44, 0.37f, Vendors: "Cargo Depot Trade Goods Vendor"));
            var rival = new WGMarketStation { Name = "Camelot", Faction = "USSP" };
            rival.Prices.Add(new WGMarketPrice("medical supplies", 6000, 1f, "steady", 1f, false));
            var state = new WGMarketUiState();
            state.Stations.Add(station);
            state.Stations.Add(rival);
            var fence = new WGMarketStation { Name = "WG test fence", Underground = true, Faction = "The Underground" };
            fence.Prices.Add(new WGMarketPrice("medical supplies", 12000, 1f, "steady", 1f, false));
            state.Stations.Add(fence);
            state.Alerts.Add(new WGMarketAlert("Freighter Plutomkii inbound to Halcyon with medical supplies", null, false, WGMarketAlertKind.Traffic));
            state.Alerts.Add(new WGMarketAlert("RUSH Halcyon", System.TimeSpan.FromHours(1), true));
            state.Materials.Add(new WGMarketMaterial("steel", 6.5, "Halcyon", 9.25, "Camelot", 1200));
            state.Materials.Add(new WGMarketMaterial("gold bar", 22, "Camelot", 0, string.Empty, 0));
            state.Sector.Add(new WGMarketSectorGood("medical supplies", 310, 40, 23, 19, new List<string> { "Halcyon" }));

            var fragment = new MarketUiFragment(EntityUid.Invalid);
            fragment.UpdatePublicState(state);
            var texts = Texts(fragment).ToList();

            Assert.That(texts, Has.Some.Contains("Halcyon"));
            Assert.That(texts, Has.Some.EqualTo("9500"));
            Assert.That(texts, Has.Some.Contains("9500/t"), "Prices should show the per-tonne figure.");
            Assert.That(texts, Has.Some.EqualTo("★"), "The best price for a good in the sector should be starred.");
            Assert.That(texts, Has.Some.Contains("best for 1"));
            Assert.That(texts, Has.Some.EqualTo("UNDERGROUND UPLINK"), "Hidden markets should get their own tab.");
            Assert.That(texts, Has.Some.EqualTo("TRANS-SOLARIAN FEDERATION"), "Stations should be grouped under their faction.");
            Assert.That(texts, Has.Some.EqualTo("USSP"));
            Assert.That(texts, Has.Some.EqualTo("THE UNDERGROUND"));
            Assert.That(texts, Has.Some.EqualTo("WG test fence"));
            Assert.That(texts.Count(text => text == "★"), Is.EqualTo(1), "Stars rank each section on its own.");
            Assert.That(texts, Has.Some.StartsWith("2 markets open"), "The open-market count should leave hidden markets out.");
            Assert.That(texts, Has.Some.Contains("Plutomkii"));
            Assert.That(texts, Has.Some.EqualTo("TRAFFIC"), "Alerts should be tagged by kind.");
            Assert.That(texts, Has.Some.Contains("RUSH Halcyon"));
            Assert.That(texts, Has.Some.EndsWith("min left"), "A timed alert should show its countdown.");
            Assert.That(texts.Any(text => text.Contains("Hold") || text.Contains("aboard")), Is.False, "The app shows no ship information.");
            Assert.That(texts, Has.Some.EqualTo("SELL HERE"), "A card with both lists should label them.");
            Assert.That(texts, Has.Some.EqualTo("BUY HERE"), "Vendor prices should show on the station's card.");
            Assert.That(texts, Has.Some.EqualTo("1130"));
            Assert.That(texts, Has.Some.EqualTo("scarce"));
            Assert.That(texts, Has.Some.Contains("Mined some? Halcyon pays most: 6.5 each"));
            Assert.That(texts, Has.Some.Contains("Need some? Camelot is cheapest: 9.25 each, 1200 in stock"));
            Assert.That(texts, Has.Some.Contains("No station has this to sell"));
            Assert.That(texts, Has.Some.EqualTo("44 left"), "A vendor row should show its stock.");
            Assert.That(texts.Count(text => text.StartsWith("Sold at ")), Is.EqualTo(1), "Only a row to buy names a vendor.");
            Assert.That(texts, Has.Some.Contains("Cargo Depot Trade Goods Vendor"), "The row should name its vendor.");
            var sold = Labels(fragment).Single(label => label.Text?.StartsWith("Sold at ") == true);
            Assert.That(sold.ToolTip, Is.EqualTo(sold.Text), "Hovering the vendor line should show all of it.");
            Assert.That(sold.MouseFilter, Is.EqualTo(Control.MouseFilterMode.Pass), "The vendor line should take the mouse.");
            Assert.That(texts, Has.Some.Contains("310 crates in the sector, 40 waiting on freight"));
            Assert.That(texts, Has.Some.Contains("23 made and 19 used an hour"));
            Assert.That(texts, Has.Some.Contains("Short at Halcyon"));
            Assert.That(texts.Any(text => text.Contains('{') || text.Contains("wg-market")), Is.False, "Every string should resolve.");

            // An empty state says so on every tab.
            fragment.UpdatePublicState(new WGMarketUiState());
            texts = Texts(fragment).ToList();
            Assert.That(texts, Has.Some.Contains("No stations"));
            Assert.That(texts, Has.Some.Contains("Nothing happening"));
            Assert.That(texts, Has.Some.Contains("No station is reporting"));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PrivatePricesExpireWhenThePdaChangesHands()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        EntityUid loader = default, first = default, second = default;
        NetEntity net = default;
        await server.WaitPost(() =>
        {
            first = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            second = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, first);
            loader = em.SpawnAttachedTo("PassengerPDA", new EntityCoordinates(first, 0, 0));
            net = em.GetNetEntity(loader);
        });
        await pair.RunTicksSync(10);

        var prices = new WGMarketUiState();
        prices.Stations.Add(new WGMarketStation { Name = "Private fence", Underground = true });
        prices.Stations[0].Prices.Add(new WGMarketPrice("fabric", 2000, 1f, "steady", 1f, false));
        async Task SendPrices()
        {
            await server.WaitPost(() => em.EntityNetManager!.SendSystemNetworkMessage(
                new WGMarketPrivateStateEvent(net, prices), pair.Player!.Channel));
            await pair.RunTicksSync(4);
        }

        await SendPrices();
        var open = new WGMarketUiState { Private = true };
        open.Stations.Add(new WGMarketStation { Name = "Public port" });
        open.Stations[0].Prices.Add(new WGMarketPrice("fabric", 1000, 1f, "steady", 1f, false));
        MarketUiFragment fragment = default!;
        await client.WaitAssertion(() =>
        {
            var pda = client.EntMan.GetEntity(net);
            Assert.That(client.System<WGMarketSystem>().Private(pda), Is.Not.Null);
            fragment = new MarketUiFragment(pda);
            fragment.UpdatePublicState(open);
            Assert.That(Texts(fragment), Has.Some.Contains("Private fence"));
        });

        var ui = client.ResolveDependency<IUserInterfaceManager>();
        await client.WaitPost(() => ui.StateRoot.AddChild(fragment));
        try
        {
            await server.WaitPost(() => em.System<SharedTransformSystem>().SetCoordinates(loader, new EntityCoordinates(second, 0, 0)));
            await pair.RunTicksSync(10);
            await client.WaitAssertion(() =>
            {
                // Tick simulation does not pump the UI. Let the open window notice the handoff itself.
                ui.GetType().GetMethod("FrameUpdate")!.Invoke(ui, new object[] { new FrameEventArgs(0) });
                Assert.That(Texts(fragment), Has.Some.Contains("Public port"));
                Assert.That(Texts(fragment), Has.None.Contains("Private fence"));
            });

            await SendPrices(); // A late packet for the previous holder must not refill the cache.
            await client.WaitAssertion(() =>
            {
                var pda = client.EntMan.GetEntity(net);
                Assert.That(client.System<WGMarketSystem>().Private(pda), Is.Null);
                var reopened = new MarketUiFragment(pda);
                reopened.UpdatePublicState(open);
                Assert.That(Texts(reopened), Has.Some.Contains("Public port"));
                Assert.That(Texts(reopened), Has.None.Contains("Private fence"));
            });
        }
        finally
        {
            await client.WaitPost(() => fragment.Orphan());
        }

        await server.WaitPost(() => em.System<SharedTransformSystem>().SetCoordinates(loader, new EntityCoordinates(first, 0, 0)));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
            Assert.That(client.System<WGMarketSystem>().Private(client.EntMan.GetEntity(net)), Is.Null));
        await pair.CleanReturnAsync();
    }

    private static IEnumerable<Label> Labels(Control control)
    {
        if (control is Label label)
            yield return label;

        foreach (var child in control.Children)
        {
            foreach (var nested in Labels(child))
            {
                yield return nested;
            }
        }
    }

    /// <summary>Every label's and rich-text label's text under a control.</summary>
    private static IEnumerable<string> Texts(Control control)
    {
        if (control is Label { Text: { } text })
            yield return text;

        if (control is RichTextLabel rich && rich.GetMessage() is { } message)
            yield return message;

        foreach (var child in control.Children)
        {
            foreach (var nested in Texts(child))
            {
                yield return nested;
            }
        }
    }
}
