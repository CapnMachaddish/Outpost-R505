#nullable enable
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._CorvaxNext.Silicons.Borgs;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared.Access.Components;
using Content.Shared.Mind;
using Content.Shared.Movement.Components;
using Content.Shared.Shuttles.Components;
using Content.Shared.Silicons.StationAi;
using Robust.Client.GameObjects;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Input.Binding;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Cyborgs;

/// <summary>An AI that leaves the helm moves the eye it has by then, also when it got a new one at the helm.</summary>
[TestFixture]
[TestOf(typeof(ShuttleConsoleSystem))]
public sealed class WGAiHelmTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGAiHelmTestBorg
  components:
  - type: MindContainer
  - type: MobState
  - type: Actions
  - type: AiRemoteController
";

    /// <summary>An AI that went from the helm into a cyborg and back can move its eye.</summary>
    [Test]
    public async Task EyeMovesAfterBorgTripFromHelmTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var entMan = pair.Server.EntMan;
        var (core, brain, helm) = await SetUp(pair);
        var oldEye = Eye(entMan, core);

        await TakeBorg(pair, core, brain);
        await pair.Server.WaitPost(() =>
        {
            var borg = entMan.GetComponent<StationAiHeldComponent>(brain).CurrentConnectedEntity!.Value;
            entMan.System<AiRemoteControlSystem>().ReturnMindIntoAi(borg);
        });
        await pair.RunTicksSync(10);
        Assert.That(pair.Player!.AttachedEntity, Is.EqualTo(brain), "Precondition: the AI never came back.");
        Assert.That(Eye(entMan, core), Is.Not.EqualTo(oldEye), "Precondition: the trip left the AI its old eye.");

        await CloseHelm(pair, brain, helm);
        await AssertEyeMoves(pair, core, brain);

        await pair.Server.WaitPost(() => pair.Server.PlayerMan.SetAttachedEntity(pair.Player!, null));
        await pair.CleanReturnAsync();
    }

    /// <summary>Nobody flies the ship from a core whose AI is out in a cyborg.</summary>
    [Test]
    public async Task BorgTripLeavesHelmTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var entMan = pair.Server.EntMan;
        var (core, brain, helm) = await SetUp(pair);

        await TakeBorg(pair, core, brain);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<PilotComponent>(brain), Is.False, "The AI still flies the ship from its core.");
            Assert.That(entMan.GetComponent<ShuttleConsoleComponent>(helm).SubscribedPilots, Is.Empty);
            Assert.That(entMan.System<SharedUserInterfaceSystem>().IsUiOpen(helm, ShuttleConsoleUiKey.Key, brain), Is.False,
                "The helm window stayed open on the core.");
        });

        await pair.Server.WaitPost(() => pair.Server.PlayerMan.SetAttachedEntity(pair.Player!, null));
        await pair.CleanReturnAsync();
    }

    /// <summary>An AI whose eye was deleted and replaced while it flew the ship moves the new one afterwards.</summary>
    [Test]
    public async Task EyeReplacedAtHelmMovesTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var entMan = pair.Server.EntMan;
        var (core, brain, helm) = await SetUp(pair);
        var oldEye = Eye(entMan, core);

        await pair.Server.WaitPost(() => entMan.DeleteEntity(oldEye));
        await pair.RunTicksSync(10);
        Assert.That(Eye(entMan, core), Is.Not.EqualTo(oldEye));
        Assert.That(entMan.HasComponent<PilotComponent>(brain), Is.True, "Precondition: the AI left the helm by itself.");

        await CloseHelm(pair, brain, helm);
        await AssertEyeMoves(pair, core, brain);

        await pair.Server.WaitPost(() => pair.Server.PlayerMan.SetAttachedEntity(pair.Player!, null));
        await pair.CleanReturnAsync();
    }

    /// <summary>A player's AI at an open helm on a floor with room for its eye.</summary>
    private static async Task<(EntityUid Core, EntityUid Brain, EntityUid Helm)> SetUp(TestPair pair)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid core = default, brain = default, helm = default;

        await server.WaitAssertion(() =>
        {
            for (var x = 0; x < 10; x++)
                entMan.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);

            brain = WGAiTestHelpers.SpawnAi(entMan, new EntityCoordinates(map.Grid.Owner, new Vector2(0.5f, 0.5f)));
            Assert.That(entMan.System<SharedStationAiSystem>().TryGetCore(brain, out var found), Is.True);
            core = found.Owner;
            entMan.System<PowerReceiverSystem>().SetNeedsPower(core, false);

            helm = entMan.SpawnAttachedTo("ComputerShuttle", new EntityCoordinates(map.Grid.Owner, new Vector2(2.5f, 0.5f)));
            entMan.RemoveComponent<ApcPowerReceiverComponent>(helm);
            entMan.RemoveComponent<AccessReaderComponent>(helm);

            var minds = entMan.System<SharedMindSystem>();
            minds.TransferTo(minds.CreateMind(pair.Player!.UserId), brain);
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<RelayInputMoverComponent>(brain).RelayEntity, Is.EqualTo(Eye(entMan, core)));
            entMan.EnsureComponent<PilotComponent>(brain);
            entMan.System<ShuttleConsoleSystem>().AddPilot(helm, brain, entMan.GetComponent<ShuttleConsoleComponent>(helm));
            entMan.System<SharedUserInterfaceSystem>().OpenUi(helm, ShuttleConsoleUiKey.Key, brain);
        });
        await pair.RunTicksSync(10);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<PilotComponent>(brain), Is.True, "Precondition: the AI doesn't hold the helm.");
            Assert.That(entMan.System<SharedUserInterfaceSystem>().IsUiOpen(helm, ShuttleConsoleUiKey.Key, brain), Is.True,
                "Precondition: the helm window isn't open.");
        });
        return (core, brain, helm);
    }

    private static async Task TakeBorg(TestPair pair, EntityUid core, EntityUid brain)
    {
        var entMan = pair.Server.EntMan;
        EntityUid borg = default;
        await pair.Server.WaitPost(() =>
        {
            borg = entMan.SpawnAttachedTo("WGAiHelmTestBorg", entMan.GetComponent<TransformComponent>(core).Coordinates);
            entMan.System<AiRemoteControlSystem>().AiTakeControl(brain, borg);
        });
        await pair.RunTicksSync(10);
        Assert.That(pair.Player!.AttachedEntity, Is.EqualTo(borg), "Precondition: the AI never reached the cyborg.");
    }

    private static async Task CloseHelm(TestPair pair, EntityUid brain, EntityUid helm)
    {
        await pair.Server.WaitPost(() =>
            pair.Server.EntMan.System<SharedUserInterfaceSystem>().CloseUi(helm, ShuttleConsoleUiKey.Key, brain));
        await pair.RunTicksSync(10);
        Assert.That(pair.Server.EntMan.HasComponent<PilotComponent>(brain), Is.False, "The AI still holds the helm.");
    }

    /// <summary>Holds the key for right on the client and looks where the eye goes on the server.</summary>
    private static async Task AssertEyeMoves(TestPair pair, EntityUid core, EntityUid brain)
    {
        var entMan = pair.Server.EntMan;
        var eye = Eye(entMan, core);
        var transforms = entMan.System<SharedTransformSystem>();
        var before = transforms.GetWorldPosition(eye);

        await SetKey(pair, BoundKeyState.Down);
        await pair.RunSeconds(1);
        await SetKey(pair, BoundKeyState.Up);
        await pair.RunTicksSync(5);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent<RelayInputMoverComponent>(brain, out var relay), Is.True, "The AI moves nothing.");
            Assert.That(relay!.RelayEntity, Is.EqualTo(eye), "The AI moves something other than its eye.");
            Assert.That(entMan.HasComponent<PausedPilotingRelayComponent>(brain), Is.False);
            Assert.That((transforms.GetWorldPosition(eye) - before).Length(), Is.GreaterThan(0.5f), "The eye stays put when its AI moves it.");
        });
    }

    private static EntityUid Eye(IEntityManager entMan, EntityUid core)
    {
        return entMan.GetComponent<StationAiCoreComponent>(core).RemoteEntity!.Value;
    }

    private static async Task SetKey(TestPair pair, BoundKeyState state)
    {
        var client = pair.Client;
        await client.WaitPost(() =>
        {
            var key = EngineKeyFunctions.MoveRight;
            var message = new ClientFullInputCmdMessage(client.Timing.CurTick, client.Timing.TickFraction,
                client.ResolveDependency<IInputManager>().NetworkBindMap.KeyFunctionID(key))
            {
                State = state,
                Coordinates = EntityCoordinates.Invalid,
            };
            client.System<InputSystem>().HandleInputCommand(client.ResolveDependency<IPlayerManager>().LocalSession!, key, message);
        });
    }
}
