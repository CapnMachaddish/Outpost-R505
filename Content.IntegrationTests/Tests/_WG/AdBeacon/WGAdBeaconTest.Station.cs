#nullable enable
using System.Linq;
using System.Numerics;
using Content.Server._WG.AdBeacon;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.AdBeacon;
using Content.Shared.Station.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.AdBeacon;

/// <summary>Adverts from shops on a station.</summary>
public sealed partial class WGAdBeaconTest
{
    [Test]
    public async Task ABoughtShipAdvertisesAsAShip([Values] bool boughtShip)
    {
        await SetupAdvertiser(Cash);
        await Server.WaitAssertion(() =>
        {
            MakeStation();
            if (boughtShip)
                SEntMan.AddComponent<ShuttleDeedComponent>(_ship);

            // A bought ship is a station too, but its deed makes it a ship.
            Assert.That(Ads.GetAdvertiser(_ship, _beacon), Is.EqualTo(boughtShip ? _ship : _beacon));
        });
    }

    [Test]
    public async Task ShopsOnAStationAdvertiseSeparately()
    {
        await SetupPilotedShip(Near);
        await Server.WaitPost(MakeStation);
        await RunSeconds(OneCheck);
        await AssertPlays(1, "the first shop's advert did not play.");

        await Server.WaitPost(() => SpawnBeacon(_ship));
        await RunSeconds(OneCheck);
        await AssertPlays(2, "the second shop's advert waited for the first shop's cooldown.");
        Assert.That(_ships.Delivered.Select(play => play.Advert.Beacon).Distinct().Count(), Is.EqualTo(2),
            "a shop's advert played twice to a ship that stayed.");
        await AssertCash(Cash - Price);
    }

    [Test]
    public async Task ShopsOnAStationKeepTheirOwnBroadcasts()
    {
        await SetupPilotedShip(Near);
        await Server.WaitAssertion(() =>
        {
            MakeStation();
            Assert.That(Ads.TrySetEnabled((_beacon, SEntMan.GetComponent<WGAdBeaconComponent>(_beacon)), false));
            var rival = SpawnBeacon(_ship);
            var channel = SEntMan.System<WGHelmBroadcastSystem>();
            channel.Deliver(new WGAdvert(_ship, _beacon, "First", true), _target);
            channel.Deliver(new WGAdvert(_ship, rival, "Rival", true), _target);
            channel.Deliver(new WGAdvert(_ship, _beacon, "Second", true), _target);

            Assert.That(Broadcasts().Select(b => b.Text), Is.EqualTo(new[] { "Rival", "Second" }));
        });
    }

    [Test]
    public async Task AStationsAdvertGivesTheBeaconsPosition()
    {
        await SetupPilotedShip(Near);
        await Server.WaitAssertion(() =>
        {
            MakeStation();
            SEntMan.System<WGHelmBroadcastSystem>().Deliver(new WGAdvert(_ship, _beacon, Text, true), _target);
            Assert.That(Broadcasts().Single().Ship!.Value.Position,
                Is.EqualTo(SEntMan.System<SharedTransformSystem>().GetWorldPosition(_beacon)));
        });
    }

    private void MakeStation()
    {
        SEntMan.AddComponent<StationMemberComponent>(_ship).Station = SEntMan.Spawn();
    }
}
