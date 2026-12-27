#nullable enable
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Content.Client._WG.Audio;
using Robust.Client.Audio;
using Robust.Client.ResourceManagement;
using Robust.Shared.ContentPack;
using Robust.Shared.Log;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Audio;

/// <summary>Long audio is decoded in the background, and a file that can't be never holds its music up.</summary>
[TestFixture]
[TestOf(typeof(WGAudioPreloadSystem))]
public sealed class AudioPreloadTest
{
    private static readonly ResPath Track = new("/Audio/_WG/Ambience/familiar_light.ogg");
    private static readonly ResPath Lent = new("/Audio/_WG/Ambience/such_is_time.ogg");
    private static readonly ResPath Missing = new("/Audio/_WG/Ambience/no_such_track.ogg");

    [Test]
    public async Task RequestedAudioBecomesReady()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var preload = client.System<WGAudioPreloadSystem>();
        var cache = client.ResolveDependency<IResourceCache>();

        async Task<bool> BecomesReady(ResPath path)
        {
            var ready = false;
            await client.WaitPost(() => preload.Request(path));
            for (var i = 0; i < 200 && !ready; i++)
            {
                await client.WaitPost(() =>
                {
                    preload.FrameUpdate(0.05f);
                    ready = preload.IsReady(path);
                });
                await Task.Delay(10);
            }

            return ready;
        }

        // The error it logs for the missing file is expected; one for the real track would still fail the test.
        var failureLevel = pair.ClientLogHandler.FailureLevel;
        pair.ClientLogHandler.FailureLevel = LogLevel.Fatal;
        var missingReady = await BecomesReady(Missing);
        pair.ClientLogHandler.FailureLevel = failureLevel;
        var trackReady = await BecomesReady(Track);

        await client.WaitAssertion(() =>
        {
            Assert.That(missingReady, Is.True, "A missing file held its music up.");
            Assert.That(trackReady, Is.True, "The requested track never became ready.");
            Assert.That(cache.GetAllResources<AudioResource>().Any(r => r.Key == Track), Is.True,
                "A decoded file should be in the cache, where playing it finds it.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Lent audio stays out of the cache, which never frees anything, and is let go when given back.</summary>
    [Test]
    public async Task LentAudioIsNotKept()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var preload = client.System<WGAudioPreloadSystem>();
        var cache = client.ResolveDependency<IResourceCache>();
        WGAudioLoad kept = default!;
        WGAudioLoad dropped = default!;

        await client.WaitPost(() =>
        {
            kept = preload.Load(Lent);
            dropped = preload.Load(Lent);
            // Given back before its turn: never decoded.
            preload.Release(dropped, null);
        });

        for (var i = 0; i < 200 && !(kept.Ready && dropped.Ready); i++)
        {
            await client.WaitPost(() => preload.FrameUpdate(0.05f));
            await Task.Delay(10);
        }

        // Given back halfway through: the decoder gives up, and that is no error.
        WGAudioLoad halfway = default!;
        await client.WaitPost(() =>
        {
            halfway = preload.Load(Lent);
            preload.FrameUpdate(0.05f);
            preload.Release(halfway, null);
        });
        for (var i = 0; i < 200 && !halfway.Ready; i++)
        {
            await client.WaitPost(() => preload.FrameUpdate(0.05f));
            await Task.Delay(10);
        }

        await client.WaitAssertion(() =>
        {
            Assert.That(halfway.Ready, Is.True);
            Assert.That(halfway.Audio, Is.Null);
            Assert.That(kept.Audio, Is.Not.Null, "The lent file was never decoded.");
            Assert.That(dropped.Audio, Is.Null, "A file given back while it waited was decoded anyway.");
            Assert.That(cache.GetAllResources<AudioResource>().Any(r => r.Key == Lent), Is.False,
                "Lent audio must not go into the cache.");
            preload.Release(kept, null);
            Assert.That(kept.Audio, Is.Null);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A reader at the end of the file is held until the main thread lets it finish, and is waited for.</summary>
    [Test]
    public async Task ReaderIsHeldAtTheEnd()
    {
        var stream = new WGGatedAudioStream(new byte[] { 1, 2, 3, 4 });
        var registered = false;
        var reader = Task.Run(() =>
        {
            var buffer = new byte[4];
            // Reads to the end, as a decoder does to learn a file's length, then goes back and reads it again.
            stream.ReadExactly(buffer);
            stream.Position = 0;
            stream.ReadExactly(buffer);
            registered = true;
            stream.Finished();
        });

        for (var i = 0; i < 500 && !reader.IsCompleted; i++)
        {
            Assert.That(registered, Is.False, "The reader finished while the main thread wasn't waiting for it.");
            stream.LetFinish();
            if (registered)
                break;
            await Task.Delay(1);
        }

        await reader.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.That(registered, Is.True);
    }

    /// <summary>The engine's own decoder, which the headless client doesn't run, is held at the end of a real decode.</summary>
    [Test]
    public async Task RealDecodeIsHeld()
    {
        var loader = typeof(Robust.Shared.Audio.AudioParams).Assembly.GetType("Robust.Shared.Audio.AudioLoading.AudioLoaderOgg")!;
        var decode = loader.GetMethod("LoadAudioData", BindingFlags.Static | BindingFlags.Public)!;
        await using var pair = await PoolManager.GetServerClient();
        var data = Array.Empty<byte>();
        await pair.Server.WaitPost(() =>
        {
            using var file = pair.Server.ResolveDependency<IResourceManager>().ContentFileRead(Track);
            data = file.CopyToArray();
        });
        await pair.CleanReturnAsync();

        var stream = new WGGatedAudioStream(data);
        var reader = Task.Run(() =>
        {
            try
            {
                decode.Invoke(null, new object[] { stream });
            }
            finally
            {
                stream.Finished();
            }
        });

        // Left alone, it must stop at the end rather than finish.
        await Task.Delay(3000);
        Assert.That(stream.Done, Is.False, "The decoder finished while the main thread wasn't waiting for it.");
        for (var i = 0; i < 500 && !stream.Done; i++)
        {
            stream.LetFinish();
            await Task.Delay(1);
        }

        await reader.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.That(stream.Unattended, Is.False);
    }

    /// <summary>Shutting down lets go of a reader that is being held.</summary>
    [Test]
    public async Task CancelReleasesTheReader()
    {
        var stream = new WGGatedAudioStream(new byte[] { 1, 2 });
        var reader = Task.Run(() =>
        {
            stream.ReadExactly(new byte[2]);
            stream.Position = 0;
            stream.ReadExactly(new byte[2]);
        });
        await Task.Delay(20);
        stream.Cancel();
        try
        {
            await reader.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Fail("A cancelled read should throw.");
        }
        catch (IOException)
        {
        }
    }
}
