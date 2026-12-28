#nullable enable
using System.Linq;
using System.Numerics;
using Content.Server._CorvaxNext.Silicons.Borgs;
using Content.Shared._CorvaxNext.Silicons.Borgs.Components;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Players;
using Content.Shared.Radio.Components;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Cyborgs;

/// <summary>An AI whose cyborg dies under it is back in its core, and can't go into a dead one.</summary>
[TestFixture]
[TestOf(typeof(AiRemoteControlSystem))]
public sealed class WGAiShellDeathTest
{
    [Test]
    public async Task DeadShellSendsTheAiHomeTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var session = pair.Player!;
        var minds = entMan.System<SharedMindSystem>();
        var mobs = entMan.System<MobStateSystem>();
        var remotes = entMan.System<AiRemoteControlSystem>();
        var map = await pair.CreateTestMap();

        EntityUid brain = default, borg = default, mind = default;
        var channels = Array.Empty<string>();
        await server.WaitPost(() =>
        {
            for (var x = 1; x < 5; x++)
                entMan.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);

            brain = WGAiTestHelpers.SpawnAi(entMan, new EntityCoordinates(map.Grid.Owner, new Vector2(0.5f, 0.5f)));
            borg = entMan.SpawnAttachedTo("WGBorgAiShip", new EntityCoordinates(map.Grid.Owner, new Vector2(2.5f, 0.5f)));
            minds.WipeMind(session.ContentData()?.Mind);
            mind = minds.CreateMind(session.UserId, "Testing Designation");
            minds.TransferTo(mind, brain);
        });
        await pair.RunTicksSync(5);

        await server.WaitPost(() =>
        {
            channels = Channels(entMan, borg);
            remotes.AiTakeControl(brain, borg);
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(session.AttachedEntity, Is.EqualTo(borg), "Precondition: the AI is out in the cyborg.");
            mobs.ChangeMobState(borg, MobState.Dead);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(session.AttachedEntity, Is.EqualTo(brain), "The AI stayed in its dead cyborg.");
            Assert.That(entMan.GetComponent<MindComponent>(mind).OwnedEntity, Is.EqualTo(brain));
            Assert.That(entMan.GetComponent<AiRemoteControllerComponent>(borg).AiHolder, Is.Null, "The dead cyborg still counts as the AI's.");
            Assert.That(entMan.System<SharedStationAiSystem>().WGLooksFromCore(brain), Is.False, "The AI came home without its eye.");
            Assert.That(Channels(entMan, borg), Is.EquivalentTo(channels), "The dead cyborg kept the AI's radio channels.");

            remotes.AiTakeControl(brain, borg);
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(session.AttachedEntity, Is.EqualTo(brain), "The AI went into a dead cyborg.");

            mobs.ChangeMobState(borg, MobState.Alive);
            remotes.AiTakeControl(brain, borg);
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() => Assert.That(session.AttachedEntity, Is.EqualTo(borg), "A repaired cyborg doesn't take the AI back."));

        // A client still attached to a cyborg throws while the pair's cleanup deletes it.
        await server.WaitPost(() => minds.WipeMind(session.ContentData()?.Mind));
        await pair.RunTicksSync(5);
        await pair.CleanReturnAsync();
    }

    private static string[] Channels(IEntityManager entMan, EntityUid borg)
    {
        return entMan.GetComponent<IntrinsicRadioTransmitterComponent>(borg).Channels.Select(channel => channel.ToString()).ToArray();
    }
}
