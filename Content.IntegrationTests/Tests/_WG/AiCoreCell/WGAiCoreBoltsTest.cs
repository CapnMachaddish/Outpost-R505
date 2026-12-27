#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Cyborgs;
using Content.Server._CorvaxNext.Silicons.Borgs;
using Content.Server._NF.Shipyard.Systems;
using Content.Server._WG.AiCoreCell;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared._WG.AiCoreCell;
using Content.Shared.Actions;
using Content.Shared.Construction.Components;
using Content.Shared.Construction.EntitySystems;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mind;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.AiCoreCell;

/// <summary>An AI holds its core to the floor against wrenches with bolts it switches itself.</summary>
[TestFixture]
[TestOf(typeof(WGAiCoreCellSystem))]
public sealed class WGAiCoreBoltsTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGAiCoreBoltsTestBorg
  components:
  - type: MindContainer
  - type: MobState
  - type: Actions
  - type: AiRemoteController
";

    /// <summary>
    /// A wrench is refused while the bolts are on, stopped when they go on halfway, and works while they are off. They can't go on
    /// while the core is loose, and stay off once it is wrenched down.
    /// </summary>
    [Test]
    public async Task BoltsStopTheWrenchTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var cells = entMan.System<WGAiCoreCellSystem>();
        var anchoring = entMan.System<AnchorableSystem>();
        var map = await pair.CreateTestMap();

        EntityUid brain = default, person = default, wrench = default;
        Entity<WGAiCoreCellComponent> core = default;
        await server.WaitAssertion(() =>
        {
            (brain, core) = SpawnPlayed(entMan, map);
            person = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            entMan.System<SharedGodmodeSystem>().EnableGodmode(person);
            wrench = entMan.SpawnAttachedTo("Wrench", map.GridCoords);
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(person, wrench), Is.True);

            Assert.That(cells.BoltsHold(core), Is.True, "An AI starts with its bolts off.");
            var action = entMan.GetComponent<WGAiCoreBoltsUserComponent>(brain).Action;
            Assert.That(entMan.GetComponent<InstantActionComponent>(action!.Value).Toggled, Is.True, "The action doesn't show that the bolts are on.");
            anchoring.TryToggleAnchor(core, person, wrench);
            Assert.That(Working(entMan, person, core), Is.False, "Somebody works on a core whose bolts are on.");

            Switch(entMan, brain);
            Assert.That(core.Comp.Bolts, Is.False);
            Assert.That(entMan.GetComponent<InstantActionComponent>(action.Value).Toggled, Is.False);
            anchoring.TryToggleAnchor(core, person, wrench);
            Assert.That(Working(entMan, person, core), Is.True, "Nobody can unwrench a core whose bolts are off.");
        });
        await pair.RunSeconds(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(Working(entMan, person, core), Is.True, "Precondition: the core is still being unwrenched.");
            Switch(entMan, brain);
            Assert.That(Working(entMan, person, core), Is.False, "The bolts didn't stop the wrench.");
        });
        await pair.RunSeconds(10);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<TransformComponent>(core).Anchored, Is.True, "The core came loose from its bolts.");
            Switch(entMan, brain);
            anchoring.TryToggleAnchor(core, person, wrench);
        });
        await pair.RunSeconds(12);
        await server.WaitAssertion(() =>
        {
            var xform = entMan.GetComponent<TransformComponent>(core);
            Assert.That(xform.Anchored, Is.False, "The wrench never got the core loose.");
            Assert.That(cells.TrySetBolts(core, true, out var answer), Is.False, "The bolts of a loose core went on.");
            Assert.That(answer.Id, Is.EqualTo("wg-ai-core-bolts-loose"));

            entMan.System<SharedTransformSystem>().AnchorEntity((core.Owner, xform));
            Assert.That(core.Comp!.Bolts, Is.False, "The bolts went on by themselves.");
            Assert.That(cells.TrySetBolts(core, true, out _), Is.True);
            Assert.That(cells.BoltsHold(core), Is.True);

            // Anything but a tool still gets it loose, and the bolts go off.
            entMan.System<SharedTransformSystem>().Unanchor(core);
            Assert.That(core.Comp.Bolts, Is.False);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The bolts hold for an AI whose player is away, and not in a core that nobody is the AI of. A station's core still asks for access.</summary>
    [Test]
    public async Task EmptyCoreLetsGoTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entMan = pair.Server.EntMan;
        var map = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            var cells = entMan.System<WGAiCoreCellSystem>();
            var minds = entMan.System<SharedMindSystem>();
            var brain = WGAiTestHelpers.SpawnAi(entMan, map.GridCoords);
            var core = CoreOf(entMan, brain);
            var person = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            Assert.That(core.Comp.Bolts, Is.True);
            Assert.That(Refused(entMan, core, person), Is.False, "A core nobody is in can't be moved.");

            // A mind without a session is a player who lost their connection.
            EntityUid mind = minds.CreateMind(null, "Testing Designation");
            minds.TransferTo(mind, brain);
            Assert.That(cells.BoltsHold(core), Is.True);
            Assert.That(Refused(entMan, core, person), Is.True, "The core of a disconnected AI can be carried off.");

            minds.TransferTo(mind, null, createGhost: false);
            Assert.That(Refused(entMan, core, person), Is.False, "A core whose player has left for good can't be moved.");
            entMan.DeleteEntity(core);

            var station = CoreOf(entMan, WGAiTestHelpers.SpawnAi(entMan, map.GridCoords, "PlayerStationAiTSFMC"));
            Assert.That(Refused(entMan, station, person), Is.True, "Anybody can carry off a station's empty core.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>An AI out in its cyborg switches the bolts from there, and only while it is there.</summary>
    [Test]
    public async Task CyborgSwitchesTheBoltsTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var entMan = pair.Server.EntMan;
        var map = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            var cells = entMan.System<WGAiCoreCellSystem>();
            var minds = entMan.System<SharedMindSystem>();
            var remotes = entMan.System<AiRemoteControlSystem>();
            var brain = WGAiTestHelpers.SpawnAi(entMan, map.GridCoords);
            var core = CoreOf(entMan, brain);
            var borg = entMan.SpawnAttachedTo("WGAiCoreBoltsTestBorg", map.GridCoords);
            EntityUid mind = minds.CreateMind(pair.Player!.UserId, "Testing Designation");
            minds.TransferTo(mind, brain);
            Assert.That(entMan.HasComponent<WGAiCoreBoltsUserComponent>(borg), Is.False);

            remotes.AiTakeControl(brain, borg);
            Assert.That(entMan.HasComponent<WGAiCoreBoltsUserComponent>(borg), Is.True, "The AI has no action for its bolts in the cyborg.");
            Assert.That(cells.BoltsHold(core), Is.True, "The core let go as its AI went out.");
            Switch(entMan, borg);
            Assert.That(core.Comp.Bolts, Is.False, "The cyborg's action does nothing.");
            Switch(entMan, borg);
            Assert.That(cells.BoltsHold(core), Is.True);

            remotes.ReturnMindIntoAi(borg);
            Assert.That(entMan.HasComponent<WGAiCoreBoltsUserComponent>(borg), Is.False, "The cyborg kept the action.");
            Assert.That(cells.BoltsHold(core), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Without power the bolts stay as they are.</summary>
    [Test]
    public async Task AsleepBoltsStayTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var cells = entMan.System<WGAiCoreCellSystem>();
        var map = await pair.CreateTestMap();

        EntityUid brain = default;
        Entity<WGAiCoreCellComponent> core = default;
        await server.WaitPost(() =>
        {
            (brain, core) = SpawnPlayed(entMan, map);
            entMan.DeleteEntity(cells.CellOf(core)!.Value);
        });
        await pair.RunSeconds(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGAiAsleepComponent>(brain), Is.True, "Precondition: the core has no power.");
            Switch(entMan, brain);
            Assert.That(core.Comp!.Bolts, Is.True, "An AI without power switched its bolts.");
            Assert.That(cells.TrySetBolts(core, false, out var answer), Is.False);
            Assert.That(answer.Id, Is.EqualTo("wg-ai-core-bolts-no-power"));
            Assert.That(cells.BoltsHold(core), Is.True, "The bolts let go without power.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A core on a ship's map starts with its bolts on.</summary>
    [TestCase("WGScarab")]
    [TestCase("Luda")]
    public async Task MappedCoreTest(string vessel)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var maps = entMan.System<SharedMapSystem>();
            maps.CreateMap(out var mapId);
            Assert.That(entMan.System<MapLoaderSystem>().TryLoadGrid(mapId, server.ProtoMan.Index<VesselPrototype>(vessel).ShuttlePath, out var grid), Is.True);
            var core = CoreOn(entMan, grid!.Value.Owner);
            Assert.That(core.Comp.Bolts, Is.True, $"The core of {vessel} starts with its bolts off.");

            var minds = entMan.System<SharedMindSystem>();
            Assert.That(entMan.System<SharedStationAiSystem>().TryGetHeld(new Entity<StationAiCoreComponent?>(core.Owner, null), out var brain), Is.True);
            EntityUid mind = minds.CreateMind(null, "Testing Designation");
            minds.TransferTo(mind, brain);
            Assert.That(entMan.System<WGAiCoreCellSystem>().BoltsHold(core), Is.True);
            maps.DeleteMap(mapId);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A saved ship comes back with the bolts as they were.</summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task SavedShipTest(bool on)
    {
        await using var pair = await PoolManager.GetServerClient();
        var entMan = pair.Server.EntMan;
        var map = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            var shipyard = entMan.System<ShipyardSystem>();
            var core = CoreOf(entMan, WGAiTestHelpers.SpawnAi(entMan, map.GridCoords));
            Assert.That(entMan.System<WGAiCoreCellSystem>().TrySetBolts(core, on, out _), Is.True);
            Assert.That(shipyard.TrySaveShip(map.Grid.Owner, out var copy), Is.True);
            Assert.That(shipyard.TryAddSavedShip(copy!, out var loaded), Is.True);
            Assert.That(CoreOn(entMan, loaded!.Value).Comp.Bolts, Is.EqualTo(on));
            entMan.DeleteEntity(loaded);
        });
        await pair.CleanReturnAsync();
    }

    private static (EntityUid Brain, Entity<WGAiCoreCellComponent> Core) SpawnPlayed(IEntityManager entMan, TestMapData map)
    {
        var brain = WGAiTestHelpers.SpawnAi(entMan, map.GridCoords);
        var minds = entMan.System<SharedMindSystem>();
        EntityUid mind = minds.CreateMind(null, "Testing Designation");
        minds.TransferTo(mind, brain);
        return (brain, CoreOf(entMan, brain));
    }

    private static Entity<WGAiCoreCellComponent> CoreOf(IEntityManager entMan, EntityUid brain)
    {
        var core = entMan.GetComponent<TransformComponent>(brain).ParentUid;
        return (core, entMan.GetComponent<WGAiCoreCellComponent>(core));
    }

    private static Entity<WGAiCoreCellComponent> CoreOn(IEntityManager entMan, EntityUid ship)
    {
        var cores = entMan.AllEntityQueryEnumerator<WGAiCoreCellComponent, TransformComponent>();
        while (cores.MoveNext(out var uid, out var comp, out var xform))
        {
            if (xform.GridUid == ship)
                return (uid, comp);
        }

        Assert.Fail("The ship has no AI core.");
        return default;
    }

    private static void Switch(IEntityManager entMan, EntityUid body)
    {
        entMan.EventBus.RaiseLocalEvent(body, new WGAiCoreBoltsActionEvent());
    }

    private static bool Refused(IEntityManager entMan, EntityUid core, EntityUid person)
    {
        var attempt = new UnanchorAttemptEvent(person, person);
        entMan.EventBus.RaiseLocalEvent(core, attempt);
        return attempt.Cancelled;
    }

    private static bool Working(IEntityManager entMan, EntityUid person, EntityUid core)
    {
        return entMan.TryGetComponent(person, out DoAfterComponent? busy)
            && busy.DoAfters.Values.Any(work => work.Args.Target == core && !work.Cancelled && !work.Completed);
    }
}
