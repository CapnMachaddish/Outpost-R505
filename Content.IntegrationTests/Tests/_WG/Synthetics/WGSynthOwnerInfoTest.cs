#nullable enable
using System.Linq;
using Content.IntegrationTests.Tests._WG.Genitals;
using Content.Server._HL.Silicons.Synths.Battery;
using Content.Server._WG.Synthetics;
using Content.Server.Power.EntitySystems;
using Content.Shared._HL.Silicons.Synths.Battery;
using Content.Shared.Examine;
using Content.Shared.Mind;
using Content.Shared.Power.Components;
using Robust.Shared.Audio.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._WG.Synthetics;

/// <summary>What a synthetic body tells its own player: its radio channels on examine, and its low battery warning.</summary>
[TestFixture]
public sealed class WGSynthOwnerInfoTest
{
    /// <summary>An IPC sees its own channels with its keys locked in; someone else doesn't.</summary>
    [Test]
    public async Task OwnChannelsShowOnExamine()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        EntityUid ipc = default;
        EntityUid other = default;
        await server.WaitPost(() =>
        {
            ipc = server.EntMan.SpawnAttachedTo("MobIPC", map.GridCoords);
            other = server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var examine = server.System<ExamineSystemShared>();
            var prefix = server.ResolveDependency<ILocalizationManager>().GetString("examine-encryption-channels-prefix");
            Assert.Multiple(() =>
            {
                Assert.That(examine.GetExamineText(ipc, ipc).ToString(), Does.Contain(prefix));
                Assert.That(examine.GetExamineText(ipc, other).ToString(), Does.Not.Contain(prefix));
            });
            server.EntMan.DeleteEntity(ipc);
            server.EntMan.DeleteEntity(other);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The low battery warning sounds for the synth alone, and not at all once muted on the chassis panel.</summary>
    [Test]
    [TestCase(false)]
    [TestCase(true)]
    public async Task LowBatterySoundReachesOnlyItsOwner(bool muted)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var server = pair.Server;
        var entMan = server.EntMan;

        EntityUid synth = default;
        await server.WaitPost(() =>
        {
            synth = entMan.SpawnAttachedTo("MobSynth", player.Map.GridCoords);
            server.System<SharedMindSystem>().TransferTo(player.Mind, synth);
        });
        // SynthBatteryPowerSystem seats the starting cell on its once-a-second update.
        await pair.RunTicksSync(90);

        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<SynthBatterySystem>().TryGetBattery(synth, out var cell));
            if (muted)
                Assert.That(server.System<WGChassisPanelSystem>().SetMuteBattery(synth, true, synth), Is.True);

            // One update's draw takes it past the 20% warning.
            entMan.GetComponent<SynthBatteryComponent>(synth).DrawRate = cell!.Value.Comp.MaxCharge * 0.02f;
            server.System<BatterySystem>().SetCharge(cell.Value.Owner, cell.Value.Comp.MaxCharge * 0.21f, cell.Value.Comp);
        });

        // The sound entity is short-lived, so look every tick.
        var heard = 0;
        var heardByOthers = false;
        for (var i = 0; i < 90 && heard == 0; i++)
        {
            await pair.RunTicksSync(1);
            await server.WaitPost(() =>
            {
                var query = entMan.EntityQueryEnumerator<AudioComponent, TransformComponent>();
                while (query.MoveNext(out _, out var audio, out var xform))
                {
                    var file = audio.FileName;
                    if (xform.ParentUid != synth || !file.EndsWith("twobeep.ogg"))
                        continue;

                    heard++;
                    heardByOthers |= audio.IncludedEntities == null || audio.IncludedEntities.Any(uid => uid != synth);
                }
            });
        }

        Assert.Multiple(() =>
        {
            Assert.That(heard > 0, Is.EqualTo(!muted));
            Assert.That(heardByOthers, Is.False, "someone else was sent the warning.");
        });

        await pair.CleanReturnAsync();
    }
}
