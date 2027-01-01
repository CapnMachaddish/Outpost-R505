#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.Audio;
using Content.Client._WG.CodaSong;
using Content.Shared._WG.CodaSong;
using Content.Shared.Damage.Systems;
using Robust.Client.Audio;
using Robust.Client.ResourceManagement;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.CodaSong;

/// <summary>A piece only takes up memory for the voices being heard, and none once it is over.</summary>
[TestFixture]
[TestOf(typeof(WGCodaSongSystem))]
public sealed class CodaSongLoadingTest
{
    private const string Stems = "/Audio/_WG/CodaSong/";

    [Test]
    public async Task OnlyHeardStemsAreLoaded()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, DummyTicker = false });
        var client = pair.Client;
        var song = client.System<WGCodaSongSystem>();
        var preload = client.System<WGAudioPreloadSystem>();
        var cache = client.ResolveDependency<IResourceCache>();
        await pair.RunTicksSync(5);

        async Task<List<string>> Listen(float near, float turned, int expected, int frames = 400)
        {
            var playing = new List<string>();
            // Runs on past the count it is waiting for, so any stem too many has time to show up.
            var settled = 0;
            for (var i = 0; i < frames && settled < 30; i++)
            {
                await client.WaitPost(() =>
                {
                    var me = client.AttachedEntity!.Value;
                    if (near > 0f)
                    {
                        var listener = client.EntMan.EnsureComponent<WGSongListenerComponent>(me);
                        listener.Source = "fragment";
                        listener.Near = near;
                        listener.Turned = turned;
                    }
                    else
                    {
                        client.EntMan.RemoveComponent<WGSongListenerComponent>(me);
                    }

                    preload.FrameUpdate(0.05f);
                    song.FrameUpdate(0.05f);
                    playing = song.PlayingStems.Select(s => s.ToString()).ToList();
                });
                await client.WaitRunTicks(1);
                await Task.Delay(5);
                settled = playing.Count == expected ? settled + 1 : 0;
            }

            return playing;
        }

        Assert.That(client.AttachedEntity, Is.Not.Null, "The client needs a body to hear with.");
        // The map is empty, and the first damage turns a voice, which loads one stem more.
        await pair.Server.WaitPost(() => pair.Server.System<SharedGodmodeSystem>().EnableGodmode(pair.ToServerUid(client.AttachedEntity!.Value)));
        await pair.RunTicksSync(5);

        var far = await Listen(0.1f, 0f, 1);
        Assert.That(far, Has.Count.EqualTo(1), "Far off, only the soprano should be loaded.");
        Assert.That(far[0], Does.Contain("soprano"));

        Assert.That(await Listen(1f, 0f, 5), Has.Count.EqualTo(5), "Close by, all five clean voices should be loaded.");
        Assert.That(await Listen(1f, 0.5f, 10), Has.Count.EqualTo(10), "Half turned, both sides of every voice should be loaded.");

        // Unheard for a while, the rest are given back in the middle of the piece.
        for (var i = 0; i < 20; i++)
        {
            await Listen(0.1f, 0f, -1, 20);
        }

        Assert.That(await Listen(0.1f, 0f, 1), Has.Count.EqualTo(1), "Far off again, only the soprano should be kept.");
        Assert.That(await Listen(0f, 0f, 0), Is.Empty, "Once the listener leaves, every stem should be let go.");

        await client.WaitAssertion(() =>
        {
            Assert.That(cache.GetAllResources<AudioResource>().Any(r => r.Key.ToString().StartsWith(Stems)), Is.False,
                "Stems must stay out of the cache, which never frees anything.");
        });

        await pair.CleanReturnAsync();
    }
}
