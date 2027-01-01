#nullable enable
using System.Collections.Generic;
using System.Reflection;
using Content.Client._WG.Audio;
using Content.Client.Audio;
using Content.Client.Gameplay;
using Content.Shared._Crescent.SpaceBiomes;
using Robust.Client.State;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Audio;

/// <summary>The ambient playlist's bag of tracks, and a change of place waiting for its track to be decoded.</summary>
[TestFixture]
[TestOf(typeof(ContentAudioSystem))]
public sealed class AmbientPlaylistTest
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private const string Pool = "BiomeFarReachesI";

    private static object? Call(ContentAudioSystem music, string method, params object?[] args)
    {
        return typeof(ContentAudioSystem).GetMethod(method, Private)!.Invoke(music, args);
    }

    /// <summary>A returned track is drawn again next, and every track still plays once before any repeats.</summary>
    [Test]
    public async Task ReturnedTrackIsDrawnAgain()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitAssertion(() =>
        {
            var music = client.System<ContentAudioSystem>();
            var pool = client.ResolveDependency<IPrototypeManager>().Index<SoundCollectionPrototype>(Pool);
            typeof(ContentAudioSystem).GetField("_wgAmbientBags", Private)!.SetValue(music, new Dictionary<string, List<string>>());

            var drawn = new List<string>();
            for (var i = 0; i < pool.PickFiles.Count; i++)
            {
                var path = (string) Call(music, "WgPickAmbientPath", pool)!;
                Call(music, "WgReturnAmbientPath", path);
                Assert.That(Call(music, "WgNextAmbientPath", pool), Is.EqualTo(path), "A returned track should be next again.");
                Assert.That(Call(music, "WgPickAmbientPath", pool), Is.EqualTo(path));
                drawn.Add(path);
            }

            Assert.That(drawn, Is.Unique, "A track repeated before every other had played.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A change of place holds until its track is decoded, and then goes ahead.</summary>
    [Test]
    public async Task ChangeWaitsForItsTrack()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, DummyTicker = false });
        var client = pair.Client;
        await pair.RunTicksSync(5);
        var music = client.System<ContentAudioSystem>();
        var preload = client.System<WGAudioPreloadSystem>();
        var pending = typeof(ContentAudioSystem).GetField("_wgSwitchPending", Private)!;
        var pendingGrid = typeof(ContentAudioSystem).GetField("_wgPendingGrid", Private)!;
        var pendingBiome = typeof(ContentAudioSystem).GetField("_wgPendingBiome", Private)!;
        var requested = (Dictionary<ResPath, WGAudioLoad>) typeof(WGAudioPreloadSystem).GetField("_requested", Private)!.GetValue(preload)!;
        var queue = (Queue<WGAudioLoad>) typeof(WGAudioPreloadSystem).GetField("_queue", Private)!.GetValue(preload)!;
        var wait = false;

        await client.WaitAssertion(() =>
        {
            Assert.That(client.ResolveDependency<IStateManager>().CurrentState, Is.InstanceOf<GameplayState>());
            // A pooled client keeps every track it has decoded, and other tests decode all of this pool's. A track
            // already in the cache is ready the moment it is asked for, so this one is asked for afresh: the request
            // below is finished by the next frame update, by decoding it or by finding it in the cache.
            var pool = client.ResolveDependency<IPrototypeManager>().Index<SoundCollectionPrototype>(Pool);
            var next = new ResPath((string) Call(music, "WgNextAmbientPath", pool)!);
            var load = new WGAudioLoad(next);
            requested[next] = load;
            queue.Enqueue(load);

            Call(music, "WgQueueBiomeChange", new ProtoId<SpaceBiomePrototype>(Pool));
            Assert.That(Call(music, "WgPreloadFor", pendingGrid.GetValue(music), pendingBiome.GetValue(music)), Is.EqualTo(next),
                "The change waits on another track or on none: the player is on a planet, or on a grid with music of its own.");
            wait = !(bool) Call(music, "WgPreloadPending")!;
            Call(music, "WgUpdateAmbientPlaylist", 3.1f);
            Assert.That(wait, Is.True, "The track can't be ready the moment it is asked for.");
            Assert.That(pending.GetValue(music), Is.True, "The change went ahead before its track was decoded.");
        });

        var applied = false;
        for (var i = 0; i < 200 && !applied; i++)
        {
            await client.WaitPost(() =>
            {
                preload.FrameUpdate(0.01f);
                Call(music, "WgUpdateAmbientPlaylist", 0.001f);
                applied = !(bool) pending.GetValue(music)!;
            });
            await Task.Delay(10);
        }

        Assert.That(applied, Is.True, "The change never went ahead, though its track was decoded.");
        await client.WaitPost(() => music.DisableAmbientMusic());
        await pair.CleanReturnAsync();
    }
}
