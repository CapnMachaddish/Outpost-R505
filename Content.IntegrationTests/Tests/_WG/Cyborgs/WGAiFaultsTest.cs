#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Pair;
using Content.Server._CorvaxNext.Silicons.Borgs;
using Content.Server._NF.SectorServices;
using Content.Server._NF.Shipyard.Systems;
using Content.Server._NF.ShuttleRecords;
using Content.Server._WG.AiCores;
using Content.Server._WG.Cyborgs;
using Content.Server._WG.ShipAi;
using Content.Server.Power.EntitySystems;
using Content.Server.Roles;
using Content.Server.Shuttles.Components;
using Content.Server.Silicons.Laws;
using Content.Server.Silicons.StationAi;
using Content.Server.Station.Systems;
using Content.Server.SurveillanceCamera;
using Content.Server.Wires;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Drydock;
using Content.Shared._WG.ShipAccess;
using Content.Shared.Actions;
using Content.Shared.Chat;
using Content.Shared.Electrocution;
using Content.Shared.Mind;
using Content.Shared.Silicons.Laws.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.StationAi;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics;

namespace Content.IntegrationTests.Tests._WG.Cyborgs;

/// <summary>What an AI sees and hears on a real ship: one that has moved, is docked to another, or has its wires cut.</summary>
[TestFixture]
public sealed class WGAiFaultsTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGAiFaultsTestBorg
  components:
  - type: MindContainer
  - type: MobState
  - type: Actions
  - type: AiRemoteController
  - type: SiliconLawBound
  - type: SiliconLawProvider
    laws: Crewsimov
    subverted: true
";

    /// <summary>The check by range alone works on a ship away from the middle of its map and turned.</summary>
    [Test]
    public async Task MovedShipCameraRangeTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entMan = pair.Server.EntMan;
        var map = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            Floor(entMan, map, 40);
            var brain = WGAiTestHelpers.SpawnAi(entMan, At(map, 0.5f));
            var transforms = entMan.System<SharedTransformSystem>();
            transforms.SetWorldPosition(map.Grid.Owner, new Vector2(500f, -300f));
            transforms.SetWorldRotation(map.Grid.Owner, Angle.FromDegrees(90));

            Assert.That(Sees(entMan, map, brain, 5, true), Is.True, "An AI's cameras don't reach a machine beside them on a moved ship.");
            Assert.That(Sees(entMan, map, brain, 30, true), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The walls of a ship alongside hide what is behind them.</summary>
    [Test]
    public async Task OtherShipsWallsBlockSightTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entMan = pair.Server.EntMan;
        var map = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            var maps = entMan.System<SharedMapSystem>();
            var brain = WGAiTestHelpers.SpawnAi(entMan, At(map, 0.5f));
            Assert.That(Sees(entMan, map, brain, 5), Is.True, "Precondition: nothing is in the way.");

            var other = maps.CreateGridEntity(map.MapId);
            var transforms = entMan.System<SharedTransformSystem>();
            transforms.SetWorldPosition(other.Owner, transforms.GetWorldPosition(map.Grid.Owner) + new Vector2(3f, 0f));
            for (var y = -2; y <= 2; y++)
            {
                maps.SetTile(other.Owner, other.Comp, new Vector2i(0, y), map.Tile.Tile);
                entMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(other.Owner, new Vector2(0.5f, y + 0.5f)));
            }

            Assert.That(Sees(entMan, map, brain, 5), Is.False, "An AI sees through the walls of a docked ship.");
            Assert.That(Sees(entMan, map, brain, 2), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A hologram works what it sees, and View Alarm says why it stays put.</summary>
    [Test]
    public async Task HologramReachTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entMan = pair.Server.EntMan;
        var map = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            Floor(entMan, map, 50);
            var stationAi = entMan.System<SharedStationAiSystem>();
            var alarms = entMan.System<WGAiAlarmSystem>();
            var brain = WGAiTestHelpers.SpawnAi(entMan, At(map, 0.5f));
            Assert.That(alarms.WhyNoView(brain).Id, Is.EqualTo("wg-ai-alarm-no-view-unplaced"));
            Assert.That(stationAi.TryGetCore(brain, out var core), Is.True);
            entMan.System<SharedTransformSystem>().SetCoordinates(core.Comp!.RemoteEntity!.Value, At(map, 22.5f));
            Assert.That(Sees(entMan, map, brain, 37), Is.False);

            stationAi.SwitchRemoteEntityMode(core, false);
            Assert.That(Sees(entMan, map, brain, 37), Is.True, "A hologram can't click what it sees fifteen tiles off.");
            Assert.That(Sees(entMan, map, brain, 37, true), Is.True);
            Assert.That(Sees(entMan, map, brain, 46), Is.False, "A hologram clicks farther than it sees.");
            Assert.That(alarms.WhyNoView(brain).Id, Is.EqualTo("wg-ai-alarm-no-view-holopad"));

            // Asked of many tiles at once, the far search is made once and says the same.
            stationAi.WGAskMany(() =>
            {
                foreach (var x in new[] { 5, 30, 37, 41, 46 })
                    Assert.That(Sees(entMan, map, brain, x), Is.EqualTo(x < 46), $"The shared search is wrong about tile {x}.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The window of a machine that only a hologram reaches stays open.</summary>
    [Test]
    public async Task HologramKeepsFarWindowTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var ui = entMan.System<SharedUserInterfaceSystem>();

        EntityUid brain = default, console = default;
        await server.WaitAssertion(() =>
        {
            Floor(entMan, map, 50);
            var stationAi = entMan.System<SharedStationAiSystem>();
            brain = WGAiTestHelpers.SpawnAi(entMan, At(map, 0.5f));
            console = entMan.SpawnAttachedTo("WGComputerMobileDrydock", At(map, 37.5f));
            Assert.That(stationAi.TryGetCore(brain, out var core), Is.True);
            entMan.System<SharedTransformSystem>().SetCoordinates(core.Comp!.RemoteEntity!.Value, At(map, 22.5f));
            stationAi.SwitchRemoteEntityMode(core, false);
            ui.OpenUi(console, WGDrydockConsoleUiKey.Key, brain);
            Assert.That(ui.IsUiOpen(console, WGDrydockConsoleUiKey.Key, brain), Is.True, "A hologram can't open a machine it sees.");
        });

        // Open windows are checked every fifth tick.
        await server.WaitRunTicks(15);
        await server.WaitAssertion(() => Assert.That(ui.IsUiOpen(console, WGDrydockConsoleUiKey.Key, brain), Is.True,
            "The window of a machine fifteen tiles from the hologram closed by itself."));

        await pair.CleanReturnAsync();
    }

    /// <summary>A camera with its AI wire cut stays dark when its power comes back, until the wire is mended.</summary>
    [Test]
    public async Task CutCameraWireOutlastsPowerTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entMan = pair.Server.EntMan;
        var map = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            var cameras = entMan.System<SurveillanceCameraSystem>();
            var camera = entMan.SpawnAttachedTo("SurveillanceCameraGeneral", map.GridCoords);
            var sight = entMan.GetComponent<StationAiVisionComponent>(camera);
            var wire = entMan.GetComponent<WiresComponent>(camera).WiresList.Single(entry => entry.Action is AiVisionWireAction);

            cameras.SetActive(camera, true);
            Assert.That(sight.Enabled, Is.True);
            Assert.That(wire.Action!.Cut(camera, wire), Is.True);
            wire.IsCut = true;
            cameras.SetActive(camera, false);
            cameras.SetActive(camera, true);
            Assert.That(sight.Enabled, Is.False, "Power coming back mended a cut camera wire.");

            Assert.That(wire.Action.Mend(camera, wire), Is.True);
            wire.IsCut = false;
            Assert.That(sight.Enabled, Is.True);

            cameras.SetActive(camera, false);
            Assert.That(wire.Action.Cut(camera, wire), Is.True, "The wire of a camera without power can't be cut.");
            Assert.That(wire.Action.Mend(camera, wire), Is.True);
            Assert.That(sight.Enabled, Is.False, "Mending the wire lit up a camera without power.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An AI is told of a cut wire aboard.</summary>
    [Test]
    public async Task CutWireReachesTheAiTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var chat = pair.Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
        int Told() => chat.History.Count(entry => entry.Msg.Channel == ChatChannel.Notifications);

        await server.WaitPost(() =>
            server.PlayerMan.SetAttachedEntity(pair.Player!, WGAiTestHelpers.SpawnAi(entMan, map.GridCoords)));
        await pair.RunTicksSync(10);

        var before = 0;
        await pair.Client.WaitPost(() => before = Told());
        await server.WaitPost(() =>
        {
            var camera = entMan.SpawnAttachedTo("SurveillanceCameraGeneral", map.GridCoords);
            var sight = (camera, entMan.GetComponent<StationAiVisionComponent>(camera));
            var stationAi = entMan.System<SharedStationAiSystem>();
            stationAi.SetVisionEnabled(sight, true);
            stationAi.SetVisionEnabled(sight, false, announce: true);
        });
        await pair.RunTicksSync(10);
        await pair.Client.WaitAssertion(() => Assert.That(Told(), Is.EqualTo(before + 1), "The AI never hears that a wire was cut."));

        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, null));
        await pair.CleanReturnAsync();
    }

    /// <summary>A door buzzes for a second before it is live. Switching the shock off or cutting the AI wire in that second stops it.</summary>
    [Test]
    public async Task ShockWarnsFirstTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid brain = default, door = default;
        await server.WaitPost(() =>
        {
            Floor(entMan, map, 2);
            brain = WGAiTestHelpers.SpawnAi(entMan, At(map, 0.5f));
            door = entMan.SpawnAttachedTo("AirlockShuttle", At(map, 1.5f));
            entMan.System<PowerReceiverSystem>().SetNeedsPower(door, false);
        });
        await server.WaitRunTicks(60);

        void Shock(bool on) => entMan.EventBus.RaiseEvent(EventSource.Local, new StationAiRadialMessage
        {
            Event = new StationAiElectrifiedEvent { Electrified = on },
            Actor = brain,
            Entity = entMan.GetNetEntity(door),
            UiKey = AiUi.Key,
        });

        bool Live() => entMan.GetComponent<ElectrifiedComponent>(door).Enabled;

        await server.WaitAssertion(() =>
        {
            Shock(true);
            Assert.That(Live(), Is.False, "The door was live without a warning.");
            Assert.That(entMan.HasComponent<WGAiShockWarningComponent>(door), Is.True);
        });
        await pair.RunSeconds(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(Live(), Is.True, "The shock never came.");
            Shock(false);
            Assert.That(Live(), Is.False, "Switching the shock off has to be instant.");

            Shock(true);
            Shock(false);
            Assert.That(entMan.HasComponent<WGAiShockWarningComponent>(door), Is.False);
        });
        await pair.RunSeconds(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(Live(), Is.False, "The shock came though the AI had switched it off.");

            Shock(true);
            entMan.System<SharedStationAiSystem>().SetWhitelistEnabled((door, entMan.GetComponent<StationAiWhitelistComponent>(door)), false);
        });
        await pair.RunSeconds(2);
        await server.WaitAssertion(() => Assert.That(Live(), Is.False, "The shock came past a cut AI wire."));

        await pair.CleanReturnAsync();
    }

    /// <summary>A ship's AI works its tractor beam console.</summary>
    [Test]
    public async Task TractorBeamTakesAisTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entMan = pair.Server.EntMan;
        var map = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            var console = entMan.SpawnAttachedTo("WGComputerTractorBeam", map.GridCoords);
            Assert.That(entMan.HasComponent<StationAiWhitelistComponent>(console), Is.True);
            Assert.That(entMan.GetComponent<WiresComponent>(console).WiresList.Any(entry => entry.Action is AiInteractWireAction), Is.True,
                "A crew can't cut its AI off from the tractor beam.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A trip to a cyborg and back neither gives an AI the subverted role for the cyborg's sake nor takes its own away
    /// and adds it again.
    /// </summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task SubvertedRoleFollowsTheAiTest(bool subverted)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var (brain, borg, mind) = await AiWithCyborg(pair, map, subverted, true);
        EntityUid? Role() => SubvertedRole(entMan, mind);

        await server.WaitAssertion(() =>
        {
            var role = Role();
            Assert.That(role != null, Is.EqualTo(subverted));

            entMan.System<AiRemoteControlSystem>().AiTakeControl(brain, borg);
            Assert.That(entMan.GetComponent<MindComponent>(mind).OwnedEntity, Is.EqualTo(borg), "The AI never reached the cyborg.");
            Assert.That(Role(), Is.EqualTo(role), "Going out to the cyborg changed the role.");

            entMan.System<AiRemoteControlSystem>().ReturnMindIntoAi(borg);
            Assert.That(entMan.GetComponent<MindComponent>(mind).OwnedEntity, Is.EqualTo(brain), "The AI never got back to its core.");
            Assert.That(Role(), Is.EqualTo(role), "Coming back to the core changed the role.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An ion storm on the cyborg an AI is out in gives the role until the AI is back in its core.</summary>
    [Test]
    public async Task StormOnTheCyborgStaysThereTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var (brain, borg, mind) = await AiWithCyborg(pair, map, false, false);

        await server.WaitAssertion(() =>
        {
            var remotes = entMan.System<AiRemoteControlSystem>();
            remotes.AiTakeControl(brain, borg);
            var storm = new IonStormLawsEvent(entMan.System<SiliconLawSystem>().GetLawset("Crewsimov"));
            entMan.EventBus.RaiseLocalEvent(borg, ref storm);
            Assert.That(SubvertedRole(entMan, mind), Is.Not.Null, "Staff aren't told that the player follows an ion storm's laws.");

            remotes.ReturnMindIntoAi(borg);
            Assert.That(entMan.GetComponent<MindComponent>(mind).OwnedEntity, Is.EqualTo(brain));
            Assert.That(SubvertedRole(entMan, mind), Is.Null, "The AI brought the cyborg's role back to its core.");

            remotes.AiTakeControl(brain, borg);
            Assert.That(SubvertedRole(entMan, mind), Is.Null, "The cyborg takes over the AI's laws, and those are its own.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A subverted AI that loses its core while it is out keeps the role in the cyborg, and not in what it is after that.</summary>
    [Test]
    public async Task CorelessAiLeavesTheRoleTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var (brain, borg, mind) = await AiWithCyborg(pair, map, true, false);

        await server.WaitAssertion(() =>
        {
            entMan.System<AiRemoteControlSystem>().AiTakeControl(brain, borg);
            entMan.System<WGAiCoreLossSystem>().LetGo(brain);
            Assert.That(entMan.GetComponent<MindComponent>(mind).OwnedEntity, Is.EqualTo(borg));
            Assert.That(SubvertedRole(entMan, mind), Is.Not.Null, "The cyborg still follows the AI's laws.");

            entMan.System<SharedMindSystem>().TransferTo(mind, entMan.SpawnAttachedTo("MobHuman", At(map, 1.5f)));
            Assert.That(SubvertedRole(entMan, mind), Is.Null, "A person carries a silicon's role.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Whichever of an AI's core, brain and driven cyborg is renamed, all of them and its eye take the name.</summary>
    [Test]
    public async Task AiKeepsOneNameTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var meta = entMan.System<MetaDataSystem>();
        var stationAi = entMan.System<SharedStationAiSystem>();
        var minds = entMan.System<SharedMindSystem>();

        await server.WaitAssertion(() =>
        {
            Floor(entMan, map, 3);
            var brain = WGAiTestHelpers.SpawnAi(entMan, At(map, 0.5f));
            var borg = entMan.SpawnAttachedTo("WGAiFaultsTestBorg", At(map, 2.5f));
            EntityUid mind = minds.CreateMind(pair.Player!.UserId, "Testing Designation");
            minds.TransferTo(mind, brain);
            Assert.That(stationAi.TryGetCore(brain, out var core), Is.True);

            string Name(EntityUid uid) => entMan.GetComponent<MetaDataComponent>(uid).EntityName;

            void AssertName(string name)
            {
                Assert.That(Name(brain), Is.EqualTo(name), "The brain, which is who speaks, has another name.");
                Assert.That(Name(core.Owner), Is.EqualTo(name), "The core has another name.");
                Assert.That(Name(core.Comp!.RemoteEntity!.Value), Is.EqualTo(name), "The eye has another name.");
                Assert.That(entMan.GetComponent<MindComponent>(mind).CharacterName, Is.EqualTo(name));
            }

            meta.SetEntityName(core.Owner, "Core Name");
            AssertName("Core Name");
            meta.SetEntityName(brain, "Brain Name");
            AssertName("Brain Name");

            var own = Name(borg);
            entMan.System<AiRemoteControlSystem>().AiTakeControl(brain, borg);
            Assert.That(Name(borg), Is.EqualTo(own), "A cyborg lost its name to the AI that took it over.");
            meta.SetEntityName(core.Owner, "Out And About");
            AssertName("Out And About");
            Assert.That(Name(borg), Is.EqualTo("Out And About"));
            meta.SetEntityName(borg, "Borg Name");
            AssertName("Borg Name");

            // Once the AI is back, the cyborg is only a cyborg.
            entMan.System<AiRemoteControlSystem>().ReturnMindIntoAi(borg);
            meta.SetEntityName(borg, "Spare Body");
            AssertName("Borg Name");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A ship without a station takes its new name on its deeds and record too.</summary>
    [Test]
    public async Task RenameWithoutStationTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var ship = map.Grid.Owner;
        var (brain, _, _) = await AiWithCyborg(pair, map, false, false);

        await server.WaitAssertion(() =>
        {
            // Deeds write a sector shuttle record; the host component gives it somewhere to go.
            entMan.EnsureComponent<StationSectorServiceHostComponent>(entMan.Spawn());
            entMan.EnsureComponent<ShuttleComponent>(ship);
            var card = entMan.SpawnAttachedTo("PassengerIDCard", At(map, 1.5f));
            Assert.That(entMan.System<ShipyardSystem>().TryAssignDeed(ship, card, pair.Player!, null, "First Name"), Is.True);
            entMan.EnsureComponent<WGShipAccessComponent>(ship).OwnerUsers.Add(pair.Player!.UserId);
            Assert.That(entMan.System<StationSystem>().GetOwningStation(ship), Is.Null, "Precondition: the ship has no station.");

            Assert.That(entMan.System<WGAiShipNameSystem>().TryRename(brain, "Second Name", out var answer), Is.True, answer);
            Assert.That(answer, Does.Contain("Second Name"));
            Assert.That(entMan.GetComponent<MetaDataComponent>(ship).EntityName, Does.StartWith("Second Name"));
            Assert.That(entMan.GetComponent<ShuttleDeedComponent>(ship).ShuttleName, Is.EqualTo("Second Name"));
            Assert.That(entMan.GetComponent<ShuttleDeedComponent>(card).ShuttleName, Is.EqualTo("Second Name"));
            Assert.That(entMan.System<ShuttleRecordsSystem>().TryGetRecord(entMan.GetNetEntity(ship), out var record), Is.True);
            Assert.That(record!.Name, Is.EqualTo("Second Name"));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An AI that came by a ghost role doesn't own the ship it is in.</summary>
    [Test]
    public async Task GhostRoleAiTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entMan = pair.Server.EntMan;
        var map = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            var before = entMan.GetComponent<MetaDataComponent>(map.Grid.Owner).EntityName;
            var brain = WGAiTestHelpers.SpawnAi(entMan, map.GridCoords);
            Assert.That(entMan.System<WGAiShipNameSystem>().TryRename(brain, "Mine Now", out _), Is.False, "An AI renamed a ship it doesn't own.");
            Assert.That(entMan.GetComponent<MetaDataComponent>(map.Grid.Owner).EntityName, Is.EqualTo(before));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The pair's player as an AI with a cyborg beside its core, each subverted or not.</summary>
    private static async Task<(EntityUid Brain, EntityUid Borg, EntityUid Mind)> AiWithCyborg(TestPair pair, TestMapData map, bool ai, bool cyborg)
    {
        var entMan = pair.Server.EntMan;
        var minds = entMan.System<SharedMindSystem>();
        EntityUid brain = default, borg = default, mind = default;
        await pair.Server.WaitPost(() =>
        {
            Floor(entMan, map, 3);
            brain = WGAiTestHelpers.SpawnAi(entMan, At(map, 0.5f));
            borg = entMan.SpawnAttachedTo("WGAiFaultsTestBorg", At(map, 2.5f));
#pragma warning disable RA0002 // An ion storm would do this.
            entMan.GetComponent<SiliconLawProviderComponent>(brain).Subverted = ai;
            entMan.GetComponent<SiliconLawProviderComponent>(borg).Subverted = cyborg;
#pragma warning restore RA0002
            mind = minds.CreateMind(pair.Player!.UserId, "Testing Designation");
            minds.TransferTo(mind, brain);
        });
        await pair.RunTicksSync(5);
        return (brain, borg, mind);
    }

    private static EntityUid? SubvertedRole(IEntityManager entMan, EntityUid mind)
    {
        return entMan.GetComponent<MindComponent>(mind).MindRoles
            .Where(role => entMan.HasComponent<SubvertedSiliconRoleComponent>(role))
            .Select(role => (EntityUid?) role)
            .SingleOrDefault();
    }

    private static bool Sees(IEntityManager entMan, TestMapData map, EntityUid ai, int x, bool fastPath = false)
    {
        var grid = map.Grid.Owner;
        return entMan.System<SharedStationAiSystem>().WGSees(ai,
            (grid, entMan.GetComponent<BroadphaseComponent>(grid), entMan.GetComponent<MapGridComponent>(grid)),
            new Vector2i(x, 0),
            fastPath);
    }

    private static EntityCoordinates At(TestMapData map, float x) => new(map.Grid.Owner, new Vector2(x, 0.5f));

    private static void Floor(IEntityManager entMan, TestMapData map, int length)
    {
        for (var x = 0; x < length; x++)
        {
            entMan.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);
        }
    }
}
