#nullable enable
using Content.Client.Atmos.UI;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Atmos.Piping.Unary.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using ClientReceiver = Content.Client.Power.Components.ApcPowerReceiverComponent;
using ServerReceiver = Content.Server.Power.Components.ApcPowerReceiverComponent;

namespace Content.IntegrationTests.Tests._WG.Power;

/// <summary>A client knows how a machine's power switch stands before the machine has ever changed.</summary>
[TestFixture]
public sealed class WGReceiverClientStateTest : InteractionTest
{
    /// <summary>A new machine's switch reads the same on the client as on the server.</summary>
    [TestCase("GasThermoMachineFreezer", true, true)]
    [TestCase("GasThermoMachineHeater", true, true)]
    [TestCase("GasThermoMachineHellfireFreezer", true, true)]
    [TestCase("GasThermoMachineHellfireHeater", true, true)]
    [TestCase("GasThermoMachineFreezerEnabled", true, false)]
    [TestCase("SpaceHeater", true, true)]
    [TestCase("DisposalUnit", true, false)]
    [TestCase("PortableRecharger", false, false)]
    public async Task NewMachineMatchesServer(string prototype, bool needsPower, bool disabled)
    {
        await SpawnTarget(prototype);

        await Server.WaitAssertion(() =>
        {
            var server = SEntMan.GetComponent<ServerReceiver>(STarget!.Value);
            Assert.That((server.NeedsPower, server.PowerDisabled), Is.EqualTo((needsPower, disabled)), "server");
        });
        await Client.WaitAssertion(() =>
        {
            var client = CEntMan.GetComponent<ClientReceiver>(CTarget!.Value);
            Assert.That((client.NeedsPower, client.PowerDisabled), Is.EqualTo((needsPower, disabled)), "client");
        });
    }

    /// <summary>A new freezer's window says Off, and one press turns it on without the button flipping back on the way.</summary>
    [Test]
    public async Task FreezerWindowTurnsOnWithOnePress()
    {
        await SpawnTarget("GasThermoMachineFreezer");
        await Activate();
        Assert.That(IsUiOpen(ThermomachineUiKey.Key), Is.True);
        await RunTicks(5);

        var button = GetWindow<GasThermomachineWindow>().ToggleStatusButton;
        await Client.WaitAssertion(() =>
            Assert.That(button.Text, Is.EqualTo(Loc.GetString("comp-gas-thermomachine-ui-status-disabled"))));

        await ClickControl(button);
        for (var i = 0; i < 30; i++)
        {
            await Client.WaitAssertion(() =>
                Assert.That(CEntMan.GetComponent<ClientReceiver>(CTarget!.Value).PowerDisabled, Is.False, $"client, tick {i} after the press"));
            await RunTicks(1);
        }

        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<ServerReceiver>(STarget!.Value).PowerDisabled, Is.False, "server"));
        await Client.WaitAssertion(() =>
            Assert.That(button.Text, Is.EqualTo(Loc.GetString("comp-gas-thermomachine-ui-status-enabled"))));
    }
}
