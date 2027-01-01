#nullable enable
using System.Collections.Generic;
using Content.Client._WG.Audio;
using Content.Shared._WG.CCVar;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Utility;
using ClientLightSound = Content.Client._WG.Performance.WGLightSoundSystem;
using ServerLightSound = Content.Server._WG.Performance.WGLightSoundSystem;

namespace Content.IntegrationTests.Tests._WG.Audio;

/// <summary>The gasp option swaps a realistic gasp for a classic one of the same sex, silences it, and touches no other sound.</summary>
[TestFixture]
[TestOf(typeof(WGGaspSoundSystem))]
public sealed class GaspSoundTest
{
    [Test]
    public async Task GaspsFollowTheOption()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var gasps = client.System<WGGaspSoundSystem>();
            var files = client.ResolveDependency<IResourceManager>();
            const string other = "/Audio/Effects/sizzle.ogg";

            (bool Heard, string File) Hear(string file)
            {
#pragma warning disable RA0002 // A sound that is never played, to see what the option makes of it.
                var audio = new AudioComponent { FileName = file };
#pragma warning restore RA0002
                return (gasps.Choose(audio), audio.FileName);
            }

            try
            {
                foreach (var sex in new[] { "male", "female" })
                {
                    var realistic = $"{WGGaspSoundSystem.RealisticFolder}gasp_{sex}1.ogg";
                    client.CfgMan.SetCVar(GaspCVars.Sound, (int) WGGaspSound.Realistic);
                    Assert.That(Hear(realistic), Is.EqualTo((true, realistic)));

                    client.CfgMan.SetCVar(GaspCVars.Sound, (int) WGGaspSound.None);
                    Assert.That(Hear(realistic).Heard, Is.False, "A silenced gasp was heard.");
                    Assert.That(Hear(other), Is.EqualTo((true, other)));

                    client.CfgMan.SetCVar(GaspCVars.Sound, (int) WGGaspSound.Classic);
                    var (heard, file) = Hear(realistic);
                    Assert.That(heard, Is.True);
                    Assert.That(file, Does.StartWith($"/Audio/Effects/Gasp/gasp_{sex}"));
                    Assert.That(files.ContentFileExists(new ResPath(file)), Is.True, $"{file} doesn't exist.");
                    Assert.That(Hear(other), Is.EqualTo((true, other)));
                }
            }
            finally
            {
                client.CfgMan.SetCVar(GaspCVars.Sound, GaspCVars.Sound.DefaultValue);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The gasp emote reaches clients as a light sound, which the option has to change as well.</summary>
    [Test]
    public async Task GaspsSentAsLightSoundsFollowTheOption()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var light = server.System<ServerLightSound>();
        var heard = client.System<ClientLightSound>();
        var map = await pair.CreateTestMap();
        var session = pair.Player!;
        var gasp = new SoundCollectionSpecifier("MaleGasp");

        EntityUid listener = default;
        EntityUid source = default;
        NetEntity sourceNet = default;
        var played = 0;
        var files = new List<string>();

        void OnSound(NetEntity from)
        {
            if (from != sourceNet)
                return;

            played++;
            var query = client.EntMan.EntityQueryEnumerator<AudioComponent>();
            while (query.MoveNext(out _, out var audio))
                files.Add(audio.FileName);
        }

        await client.WaitPost(() =>
        {
            client.CfgMan.SetCVar(GaspCVars.Sound, (int) WGGaspSound.None);
            heard.SoundPlayed += OnSound;
        });

        try
        {
            await server.WaitPost(() =>
            {
                listener = server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
                source = server.EntMan.SpawnAttachedTo("CrowbarRed", map.GridCoords);
                sourceNet = server.EntMan.GetNetEntity(source);
                server.PlayerMan.SetAttachedEntity(session, listener);
            });
            await pair.RunTicksSync(10);

            await server.WaitPost(() => light.PlayPvs(gasp, source));
            await pair.RunTicksSync(10);
            Assert.That(played, Is.Zero, "A silenced gasp was heard.");

            await client.WaitPost(() => client.CfgMan.SetCVar(GaspCVars.Sound, (int) WGGaspSound.Classic));
            await server.WaitPost(() => light.PlayPvs(gasp, source));
            await pair.RunTicksSync(10);
            Assert.That(played, Is.EqualTo(1), "A classic gasp wasn't heard.");
            Assert.That(files, Has.Some.StartsWith("/Audio/Effects/Gasp/gasp_male"));
            Assert.That(files, Has.None.StartsWith(WGGaspSoundSystem.RealisticFolder), "The realistic gasp played anyway.");
        }
        finally
        {
            await client.WaitPost(() =>
            {
                heard.SoundPlayed -= OnSound;
                client.CfgMan.SetCVar(GaspCVars.Sound, GaspCVars.Sound.DefaultValue);
            });
            await server.WaitPost(() =>
            {
                server.PlayerMan.SetAttachedEntity(session, null);
                server.EntMan.DeleteEntity(listener);
                server.EntMan.DeleteEntity(source);
            });
        }

        await pair.CleanReturnAsync();
    }
}
