#nullable enable
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Cyborgs;
using Content.Server._CorvaxNext.Silicons.Borgs;
using Content.Server._WG.RoundSetup;
using Content.Shared._CorvaxNext.Silicons.Borgs.Components;
using Content.Shared.Mind;
using Content.Shared.Players;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RoundSetup;

/// <summary>An AI that joins a crew while out in a cyborg is still in that crew once it is back in its core.</summary>
[TestFixture]
[TestOf(typeof(WGRoundSetupSystem))]
public sealed class CrewAiBodyTest
{
    [Test]
    public async Task AiJoiningFromACyborgStaysCrewInItsCore()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var session = pair.Player!;
        var minds = entMan.System<SharedMindSystem>();
        var remotes = entMan.System<AiRemoteControlSystem>();
        var setup = entMan.System<WGRoundSetupSystem>();

        EntityUid brain = default, borg = default;
        await server.WaitPost(() =>
        {
            entMan.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(1, 0), map.Tile.Tile);
            brain = WGAiTestHelpers.SpawnAi(entMan, map.GridCoords);
            borg = entMan.SpawnAttachedTo("BorgChassisEngineer", new EntityCoordinates(map.Grid.Owner, new Vector2(1.5f, 0.5f)));
            entMan.EnsureComponent<AiRemoteControllerComponent>(borg);
            minds.WipeMind(session.ContentData()?.Mind);
            minds.TransferTo(minds.CreateMind(session.UserId).Owner, brain);
        });
        await pair.RunTicksSync(5);
        await server.WaitPost(() => remotes.AiTakeControl(brain, borg));
        await pair.RunTicksSync(5);

        EntityUid recorded = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(session.AttachedEntity, Is.EqualTo(borg), "The AI isn't out in the cyborg.");
            recorded = setup.CrewBodyFor(borg);
            Assert.That(setup.IsCrewBody(recorded, borg), Is.True, "The AI isn't crew in the cyborg it joined from.");
            remotes.ReturnMindIntoAi(borg);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(session.AttachedEntity, Is.EqualTo(brain), "The AI isn't back in its core.");
            Assert.That(setup.IsCrewBody(recorded, brain), Is.True, "The AI left the crew by going back to its core.");
            Assert.That(setup.IsCrewBody(recorded, borg), Is.False, "The empty cyborg still counts as the crew member.");
        });

        await pair.CleanReturnAsync();
    }
}
