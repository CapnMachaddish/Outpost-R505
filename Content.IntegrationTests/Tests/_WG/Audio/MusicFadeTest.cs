#nullable enable
using System.Reflection;
using Content.Client.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Audio;

/// <summary>Starting a music track while the last one is already fading out replaces it.</summary>
[TestFixture]
[TestOf(typeof(ContentAudioSystem))]
public sealed class MusicFadeTest
{
    private const string Track = "/Audio/Ambience/ambigen9.ogg";

    /// <summary>A track change during a fade-out (combat music, the Coda's song) starts the new track and doesn't throw.</summary>
    [Test]
    public async Task TrackChangeDuringFadeOutStartsNewTrack()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var music = client.System<ContentAudioSystem>();
        var play = typeof(ContentAudioSystem).GetMethod("PlayMusicTrack", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var stream = typeof(ContentAudioSystem).GetField("_ambientMusicStream", BindingFlags.Instance | BindingFlags.NonPublic)!;
        EntityUid? first = null;

        await client.WaitPost(() =>
        {
            play.Invoke(music, new object[] { Track, -20f, 0f, false });
            first = (EntityUid?) stream.GetValue(music);
            music.FadeOutMusicWolfgate(30f);
        });

        await client.WaitAssertion(() =>
        {
            Assert.That(first, Is.Not.Null);
            Assert.DoesNotThrow(() => play.Invoke(music, new object[] { Track, -20f, 0f, false }));
            var second = (EntityUid?) stream.GetValue(music);
            Assert.That(second, Is.Not.Null.And.Not.EqualTo(first));
            Assert.That(client.EntMan.HasComponent<AudioComponent>(second!.Value));
        });

        await client.WaitPost(() => music.DisableAmbientMusic());
        await pair.CleanReturnAsync();
    }
}
