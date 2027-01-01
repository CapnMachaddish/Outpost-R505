#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.RaceIpc;
using Content.Server._WG.Synthetics;
using Content.Server.Chat.Systems;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.RaceIpc;
using Content.Shared.Chat;
using Content.Shared.Gravity;
using Content.Shared.Mind;
using Content.Shared.Players;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._WG.RaceIpc;

/// <summary>An IPC reads a gauge out loud, everyone near hears it marked as a machine's, and typed words can't pass for one.</summary>
[TestFixture]
[TestOf(typeof(WGMachineReadingSystem))]
public sealed class MachineReadingTest : WolfmedGameTest
{
    private const string Mark = "WGIpcReadingIcon";

    [Test]
    public async Task IsHeardAndCantBeTyped()
    {
        var map = await CreateTestMap();
        EntityUid ipc = default;

        await Server.WaitPost(() =>
        {
            ipc = SEntMan.SpawnAttachedTo("MobIPC", map.GridCoords);
            var listener = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(1f, 0f)));
            var minds = SEntMan.System<SharedMindSystem>();
            minds.WipeMind(ServerSession!.ContentData()?.Mind);
            minds.TransferTo(minds.CreateMind(ServerSession!.UserId).Owner, listener);
        });
        await Pair.RunTicksSync(10);

        var chat = Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
        var before = chat.History.Count;
        List<ChatMessage> Heard() => chat.History.Skip(before).Select(line => line.Msg).Where(msg => msg.Channel == ChatChannel.Local).ToList();

        await Server.WaitAssertion(() => Assert.That(Start(ipc, WGReadingGauge.Charge), Is.True));
        await RunSeconds(4);
        await Pair.RunTicksSync(10);

        var heard = Heard();
        Assert.That(heard, Has.Count.EqualTo(1), "nobody heard the reading.");
        Assert.That(heard[0].WrappedMessage, Does.Contain($"[icon src=\"{Mark}\""), "the reading isn't marked.");
        Assert.That(heard[0].Message, Does.Contain("100"));

        await Server.WaitAssertion(() =>
        {
            Assert.That(Start(ipc, WGReadingGauge.Air), Is.False, "two readings in a row.");
            SEntMan.System<ChatSystem>().TrySendInGameICMessage(ipc, $"[icon src=\"{Mark}\"] Air here: about 100 kPa",
                InGameICChatType.Speak, ChatTransmitRange.Normal);
        });
        await Pair.RunTicksSync(10);

        heard = Heard();
        Assert.That(heard, Has.Count.EqualTo(2));
        Assert.That(heard[1].WrappedMessage.Replace("\\[", string.Empty), Does.Not.Contain($"[icon src=\"{Mark}\""), "speech passed for a reading.");
    }

    [Test]
    public async Task ReadsWhatIsThere()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var ipc = SEntMan.SpawnAttachedTo("MobIPC", map.GridCoords);
            var readings = SEntMan.System<WGMachineReadingSystem>();
            var loc = Server.ResolveDependency<ILocalizationManager>();

            Assert.That(SEntMan.System<WGChassisPanelSystem>().TryGetCell(ipc, out var cell));
            SEntMan.System<BatterySystem>().SetCharge(cell!.Value.Owner, cell.Value.Comp.MaxCharge * 0.42f, cell.Value.Comp);
            Assert.Multiple(() =>
            {
                Assert.That(readings.Read(ipc, WGReadingGauge.Charge), Is.EqualTo(loc.GetString("wg-ipc-reading-charge", ("percent", 40f))));
                Assert.That(readings.Read(ipc, WGReadingGauge.Radiation), Is.EqualTo(loc.GetString("wg-ipc-reading-no-radiation")));
            });
        });

        var vacuum = await CreateVacuumTestMap();
        await Server.WaitAssertion(() =>
        {
            var ipc = SEntMan.SpawnAttachedTo("MobIPC", vacuum.GridCoords);
            Assert.That(SEntMan.System<WGMachineReadingSystem>().Read(ipc, WGReadingGauge.Air),
                Is.EqualTo(Server.ResolveDependency<ILocalizationManager>().GetString("wg-ipc-reading-no-air")));
        });
    }

    [Test]
    public async Task MovingBreaksItOff()
    {
        var map = await CreateTestMap();
        EntityUid ipc = default;

        await Server.WaitAssertion(() =>
        {
            // Without gravity it would drift, which isn't walking and breaks nothing off.
            var gravity = SEntMan.EnsureComponent<GravityComponent>(map.MapUid);
            gravity.Enabled = true;
            gravity.Inherent = true;
            ipc = SEntMan.SpawnAttachedTo("MobIPC", map.GridCoords);
            Assert.That(SEntMan.System<SharedGravitySystem>().IsWeightless(ipc), Is.False);
            Assert.That(Start(ipc, WGReadingGauge.Charge), Is.True);
        });
        await RunSeconds(1);
        await Server.WaitPost(() => SEntMan.System<SharedTransformSystem>().SetCoordinates(ipc, map.GridCoords.Offset(new Vector2(2f, 0f))));
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<WGMachineReadingComponent>(ipc).NextReading, Is.EqualTo(TimeSpan.Zero), "read out while walking.");
            Assert.That(Start(ipc, WGReadingGauge.Charge), Is.True, "a reading that never happened costs a wait.");
        });
    }

    private bool Start(EntityUid ipc, WGReadingGauge gauge)
    {
        return SEntMan.System<WGMachineReadingSystem>().TryStart((ipc, SEntMan.GetComponent<WGMachineReadingComponent>(ipc)), gauge);
    }
}
