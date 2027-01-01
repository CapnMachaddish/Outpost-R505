#nullable enable
using Content.Client.Power;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Power.EntitySystems;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using ClientReceiver = Content.Client.Power.Components.ApcPowerReceiverComponent;

namespace Content.IntegrationTests.Tests._WG.Resprites;

/// <summary>Freezers and heaters show their running sprite and light only while they run, from the moment they are built.</summary>
[TestFixture]
public sealed class ThermoMachineLightTest : InteractionTest
{
    /// <summary>Longer than the pause between two updates of the power network.</summary>
    private const float PowerUpdateSeconds = 1.5f;

    [TestCase("GasThermoMachineFreezer", "freezing")]
    [TestCase("GasThermoMachineHeater", "heating")]
    [TestCase("GasThermoMachineHellfireFreezer", "hellfreezing")]
    [TestCase("GasThermoMachineHellfireHeater", "hellheating")]
    [TestCase("GasThermoMachineFreezerEnabled", "freezing")]
    [TestCase("GasThermoMachineHeaterEnabled", "heating")]
    public async Task LooksOnOnlyWhilePowered(string prototype, string glowLayer)
    {
        await SpawnTarget(prototype);
        await RunSeconds(PowerUpdateSeconds);
        await AssertLooks(glowLayer, on: false);

        await SwitchPower(on: true);
        await AssertLooks(glowLayer, on: true);

        await SwitchPower(on: false);
        await AssertLooks(glowLayer, on: false);
    }

    /// <summary>Works the machine's switch, with no APC needed so that only the switch decides whether it runs.</summary>
    private async Task SwitchPower(bool on)
    {
        await Server.WaitPost(() =>
        {
            var receivers = SEntMan.System<PowerReceiverSystem>();
            receivers.SetNeedsPower(STarget!.Value, false);
            receivers.SetPowerDisabled(STarget.Value, !on);
        });
        await RunSeconds(PowerUpdateSeconds);
    }

    /// <summary>Checks the sprite and the light as the player's client has them.</summary>
    private async Task AssertLooks(string glowLayer, bool on)
    {
        await Client.WaitAssertion(() =>
        {
            var uid = CTarget!.Value;
            var sprites = CEntMan.System<SpriteSystem>();
            var sprite = CEntMan.GetComponent<SpriteComponent>(uid);
            var receiver = CEntMan.GetComponent<ClientReceiver>(uid);

            Assert.That(sprites.LayerMapTryGet((uid, sprite), PowerDeviceVisualLayers.Powered, out var powered, false), Is.True);
            Assert.That(sprites.LayerMapTryGet((uid, sprite), glowLayer, out var glow, false), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(receiver.Powered, Is.EqualTo(on), "powered");
                Assert.That(sprite[powered].Visible, Is.EqualTo(on), "running layer visible");
                Assert.That(sprite[glow].Visible, Is.EqualTo(on), "glow layer visible");
                Assert.That(CEntMan.GetComponent<PointLightComponent>(uid).Enabled, Is.EqualTo(on), "light enabled");
            });
        });
    }
}
