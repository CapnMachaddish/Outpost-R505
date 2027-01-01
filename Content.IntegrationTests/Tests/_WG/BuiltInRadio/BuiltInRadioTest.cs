#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Roles;
using Content.Server.Radio.EntitySystems;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.BuiltInRadio;

/// <summary>Shortband is part of every headset and synthetic radio, keys or not.</summary>
[TestFixture]
public sealed class BuiltInRadioTest
{
    private const string Shortband = "Traffic";

    [Test]
    public async Task EveryHeadsetHasShortband()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var (proto, _) in pair.GetPrototypesWithComponent<HeadsetComponent>())
                {
                    Assert.That(proto.TryComp<EncryptionKeyHolderComponent>(out var holder, server.EntMan.ComponentFactory)
                        && holder.WgBuiltInChannels.Any(c => c.Id == Shortband), $"{proto.ID} has no built-in shortband.");
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ShortbandSurvivesKeyRemoval()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var headset = server.EntMan.SpawnAttachedTo("ClothingHeadsetGrey", map.GridCoords);
            var holder = server.EntMan.GetComponent<EncryptionKeyHolderComponent>(headset);
            Assert.That(holder.Channels, Is.EquivalentTo(new[] { "Common", Shortband }));
            Assert.That(holder.DefaultChannel, Is.EqualTo("Common"));

            server.System<SharedContainerSystem>().CleanContainer(holder.KeyContainer);
            Assert.That(holder.Channels, Is.EquivalentTo(new[] { Shortband }));
            Assert.That(server.EntMan.GetComponent<ActiveRadioComponent>(headset).Channels.Any(c => c.Id == Shortband),
                "A keyless headset stopped listening on shortband.");
            server.EntMan.DeleteEntity(headset);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>With no telecom server on the map, a radio in range hears shortband and one past the range doesn't.</summary>
    [TestCase(100f, 1)]
    [TestCase(2000f, 0)]
    public async Task ShortbandNeedsRangeButNoServer(float distance, int expected)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var probe = entMan.System<WGRadioOnJoinProbeSystem>();
            var speaker = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var receiver = entMan.SpawnAttachedTo(null, new EntityCoordinates(map.MapUid, new Vector2(distance, 0f)));
            entMan.EnsureComponent<ActiveRadioComponent>(receiver).Channels.Add(Shortband);
            entMan.EnsureComponent<WGRadioOnJoinProbeComponent>(receiver);

            probe.Heard.Clear();
            entMan.System<RadioSystem>().SendRadioMessage(speaker, "undocking", new ProtoId<RadioChannelPrototype>(Shortband), speaker);
            Assert.That(probe.Heard, Has.Count.EqualTo(expected));

            probe.Heard.Clear();
            entMan.DeleteEntity(speaker);
            entMan.DeleteEntity(receiver);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SyntheticsHaveShortband()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var ipc = server.EntMan.SpawnAttachedTo("MobIPC", map.GridCoords);
            Assert.That(server.EntMan.GetComponent<IntrinsicRadioTransmitterComponent>(ipc).Channels.Any(c => c.Id == Shortband),
                "It can't speak on shortband.");
            Assert.That(server.EntMan.GetComponent<ActiveRadioComponent>(ipc).Channels.Any(c => c.Id == Shortband),
                "It can't hear shortband.");
            server.EntMan.DeleteEntity(ipc);
        });

        await pair.CleanReturnAsync();
    }
}
