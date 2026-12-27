using System.Numerics;
using Content.Server.Destructible;
using Content.Server.Destructible.Thresholds.Behaviors;
using Content.Shared._WG.Performance;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Robust.Server.GameObjects;
using Robust.Shared;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using ClientLightSound = Content.Client._WG.Performance.WGLightSoundSystem;
using ServerLightSound = Content.Server._WG.Performance.WGLightSoundSystem;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>Checks a light sound reaches a client in range as a message, with no sound entity on the server.</summary>
[TestFixture]
[TestOf(typeof(ServerLightSound))]
public sealed class WGLightSoundTest
{
    private static readonly SoundPathSpecifier Sound = new("/Audio/Weapons/Guns/Gunshots/pistol.ogg");

    [Test]
    public async Task ASoundIsSentWithoutAnEntity()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var light = server.System<ServerLightSound>();
        var heard = pair.Client.System<ClientLightSound>();
        var map = await pair.CreateTestMap();
        var session = pair.Player!;

        EntityUid listener = default;
        EntityUid source = default;
        NetEntity sourceNet = default;
        await server.WaitPost(() =>
        {
            listener = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            source = entMan.SpawnAttachedTo("CrowbarRed", map.GridCoords);
            sourceNet = entMan.GetNetEntity(source);
            server.PlayerMan.SetAttachedEntity(session, listener);
        });
        await pair.RunTicksSync(10);

        var played = 0;
        void OnSound(NetEntity from)
        {
            if (from == sourceNet)
                played++;
        }

        await pair.Client.WaitPost(() => heard.SoundPlayed += OnSound);
        try
        {
            await server.WaitAssertion(() =>
            {
                var sounds = entMan.Count<AudioComponent>();
                var sent = light.Sent;
                light.PlayPvs(Sound, source);
                Assert.That(light.Sent, Is.EqualTo(sent + 1));

                // The one who predicts it is not sent it, and with nobody else in range nothing goes out.
                light.PlayPredicted(Sound, source, listener);
                Assert.That(light.Sent, Is.EqualTo(sent + 1));

                // An unrelated sound in the same tick must not count as a second playback from the source.
                light.PlayPvs(Sound, listener);
                Assert.That(light.Sent, Is.EqualTo(sent + 2));
                Assert.That(entMan.Count<AudioComponent>(), Is.EqualTo(sounds), "A light sound made a sound entity.");
            });

            await pair.RunTicksSync(10);
            Assert.That(played, Is.EqualTo(1), "The client should play the source's sound exactly once.");

            await server.WaitAssertion(() =>
            {
                server.CfgMan.SetCVar(WGLightSoundCVars.Enabled, false);
                var sounds = entMan.Count<AudioComponent>();
                var sent = light.Sent;
                light.PlayPvs(Sound, source);
                Assert.That(light.Sent, Is.EqualTo(sent));
                Assert.That(entMan.Count<AudioComponent>(), Is.EqualTo(sounds + 1), "Switched off, it should play the upstream way.");
            });
        }
        finally
        {
            await pair.Client.WaitPost(() => heard.SoundPlayed -= OnSound);
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(WGLightSoundCVars.Enabled, true);
                server.PlayerMan.SetAttachedEntity(session, null);
                entMan.DeleteEntity(listener);
                entMan.DeleteEntity(source);
            });
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>A sound can be heard at a player's body and at a view they are subscribed to, and nowhere else.</summary>
    [Test]
    public async Task PlayersHearFromTheirBodyAndViews()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var light = server.System<ServerLightSound>();
        var views = server.System<ViewSubscriberSystem>();
        var map = await pair.CreateTestMap();
        var session = pair.Player!;

        EntityUid listener = default;
        EntityUid far = default;
        await server.WaitPost(() =>
        {
            listener = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            far = entMan.Spawn("CrowbarRed", new MapCoordinates(new Vector2(500f, 0f), map.MapId));
            server.PlayerMan.SetAttachedEntity(session, listener);
            server.CfgMan.SetCVar(CVars.NetPVS, true);
        });
        await pair.RunTicksSync(5);

        try
        {
            await server.WaitAssertion(() =>
            {
                Assert.That(light.AnyoneNear(listener), Is.True, "A sound at the player isn't heard.");
                Assert.That(light.AnyoneNear(far), Is.False, "A sound far off is heard.");

                var sent = light.Sent;
                light.PlayPvs(Sound, far);
                Assert.That(light.Sent, Is.EqualTo(sent), "A sound nobody is near was sent.");

                // Prototypes use this one for no sound at all.
                light.PlayPvs(new SoundPathSpecifier("/Audio/_NF/Effects/silence.ogg"), listener);
                Assert.That(light.Sent, Is.EqualTo(sent), "The silent sound was sent.");

                views.AddViewSubscriber(far, session);
            });
            await pair.RunTicksSync(2);

            await server.WaitAssertion(() =>
                Assert.That(light.AnyoneNear(far), Is.True, "A sound by a view the player is subscribed to isn't heard."));
        }
        finally
        {
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(CVars.NetPVS, false);
                views.RemoveViewSubscriber(far, session);
                server.PlayerMan.SetAttachedEntity(session, null);
                entMan.DeleteEntity(listener);
                entMan.DeleteEntity(far);
            });
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>A door opening is heard without a sound entity; a break makes one only where somebody could hear it.</summary>
    [Test]
    public async Task DoorsAndUnheardBreaksMakeNoEntity()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var light = server.System<ServerLightSound>();
        var destructible = server.System<DestructibleSystem>();
        var map = await pair.CreateTestMap();
        var session = pair.Player!;

        EntityUid listener = default;
        EntityUid door = default;
        EntityUid far = default;
        await server.WaitPost(() =>
        {
            listener = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            door = entMan.SpawnAttachedTo("AirlockGlass", map.GridCoords);
            far = entMan.Spawn("CrowbarRed", new MapCoordinates(new Vector2(500f, 0f), map.MapId));
            server.PlayerMan.SetAttachedEntity(session, listener);
            server.CfgMan.SetCVar(CVars.NetPVS, true);
        });
        await pair.RunTicksSync(5);

        try
        {
            await server.WaitAssertion(() =>
            {
                Assert.That(entMan.GetComponent<DoorComponent>(door).OpenSound, Is.Not.Null, "Precondition: the door makes a sound.");
                var sounds = entMan.Count<AudioComponent>();
                var sent = light.Sent;
                server.System<SharedDoorSystem>().StartOpening(door);
                Assert.That(light.Sent, Is.EqualTo(sent + 1), "Nobody was sent the door's sound.");
                Assert.That(entMan.Count<AudioComponent>(), Is.EqualTo(sounds), "The door made a sound entity.");

                var smash = new PlaySoundBehavior { Sound = Sound };
                smash.Execute(far, destructible);
                Assert.That(entMan.Count<AudioComponent>(), Is.EqualTo(sounds), "A break nobody could hear made a sound entity.");

                smash.Execute(listener, destructible);
                Assert.That(entMan.Count<AudioComponent>(), Is.EqualTo(sounds + 1), "A break beside a player is silent.");
            });
        }
        finally
        {
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(CVars.NetPVS, false);
                server.PlayerMan.SetAttachedEntity(session, null);
                entMan.DeleteEntity(listener);
                entMan.DeleteEntity(door);
                entMan.DeleteEntity(far);
            });
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>A sound from something that has left the client's view plays nothing, since its client copy is detached.</summary>
    [Test]
    public async Task SomethingOutOfViewStaysSilent()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var heard = client.System<ClientLightSound>();
        var map = await pair.CreateTestMap();
        var session = pair.Player!;

        EntityUid listener = default;
        EntityUid source = default;
        NetEntity sourceNet = default;
        await server.WaitPost(() =>
        {
            listener = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            source = entMan.SpawnAttachedTo("CrowbarRed", map.GridCoords);
            sourceNet = entMan.GetNetEntity(source);
            server.PlayerMan.SetAttachedEntity(session, listener);
            server.CfgMan.SetCVar(CVars.NetPVS, true);
        });
        await pair.RunTicksSync(10);

        var played = 0;
        void OnSound(NetEntity from)
        {
            if (from == sourceNet)
                played++;
        }

        await client.WaitPost(() => heard.SoundPlayed += OnSound);
        try
        {
            await server.WaitPost(() =>
                server.System<SharedTransformSystem>().SetMapCoordinates(source, new MapCoordinates(new Vector2(500f, 0f), map.MapId)));
            await pair.RunTicksSync(10);

            await client.WaitAssertion(() =>
            {
                var copy = client.EntMan.GetEntity(sourceNet);
                Assert.That(client.EntMan.GetComponent<MetaDataComponent>(copy).Flags & MetaDataFlags.Detached, Is.Not.EqualTo(MetaDataFlags.None),
                    "The source is still in view, so this shows nothing.");

                client.EntMan.EventBus.RaiseEvent(EventSource.Network, new WGLightSoundEvent
                {
                    Source = sourceNet,
                    Sound = new ResolvedPathSpecifier(Sound.Path),
                    Params = Sound.Params,
                });
                Assert.That(played, Is.Zero, "A sound played on something out of view.");
            });
        }
        finally
        {
            await client.WaitPost(() => heard.SoundPlayed -= OnSound);
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(CVars.NetPVS, false);
                server.PlayerMan.SetAttachedEntity(session, null);
                entMan.DeleteEntity(listener);
                entMan.DeleteEntity(source);
            });
        }

        await pair.CleanReturnAsync();
    }
}
