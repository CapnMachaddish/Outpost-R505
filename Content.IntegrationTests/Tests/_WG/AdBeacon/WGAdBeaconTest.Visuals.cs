#nullable enable
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.AdBeacon;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.AdBeacon;

/// <summary>What the beacon's screen shows as it runs.</summary>
public sealed partial class WGAdBeaconTest
{
    [Test]
    public async Task TheScreenShowsAnAdvertGoingOutThenTheSwitchAndThePower()
    {
        await SetupPilotedShip(Near);
        for (var i = 0; i < 300 && _ships.Delivered.Count == 0; i++)
            await RunTicksSync(1);

        await AssertPlays(1, "Precondition: the advert played.");
        await AssertScreen(WGAdBeaconScreen.Sending);

        await RunSeconds(OneCheck);
        await AssertScreen(WGAdBeaconScreen.On);

        await Server.WaitPost(() => Ads.TrySetEnabled((_beacon, SEntMan.GetComponent<WGAdBeaconComponent>(_beacon)), false));
        await AssertScreen(WGAdBeaconScreen.Off);

        await Server.WaitPost(() => SEntMan.System<PowerReceiverSystem>().SetNeedsPower(_beacon, true));
        await RunSeconds(OneCheck);
        await AssertScreen(WGAdBeaconScreen.NoPower);
    }

    [Test]
    public async Task TheScreenShowsABeaconShortOfCash()
    {
        await SetupPilotedShip(Near, Price - 1);
        await RunSeconds(OneCheck);
        await AssertScreen(WGAdBeaconScreen.OutOfFunds);
    }

    private async Task AssertScreen(WGAdBeaconScreen expected)
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<SharedAppearanceSystem>()
                .TryGetData(_beacon, WGAdBeaconVisuals.Screen, out WGAdBeaconScreen screen));
            Assert.That(screen, Is.EqualTo(expected));
        });
    }
}
