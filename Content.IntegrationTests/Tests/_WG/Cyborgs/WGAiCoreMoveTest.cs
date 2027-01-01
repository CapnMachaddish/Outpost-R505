#nullable enable
using System.Numerics;
using Content.Client.Silicons.StationAi;
using Content.IntegrationTests.Pair;
using Content.Server._CorvaxNext.Silicons.Borgs;
using Content.Server._WG.Cyborgs;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._Rat.Overwatch;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Shuttles.Components;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Cyborgs;

/// <summary>
/// An AI core is unbolted with a player in it, moved about, off its ship and onto another, and bolted down. The AI's view has to
/// be somewhere on both ends all the way. An exception or logged error on the client fails the test as well.
/// </summary>
[TestFixture]
[TestOf(typeof(WGAiCoreLooseSystem))]
public sealed class WGAiCoreMoveTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGAiCoreMoveTestBorg
  components:
  - type: MindContainer
  - type: MobState
  - type: Actions
  - type: AiRemoteController
";

    /// <summary>What the AI is doing as its core is unbolted.</summary>
    public enum Doing
    {
        Looking,
        FarOff,
        Cyborg,
        Hologram,
        Helm,
        Feed,
    }

    [Test]
    public async Task MovedCoreKeepsItsViewTest([Values] Doing doing)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var stationAi = entMan.System<SharedStationAiSystem>();
        var transforms = entMan.System<SharedTransformSystem>();
        var map = await pair.CreateTestMap();

        EntityUid brain = default, core = default, other = default, borg = default, mind = default;
        await server.WaitPost(() =>
        {
            Floor(entMan, map.Grid, map, 12);
            brain = WGAiTestHelpers.SpawnAi(entMan, At(map.Grid.Owner, 0.5f));
            Assert.That(stationAi.TryGetCore(brain, out var found), Is.True);
            core = found.Owner;
            entMan.SpawnAttachedTo("Airlock", At(map.Grid.Owner, 3.5f));
            borg = entMan.SpawnAttachedTo("WGAiCoreMoveTestBorg", At(map.Grid.Owner, 6.5f));

            var ship = entMan.System<SharedMapSystem>().CreateGridEntity(map.MapId);
            other = ship.Owner;
            transforms.SetWorldPosition(other, transforms.GetWorldPosition(map.Grid.Owner) + new Vector2(60f, 0f));
            Floor(entMan, ship, map, 4);

            mind = entMan.System<SharedMindSystem>().CreateMind(pair.Player!.UserId, "Testing Designation");
            entMan.System<SharedMindSystem>().TransferTo(mind, brain);
        });
        await pair.RunTicksSync(5);
        await server.WaitPost(() => Begin(entMan, map, doing, core, brain, borg));
        await pair.RunTicksSync(5);

        await server.WaitPost(() => transforms.Unanchor(core));
        await AssertLoose(pair, core, brain, doing, "it was unbolted");

        // Across the deck, through the door on the fourth tile, and beside the cyborg.
        for (var x = 1.5f; x < 8f; x += 1f)
        {
            await server.WaitPost(() => transforms.SetCoordinates(core, At(map.Grid.Owner, x)));
            await pair.RunTicksSync(2);
        }

        await AssertLoose(pair, core, brain, doing, "it crossed the deck");

        await server.WaitPost(() => transforms.SetCoordinates(core, new EntityCoordinates(map.MapUid, new Vector2(30f, 0f))));
        await AssertLoose(pair, core, brain, doing, "it went out into space");
        await server.WaitAssertion(() => Assert.That(entMan.GetComponent<TransformComponent>(core).GridUid, Is.Null, "The core never left the ship."));

        await server.WaitPost(() => transforms.SetCoordinates(core, At(other, 1.5f)));
        await AssertLoose(pair, core, brain, doing, "it came aboard another ship");

        await server.WaitPost(() => transforms.AnchorEntity((core, entMan.GetComponent<TransformComponent>(core))));
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(stationAi.WGLooksFromCore(brain), Is.False, "A core that was bolted down again has no eye.");
            Assert.That(stationAi.TryGetCore(brain, out var found), Is.True);
            var eye = found.Comp!.RemoteEntity!.Value;
            Assert.That(entMan.GetComponent<TransformComponent>(eye).GridUid, Is.EqualTo(other), "The new eye isn't on the ship the core is on.");
            Assert.That(entMan.GetComponent<EyeComponent>(brain).Target, Is.EqualTo(eye));
            Assert.That(entMan.GetComponent<RelayInputMoverComponent>(brain).RelayEntity, Is.EqualTo(eye));

            // Out in the cyborg all along, the AI comes back into its core.
            if (doing != Doing.Cyborg)
                return;

            Assert.That(entMan.GetComponent<MindComponent>(mind).OwnedEntity, Is.EqualTo(borg), "The AI lost its cyborg.");
            entMan.System<AiRemoteControlSystem>().ReturnMindIntoAi(borg);
            Assert.That(entMan.GetComponent<MindComponent>(mind).OwnedEntity, Is.EqualTo(brain));
        });
        await pair.RunTicksSync(5);
        await AssertClientView(pair, core, true, "it was bolted down");

        await pair.CleanReturnAsync();
    }

    /// <summary>A core that is dragged by hand, and one that rides loose through a jump, keep the AI's view.</summary>
    [Test]
    public async Task PulledAndJumpingCoreTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var transforms = entMan.System<SharedTransformSystem>();
        var stationAi = entMan.System<SharedStationAiSystem>();
        var map = await pair.CreateTestMap();
        var elsewhere = await pair.CreateTestMap();

        EntityUid brain = default, core = default, puller = default;
        await server.WaitPost(() =>
        {
            Floor(entMan, map.Grid, map, 12);
            brain = WGAiTestHelpers.SpawnAi(entMan, At(map.Grid.Owner, 2.5f));
            stationAi.TryGetCore(brain, out var found);
            core = found.Owner;
            server.PlayerMan.SetAttachedEntity(pair.Player!, brain);
            puller = entMan.SpawnAttachedTo("MobHuman", At(map.Grid.Owner, 3.5f));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            transforms.Unanchor(core);
            Assert.That(entMan.System<PullingSystem>().TryStartPull(puller, core), Is.True, "Nobody can pull an unbolted core.");
        });
        for (var x = 4.5f; x < 10f; x += 1f)
        {
            await server.WaitPost(() => transforms.SetCoordinates(puller, At(map.Grid.Owner, x)));
            await pair.RunTicksSync(10);
        }

        await AssertLoose(pair, core, brain, Doing.Looking, "it was pulled");
        await server.WaitPost(() =>
        {
            entMan.System<PullingSystem>().TryStopPull(core, entMan.GetComponent<PullableComponent>(core));
            entMan.DeleteEntity(puller);
            var shuttle = entMan.EnsureComponent<ShuttleComponent>(map.Grid.Owner);
            entMan.System<ShuttleSystem>().FTLToCoordinates(map.Grid.Owner, shuttle, new EntityCoordinates(elsewhere.MapUid, new Vector2(200f, 0f)),
                Angle.Zero, startupTime: 0.5f, hyperspaceTime: 1f);
            Assert.That(entMan.HasComponent<FTLComponent>(map.Grid.Owner), Is.True, "The ship never jumped.");
        });

        // Spooling up, away and arriving, with a look every quarter second.
        for (var i = 0; i < 60 && entMan.GetComponent<TransformComponent>(core).MapUid != elsewhere.MapUid; i++)
        {
            await pair.RunSeconds(0.25f);
            await AssertLoose(pair, core, brain, Doing.Looking, "its ship jumped");
        }

        await server.WaitAssertion(() =>
            Assert.That(entMan.GetComponent<TransformComponent>(core).MapUid, Is.EqualTo(elsewhere.MapUid), "The core didn't come along through the jump."));

        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, null));
        await pair.CleanReturnAsync();
    }

    /// <summary>Loose, an AI reaches what is beside its core and works nothing, and can't take a cyborg over.</summary>
    [Test]
    public async Task LooseCoreWorksNothingTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entMan = pair.Server.EntMan;
        var map = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            Floor(entMan, map.Grid, map, 12);
            var stationAi = entMan.System<SharedStationAiSystem>();
            var brain = WGAiTestHelpers.SpawnAi(entMan, At(map.Grid.Owner, 0.5f));
            var near = entMan.SpawnAttachedTo(null, At(map.Grid.Owner, 2.5f));
            var far = entMan.SpawnAttachedTo(null, At(map.Grid.Owner, 5.5f));
            Assert.That(InRange(entMan, brain, far), Is.True, "Precondition: the core's own camera covers both.");

            entMan.System<SharedTransformSystem>().Unanchor(entMan.GetComponent<TransformComponent>(brain).ParentUid);
            Assert.That(InRange(entMan, brain, near), Is.True, "An AI doesn't see beside its loose core.");
            Assert.That(InRange(entMan, brain, far), Is.False, "An AI in a loose core still has the ship's cameras.");
            Assert.That(stationAi.WGIsLoose(entMan.GetComponent<TransformComponent>(brain).ParentUid), Is.True);

            var minds = entMan.System<SharedMindSystem>();
            EntityUid mind = minds.CreateMind(null, "Testing Designation");
            minds.TransferTo(mind, brain);
            var borg = entMan.SpawnAttachedTo("WGAiCoreMoveTestBorg", At(map.Grid.Owner, 3.5f));
            entMan.System<AiRemoteControlSystem>().AiTakeControl(brain, borg);
            Assert.That(entMan.GetComponent<MindComponent>(mind).OwnedEntity, Is.EqualTo(brain), "An AI in a loose core took a cyborg over.");
        });

        await pair.CleanReturnAsync();
    }

    private static bool InRange(IEntityManager entMan, EntityUid ai, EntityUid target)
    {
        var ask = new InRangeOverrideEvent(ai, target);
        entMan.EventBus.RaiseLocalEvent(ai, ref ask);
        return ask.InRange;
    }

    private static void Begin(IEntityManager entMan, TestMapData map, Doing doing, EntityUid core, EntityUid brain, EntityUid borg)
    {
        var comp = entMan.GetComponent<StationAiCoreComponent>(core);
        switch (doing)
        {
            case Doing.FarOff:
                entMan.System<SharedTransformSystem>().SetCoordinates(comp.RemoteEntity!.Value, At(map.Grid.Owner, 10.5f));
                break;
            case Doing.Cyborg:
                entMan.System<AiRemoteControlSystem>().AiTakeControl(brain, borg);
                break;
            case Doing.Hologram:
                entMan.System<SharedStationAiSystem>().SwitchRemoteEntityMode((core, comp), false);
                break;
            case Doing.Helm:
                var helm = entMan.SpawnAttachedTo("ComputerShuttle", At(map.Grid.Owner, 9.5f));
                entMan.EnsureComponent<PilotComponent>(brain);
                entMan.System<ShuttleConsoleSystem>().AddPilot(helm, brain, entMan.GetComponent<ShuttleConsoleComponent>(helm));
                break;
            case Doing.Feed:
                // Stand-in for a body camera, which needs a crew and a console of the AI's faction.
                entMan.System<SharedEyeSystem>().SetTarget(brain, borg);
                entMan.AddComponent<RatOverwatchWatchingComponent>(brain).Watching = borg;
                break;
        }
    }

    /// <summary>With the core loose the AI looks out of it, on the server and on its client.</summary>
    private static async Task AssertLoose(TestPair pair, EntityUid core, EntityUid brain, Doing doing, string when)
    {
        await pair.RunTicksSync(5);
        var entMan = pair.Server.EntMan;
        await pair.Server.WaitAssertion(() =>
        {
            WGAiTestHelpers.AssertNoDeadTargets(entMan);
            Assert.That(entMan.GetComponent<StationAiCoreComponent>(core).RemoteEntity, Is.Null, $"The core still had an eye out after {when}.");
            Assert.That(entMan.GetComponent<EyeComponent>(brain).Target, Is.Null, $"The AI looked at something else after {when}.");
            Assert.That(entMan.HasComponent<RelayInputMoverComponent>(brain), Is.False);
            Assert.That(entMan.HasComponent<PilotComponent>(brain), Is.False, $"The AI was still at the helm after {when}.");
            Assert.That(entMan.HasComponent<RatOverwatchWatchingComponent>(brain), Is.False, $"The feed still ran after {when}.");
            Assert.That(entMan.System<SharedStationAiSystem>().WGLooksFromCore(brain), Is.True);
        });

        // Out in its cyborg, the player sees what the cyborg does.
        if (doing != Doing.Cyborg)
            await AssertClientView(pair, core, false, when);
    }

    /// <summary>The player's camera is at the core, on its map, and the overlay leaves something clear of static.</summary>
    private static async Task AssertClientView(TestPair pair, EntityUid core, bool bolted, string when)
    {
        var client = pair.Client;
        var clientCore = pair.ToClientUid(core);
        await client.WaitAssertion(() =>
        {
            Assert.That(client.EntMan.EntityExists(clientCore), Is.True, $"The client lost the core after {when}.");
            var player = client.AttachedEntity!.Value;
            var eye = client.EntMan.GetComponent<EyeComponent>(player);
            client.EntMan.System<SharedEyeSystem>().FrameUpdate(0.01f);

            var place = client.EntMan.System<SharedTransformSystem>().GetMapCoordinates(clientCore);
            Assert.That(eye.Eye.Position.MapId, Is.Not.EqualTo(MapId.Nullspace), $"The AI's camera was nowhere after {when}.");
            Assert.That(eye.Eye.Position.MapId, Is.EqualTo(place.MapId), $"The AI's camera was on another map after {when}.");
            Assert.That((eye.Eye.Position.Position - place.Position).Length(), Is.LessThan(0.5f), $"The AI's camera wasn't at the core after {when}.");

            var overlay = new StationAiOverlay();
            Assert.That(overlay.WgFromCore, Is.EqualTo(!bolted));
            Assert.That(overlay.WgNearSight, Is.Not.Null, $"The screen had nothing on it after {when}.");
            Assert.That((overlay.WgNearSight!.Value.Position - place.Position).Length(), Is.LessThan(0.5f));
            overlay.Dispose();
        });
    }

    private static EntityCoordinates At(EntityUid grid, float x) => new(grid, new Vector2(x, 0.5f));

    private static void Floor(IEntityManager entMan, Entity<Robust.Shared.Map.Components.MapGridComponent> grid, TestMapData map, int length)
    {
        for (var x = 0; x < length; x++)
        {
            entMan.System<SharedMapSystem>().SetTile(grid.Owner, grid.Comp, new Vector2i(x, 0), map.Tile.Tile);
        }
    }
}
