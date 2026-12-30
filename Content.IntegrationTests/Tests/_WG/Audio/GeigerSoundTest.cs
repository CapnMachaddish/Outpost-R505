#nullable enable
using Content.Client._WG.Audio;
using Content.Client._WG.Options.UI.Tabs;
using Content.Client.Options.UI;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.EngineCompat;
using Content.IntegrationTests.Tests._WG.Options;
using Content.Server._NF.CryoSleep;
using Content.Server.Mind;
using Content.Server.Radiation.Systems;
using Content.Shared._WG.CCVar;
using Content.Shared.Ghost;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Radiation.Components;
using Robust.Shared.Audio.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Audio;

/// <summary>A Geiger counter clicks only for a player in the body that carries it (report 2780).</summary>
[TestFixture]
[TestOf(typeof(GeigerSystem))]
public sealed class GeigerSoundTest
{
    /// <summary>A player who goes into cryosleep next to a radiation source doesn't take the clicks along.</summary>
    [Test]
    public async Task CryosleepStopsTheClicks()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { DummyTicker = false, Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var player = pair.Player!;
        var (body, geiger) = await Irradiate(pair);

        await server.WaitAssertion(() =>
        {
            var cryo = entMan.System<CryoSleepSystem>();
            var pod = entMan.SpawnAttachedTo("MachineCryoSleepPod", entMan.GetComponent<TransformComponent>(body).Coordinates);
            Assert.That(cryo.InsertBody(body, entMan.GetComponent<CryoSleepComponent>(pod), false), Is.True);
            cryo.CryoStoreBody(body, pod);
        });
        await pair.RunSeconds(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<GhostComponent>(player.AttachedEntity), Is.True, "The player isn't a ghost.");
            Assert.That(entMan.GetComponent<MetaDataComponent>(geiger).EntityPaused, Is.True, "The body wasn't stored.");
        });
        await AssertClicks(pair, false, "The clicks followed the player out of cryosleep.");

        await pair.CleanReturnAsync();
    }

    /// <summary>The clicks stop when the player leaves the body, come back with them, and end with the counter.</summary>
    [Test]
    public async Task ClicksFollowThePlayer()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { DummyTicker = false, Connected = true, Dirty = true });
        var server = pair.Server;
        var player = pair.Player!;
        var (body, geiger) = await Irradiate(pair);

        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(player, null));
        await pair.RunTicksSync(10);
        await AssertClicks(pair, false, "The clicks went on after the player left the body.");

        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(player, body));
        await pair.RunTicksSync(10);
        await server.WaitAssertion(() =>
        {
            Assert.That(player.AttachedEntity, Is.EqualTo(body));
            Assert.That(server.EntMan.GetComponent<GeigerComponent>(geiger).User, Is.EqualTo(body), "The counter left the pocket.");
        });
        await AssertClicks(pair, true, "The clicks didn't come back with the player.");

        await server.WaitPost(() => server.EntMan.RemoveComponent<GeigerComponent>(geiger));
        await pair.RunTicksSync(10);
        await AssertClicks(pair, false, "The clicks outlived the counter.");

        await pair.CleanReturnAsync();
    }

    /// <summary>The player's own volume setting turns the clicks down, or off (suggestion 2777).</summary>
    [Test]
    public async Task VolumeSettingScalesTheClicks()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { DummyTicker = false, Connected = true, Dirty = true });
        var client = pair.Client;
        await Irradiate(pair);

        await client.WaitAssertion(() =>
        {
            var original = client.CfgMan.GetCVar(GeigerCVars.Volume);
            var menu = new OptionsMenu();
            try
            {
                foreach (var volume in new[] { 0.5f, 0f })
                {
                    client.CfgMan.SetCVar(GeigerCVars.Volume, volume);
                    var audio = Click(client.EntMan);
                    var full = SharedAudioSystem.VolumeToGain(audio.Params.Volume);
                    audio.Gain = full;
                    client.EntMan.System<WGGeigerVolumeSystem>().FrameUpdate(0f);
                    client.EntMan.System<WGGeigerVolumeSystem>().FrameUpdate(0f);
                    Assert.That(audio.Gain, Is.EqualTo(full * volume).Within(0.0001f), $"Setting {volume}");
                }

                var tab = OptionsTabTestHelper.Find<WGAudioTab>(menu);
                Assert.That(tab.FindControl<OptionSlider>("GeigerVolumeSlider").Title, Is.Not.Empty);
            }
            finally
            {
                client.CfgMan.SetCVar(GeigerCVars.Volume, original);
                menu.Teardown();
            }
        });

        await pair.CleanReturnAsync();
    }

    private static AudioComponent Click(IEntityManager entMan)
    {
        var query = entMan.AllEntityQueryEnumerator<AudioComponent>();
        while (query.MoveNext(out _, out var audio))
        {
            string file = audio.FileName;
            if (file.StartsWith("/Audio/Items/Geiger/"))
                return audio;
        }

        throw new AssertionException("No Geiger counter clicks.");
    }

    /// <summary>Puts the player in a body that has a clicking Geiger counter in a pocket.</summary>
    private static async Task<(EntityUid Body, EntityUid Geiger)> Irradiate(TestPair pair)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid body = default, geiger = default;

        await server.WaitAssertion(() =>
        {
            body = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            geiger = entMan.SpawnAttachedTo("GeigerCounter", map.GridCoords);
            var source = entMan.SpawnAttachedTo(null, map.GridCoords);
            entMan.AddComponent<RadiationSourceComponent>(source).Intensity = 20f;

            var minds = entMan.System<MindSystem>();
            var mind = minds.CreateMind(pair.Player!.UserId, "Geiger Holder");
            minds.TransferTo(mind, body);
            Assert.That(pair.Player.AttachedEntity, Is.EqualTo(body));

            Assert.That(entMan.System<InventorySystem>().TryEquip(body, geiger, "pocket1", force: true), Is.True);
            entMan.EventBus.RaiseLocalEvent(geiger, new ActivateInWorldEvent(body, geiger, true));
            Assert.That(entMan.GetComponent<GeigerComponent>(geiger).IsEnabled, Is.True);
        });
        await pair.RunSeconds(3);
        await AssertClicks(pair, true, "The counter is silent next to a radiation source.");
        return (body, geiger);
    }

    /// <summary>Checks that a Geiger loop exists, or doesn't, on the server and on the player's client.</summary>
    private static async Task AssertClicks(TestPair pair, bool expected, string message)
    {
        await pair.Server.WaitAssertion(() => Assert.That(Clicks(pair.Server.EntMan), Is.EqualTo(expected ? 1 : 0), message));
        await pair.Client.WaitAssertion(() => Assert.That(Clicks(pair.Client.EntMan), Is.EqualTo(expected ? 1 : 0), $"Client: {message}"));
    }

    private static int Clicks(IEntityManager entMan)
    {
        var count = 0;
        var query = entMan.AllEntityQueryEnumerator<AudioComponent>();
        while (query.MoveNext(out _, out var audio))
        {
            string file = audio.FileName;
            if (file.StartsWith("/Audio/Items/Geiger/"))
                count++;
        }

        return count;
    }
}
