using System.Collections.Generic;
using Content.Server._WG.EntityCensus;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.EntityCensus;

/// <summary>Each sound entity the server makes is counted under its sound file.</summary>
[TestFixture]
[TestOf(typeof(WGAudioCensusSystem))]
public sealed class AudioCensusTest
{
    private const string Sound = "/Audio/Weapons/Guns/Gunshots/pistol.ogg";

    [Test]
    public async Task CountsSoundsByFile()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var census = server.System<WGAudioCensusSystem>();
            var before = census.Made.GetValueOrDefault(Sound);
            var source = server.EntMan.SpawnAttachedTo("Crowbar", map.GridCoords);
            server.System<SharedAudioSystem>().PlayPvs(new SoundPathSpecifier(Sound), source);
            Assert.That(census.Made.GetValueOrDefault(Sound), Is.EqualTo(before + 1));
        });

        await pair.CleanReturnAsync();
    }
}
