#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.AiCoreCell;
using Content.Client._WG.Cyborgs;
using Content.Client.Verbs;
using Content.IntegrationTests.Tests._WG.Cyborgs;
using Content.IntegrationTests.Tests._WG.ShipAccess;
using Content.Server._CorvaxNext.Silicons.Borgs;
using Content.Server._NF.Shipyard.Systems;
using Content.Server._WG.AiCoreCell;
using Content.Server._WG.ShipAi;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.Radio;
using Content.Server.Speech;
using Content.Shared._WG.AiCoreCell;
using Content.Shared._WG.ShipAccess;
using Content.Shared._WG.ShipAi;
using Content.Shared.ActionBlocker;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Construction.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Emp;
using Content.Shared.Mind;
using Content.Shared.Radio;
using Content.Shared.Silicons.StationAi;
using Content.Shared.StationRecords;
using Content.Shared.Verbs;
using Content.Shared.Wires;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.AiCoreCell;

/// <summary>An AI core runs from its grid or its cell, puts its AI to sleep without either, and can be moved with a warning.</summary>
[TestFixture]
[TestOf(typeof(WGAiCoreCellSystem))]
public sealed class WGAiCoreCellTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGAiCoreCellTestBorg
  components:
  - type: MindContainer
  - type: MobState
  - type: Actions
  - type: AiRemoteController
";

    /// <summary>Every core starts with a full cell that runs it for about half an hour, and one that was taken out isn't made anew.</summary>
    [TestCase("PlayerStationAiVessel")]
    [TestCase("PlayerStationAiTSFMC")]
    [TestCase("PlayerStationAiPDV")]
    [TestCase("WGShipAiCoreTSFMC")]
    public async Task StartsOnItsCellTest(string proto)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var cells = entMan.System<WGAiCoreCellSystem>();
        var map = await pair.CreateTestMap();

        EntityUid brain = default, core = default;
        var before = 0f;
        await server.WaitAssertion(() =>
        {
            brain = WGAiTestHelpers.SpawnAi(entMan, map.GridCoords, proto);
            core = entMan.GetComponent<TransformComponent>(brain).ParentUid;
            var cell = cells.CellOf(core);
            Assert.That(cell, Is.Not.Null, $"{proto} came without a cell.");
            before = cell!.Value.Comp.CurrentCharge;
            Assert.That(before, Is.EqualTo(cell.Value.Comp.MaxCharge).Within(1f));
            Assert.That(before / server.CfgMan.GetCVar(AiCoreCellCVars.Drain) / 60f, Is.EqualTo(30f).Within(5f), "The first cell should last about half an hour.");
        });
        await pair.RunSeconds(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<ApcPowerReceiverComponent>(core).Powered, Is.True, $"{proto} doesn't run on its cell.");
            Assert.That(entMan.HasComponent<WGAiAsleepComponent>(brain), Is.False);
            Assert.That(entMan.System<SharedStationAiSystem>().WGLooksFromCore(brain), Is.False);
            Assert.That(cells.CellOf(core)!.Value.Comp.CurrentCharge, Is.LessThan(before), "The cell isn't used.");
            entMan.DeleteEntity(cells.CellOf(core)!.Value);
        });
        await pair.RunSeconds(3);
        await server.WaitAssertion(() => Assert.That(cells.CellOf(core), Is.Null, "A core made itself a new cell."));

        await pair.CleanReturnAsync();
    }

    /// <summary>Without charge the AI sleeps: no eye, no radio, a few words. A fresh cell wakes it, and the client shows the dark screen meanwhile.</summary>
    [Test]
    public async Task EmptyCoreSleepsTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var cells = entMan.System<WGAiCoreCellSystem>();
        var stationAi = entMan.System<SharedStationAiSystem>();
        var map = await pair.CreateTestMap();

        EntityUid brain = default, core = default;
        await server.WaitPost(() =>
        {
            brain = WGAiTestHelpers.SpawnAi(entMan, map.GridCoords);
            core = entMan.GetComponent<TransformComponent>(brain).ParentUid;
            server.PlayerMan.SetAttachedEntity(pair.Player!, brain);
        });
        await pair.RunSeconds(2);
        await AssertCovered(pair, false);

        await server.WaitPost(() => entMan.System<BatterySystem>().SetCharge(cells.CellOf(core)!.Value, 0.1f));
        await pair.RunSeconds(4);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGAiAsleepComponent>(brain), Is.True, "An AI without power is awake.");
            Assert.That(entMan.EntityExists(brain), Is.True, "An AI without power died.");
            Assert.That(stationAi.WGLooksFromCore(brain), Is.True, "An AI without power still has its eye.");
            Assert.That(entMan.GetComponent<EyeComponent>(brain).PvsScale, Is.LessThan(0.2f), "An AI that sleeps is still sent what is round it.");

            var speech = new AccentGetEvent(brain, "Help me I have no power in here at all");
            entMan.EventBus.RaiseLocalEvent(brain, speech);
            Assert.That(speech.Message, Is.EqualTo("Help me I have no..."));

            var channel = server.ProtoMan.Index<RadioChannelPrototype>("Common");
            var send = new RadioSendAttemptEvent(channel, brain, channel.Frequency);
            entMan.EventBus.RaiseLocalEvent(brain, ref send);
            Assert.That(send.Cancelled, Is.True, "An AI without power uses its radio.");
            Assert.That(WGAiTestHelpers.LeaveVerb(entMan, core, brain), Is.Not.Null, "An AI without power is stuck in its core.");
        });
        await AssertCovered(pair, true);

        // The menu finds the core under the middle of the dark screen.
        var clientCore = pair.ToClientUid(core);
        await pair.Client.WaitAssertion(() =>
        {
            var clientMan = pair.Client.EntMan;
            var place = clientMan.System<SharedTransformSystem>().GetMapCoordinates(clientCore);
            clientMan.System<SharedEyeSystem>().FrameUpdate(0.01f);
            var eye = clientMan.GetComponent<EyeComponent>(pair.Client.AttachedEntity!.Value).Eye;
            Assert.That(eye.Position.MapId, Is.EqualTo(place.MapId));
            Assert.That((eye.Position.Position - place.Position).Length(), Is.LessThan(0.3f), "The core isn't in the middle of the screen.");
        });

        await server.WaitAssertion(() =>
        {
            var slot = entMan.System<SharedContainerSystem>().GetContainer(core, WGAiCoreCellComponent.Slot);
            entMan.DeleteEntity(cells.CellOf(core)!.Value);
            var fresh = entMan.SpawnAttachedTo("PowerCellHyper", map.GridCoords);
            Assert.That(entMan.System<SharedContainerSystem>().Insert(fresh, slot), Is.True, "A core takes no other cell.");
        });
        await pair.RunSeconds(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGAiAsleepComponent>(brain), Is.False, "A fresh cell didn't wake the AI.");
            Assert.That(stationAi.TryGetCore(brain, out _), Is.True, "The AI woke without an eye.");
            Assert.That(entMan.GetComponent<EyeComponent>(brain).PvsScale, Is.EqualTo(1f));
        });
        await AssertCovered(pair, false);

        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, null));
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// An AI that sleeps or whose core is loose gets the core from a right-click in the middle of its screen, with Leave Core and
    /// nothing to work it by. This goes the client's way: its menu, the server's answer, and the entry it picks.
    /// </summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task MenuOffersTheWayOutTest(bool asleep)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid brain = default, core = default;
        await server.WaitPost(() =>
        {
            brain = WGAiTestHelpers.SpawnAi(entMan, map.GridCoords);
            core = entMan.GetComponent<TransformComponent>(brain).ParentUid;
            server.PlayerMan.SetAttachedEntity(pair.Player!, brain);
        });
        await pair.RunSeconds(2);
        await server.WaitPost(() =>
        {
            if (asleep)
                entMan.System<BatterySystem>().SetCharge(entMan.System<WGAiCoreCellSystem>().CellOf(core)!.Value, 0.1f);
            else
                entMan.System<SharedTransformSystem>().Unanchor(core);
        });
        await pair.RunSeconds(4);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGAiAsleepComponent>(brain), Is.EqualTo(asleep));
            Assert.That(entMan.System<SharedStationAiSystem>().WGLooksFromCore(brain), Is.True);
            Assert.That(entMan.System<ActionBlockerSystem>().CanInteract(brain, core), Is.False, "The AI can work its own core.");
        });

        var listed = await WGAiTestHelpers.RightClickMiddle(pair);
        Assert.That(listed, Does.Contain(pair.ToClientUid(core)), "The right-click that the screen asks for finds no core.");

        // Everything but looking, pointing and what staff get.
        var types = new List<Type>
        {
            typeof(InteractionVerb), typeof(UtilityVerb), typeof(InnateVerb), typeof(AlternativeVerb), typeof(ActivationVerb), typeof(EquipmentVerb),
        };
        var verbs = client.EntMan.System<VerbSystem>();
        var target = entMan.GetNetEntity(core);
        var offered = new List<Verb>();
        void OnReply(VerbsResponseEvent reply)
        {
            if (reply.Entity == target && reply.Verbs != null)
                offered.AddRange(reply.Verbs);
        }

        await client.WaitPost(() =>
        {
            verbs.OnVerbsResponse += OnReply;
            offered.AddRange(verbs.GetVerbs(target, client.AttachedEntity!.Value, types, out _));
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            verbs.OnVerbsResponse -= OnReply;
            Assert.That(offered.Select(verb => verb.Text).Distinct(), Is.EqualTo(new[] { Loc.GetString("wg-ai-core-leave-title") }));
            verbs.ExecuteVerb(target, offered[0]);
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => Assert.That(
            client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.OfType<WGAiLeaveWindow>().Any(window => window.IsOpen),
            Is.True,
            "Leave Core asks nothing."));

        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, null));
        await pair.CleanReturnAsync();
    }

    /// <summary>On a live grid the core's cell charges and doesn't drain. Unwrenched, the core goes over to its cell without a break.</summary>
    [Test]
    public async Task GridChargesTheCellTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var cells = entMan.System<WGAiCoreCellSystem>();
        var map = await pair.CreateTestMap();

        EntityUid brain = default, core = default;
        await server.WaitPost(() =>
        {
            Floor(entMan, map.Grid, map, 4);
            brain = WGAiTestHelpers.SpawnAi(entMan, At(map.Grid.Owner, 0.5f));
            core = entMan.GetComponent<TransformComponent>(brain).ParentUid;
            entMan.SpawnAttachedTo("CableApcExtension", At(map.Grid.Owner, 2.5f));
            var apc = entMan.SpawnAttachedTo("APCBasic", At(map.Grid.Owner, 2.5f));
            entMan.System<BatterySystem>().SetCharge(apc, 50000f);
            entMan.System<BatterySystem>().SetCharge(cells.CellOf(core)!.Value, 100f);
        });
        await pair.RunSeconds(8);

        var charge = 0f;
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<ApcPowerReceiverComponent>(core).Provider, Is.Not.Null, "The core isn't on the grid's cables.");
            charge = cells.CellOf(core)!.Value.Comp.CurrentCharge;
            Assert.That(charge, Is.GreaterThan(100f), "A powered core doesn't charge its cell.");
            entMan.System<SharedTransformSystem>().Unanchor(core);
        });
        for (var i = 0; i < 6; i++)
        {
            await pair.RunSeconds(0.5f);
            await server.WaitAssertion(() => Assert.That(entMan.HasComponent<WGAiAsleepComponent>(brain), Is.False, "The AI fell asleep as its core was unwrenched."));
        }

        await server.WaitAssertion(() =>
            Assert.That(cells.CellOf(core)!.Value.Comp.CurrentCharge, Is.LessThan(charge), "A loose core still runs from the grid."));
        await pair.CleanReturnAsync();
    }

    /// <summary>The cell can only be swapped with the panel open.</summary>
    [Test]
    public async Task PanelGuardsTheCellTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entMan = pair.Server.EntMan;
        var map = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            var slots = entMan.System<ItemSlotsSystem>();
            var wires = entMan.System<SharedWiresSystem>();
            var core = entMan.GetComponent<TransformComponent>(WGAiTestHelpers.SpawnAi(entMan, map.GridCoords)).ParentUid;
            var panel = entMan.GetComponent<WiresPanelComponent>(core);
            var person = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);

            Assert.That(slots.TryEject(core, WGAiCoreCellComponent.Slot, person, out _), Is.False, "The cell comes out of a shut core.");
            Assert.That(wires.TogglePanel(core, panel, true), Is.True);
            Assert.That(slots.TryEject(core, WGAiCoreCellComponent.Slot, person, out var old), Is.True, "The cell stays in an open core.");
            Assert.That(slots.TryInsert(core, WGAiCoreCellComponent.Slot, old!.Value, person), Is.True);
            Assert.That(wires.TogglePanel(core, panel, false), Is.True);
            Assert.That(slots.TryEject(core, WGAiCoreCellComponent.Slot, person, out _), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>With nobody in it a wrench loosens every core, in ten seconds. One of a faction's station takes that faction's access.</summary>
    [TestCase("PlayerStationAiVessel", null)]
    [TestCase("WGShipAiCoreTSFMC", null)]
    [TestCase("PlayerStationAiTSFMC", "Tsfmc")]
    [TestCase("PlayerStationAiPDV", "PDV")]
    [TestCase("PlayerStationAiSecurity", "Security")]
    public async Task UnwrenchingTest(string proto, string? access)
    {
        await using var pair = await PoolManager.GetServerClient();
        var entMan = pair.Server.EntMan;
        var map = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            var core = entMan.GetComponent<TransformComponent>(WGAiTestHelpers.SpawnAi(entMan, map.GridCoords, proto)).ParentUid;
            var bolts = entMan.GetComponent<AnchorableComponent>(core);
            Assert.That(bolts.Flags, Is.EqualTo(AnchorableFlags.Anchorable | AnchorableFlags.Unanchorable), $"A wrench does nothing to {proto}.");

            var person = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var attempt = new UnanchorAttemptEvent(person, person);
            entMan.EventBus.RaiseLocalEvent(core, attempt);
            Assert.That(attempt.Cancelled, Is.EqualTo(access != null), $"{proto} minds the wrong people.");
            if (access != null)
            {
                entMan.System<SharedAccessSystem>().TrySetTags(person, new ProtoId<Content.Shared.Access.AccessLevelPrototype>[] { access }, entMan.EnsureComponent<AccessComponent>(person));
                attempt = new UnanchorAttemptEvent(person, person);
                entMan.EventBus.RaiseLocalEvent(core, attempt);
                Assert.That(attempt.Cancelled, Is.False, $"{proto} can't be moved by its own people.");
            }

            Assert.That(bolts.Delay + attempt.Delay, Is.EqualTo(10f).Within(0.1f));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A core carried off to another ship keeps the deed of its own, owns nothing where it is, and has everything back at home.</summary>
    [Test]
    public async Task CarriedOffDeedTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var transforms = entMan.System<SharedTransformSystem>();
            var access = entMan.System<WGShipAccessSystem>();
            var deeds = entMan.System<WGAiDeedSystem>();
            var names = entMan.System<WGAiShipNameSystem>();
            var stationAi = entMan.System<SharedStationAiSystem>();
            var home = map.Grid.Owner;
            var brain = WGAiTestHelpers.SpawnAi(entMan, map.GridCoords);
            var core = entMan.GetComponent<TransformComponent>(brain).ParentUid;
            Assert.That(entMan.System<WGAiDeedServerSystem>().TryIssue(brain, out var card), Is.True);
            if (entMan.GetComponent<StationRecordKeyStorageComponent>(card).Key == null)
                entMan.System<StationRecordKeyStorageSystem>().AssignKey(card, new StationRecordKey(78, map.MapUid));
            ShipAccessTest.GiveDeed(entMan, card, home);
            entMan.EnsureComponent<WGShipAccessComponent>(home);
            Assert.That(access.IsOwner(brain, home), Is.True, "Precondition: the AI owns its ship.");

            var other = entMan.System<SharedMapSystem>().CreateGridEntity(map.MapId);
            transforms.SetWorldPosition(other.Owner, transforms.GetWorldPosition(home) + new Vector2(60f, 0f));
            Floor(entMan, other, map, 3);
            entMan.EnsureComponent<WGShipAccessComponent>(other.Owner);

            transforms.Unanchor(core);
            Assert.That(names.TryGetOwnShip(brain, out _), Is.False, "An AI in a loose core renames its ship.");
            transforms.SetCoordinates(core, At(other.Owner, 1.5f));
            transforms.AnchorEntity((core, entMan.GetComponent<TransformComponent>(core)));
            Assert.That(stationAi.TryGetCore(brain, out _), Is.True, "The AI has no eye on the other ship.");
            Assert.That(deeds.TryGetStored(core, out var kept) && kept == card, Is.True, "The deed left the core.");
            Assert.That(access.IsOwner(brain, other.Owner), Is.False, "The AI owns a ship it was carried to.");

            transforms.Unanchor(core);
            transforms.SetCoordinates(core, map.GridCoords);
            transforms.AnchorEntity((core, entMan.GetComponent<TransformComponent>(core)));
            Assert.That(access.IsOwner(brain, home), Is.True, "Back home, the AI doesn't own its ship.");
            Assert.That(stationAi.TryGetCore(brain, out _), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>An AI out in its cyborg stays there when its core runs out, and sleeps once it goes back.</summary>
    [Test]
    public async Task CyborgOutlastsTheCellTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var cells = entMan.System<WGAiCoreCellSystem>();
        var minds = entMan.System<SharedMindSystem>();
        var remotes = entMan.System<AiRemoteControlSystem>();
        var map = await pair.CreateTestMap();

        EntityUid brain = default, core = default, borg = default, mind = default;
        await server.WaitPost(() =>
        {
            Floor(entMan, map.Grid, map, 3);
            brain = WGAiTestHelpers.SpawnAi(entMan, At(map.Grid.Owner, 0.5f));
            core = entMan.GetComponent<TransformComponent>(brain).ParentUid;
            borg = entMan.SpawnAttachedTo("WGAiCoreCellTestBorg", At(map.Grid.Owner, 2.5f));
            mind = minds.CreateMind(pair.Player!.UserId, "Testing Designation");
            minds.TransferTo(mind, brain);
            remotes.AiTakeControl(brain, borg);
            entMan.DeleteEntity(cells.CellOf(core)!.Value);
        });

        // Tick by tick, as the eye goes at the next power update.
        for (var i = 0; i < 30; i++)
        {
            await pair.RunTicksSync(1);
            await server.WaitAssertion(() => WGAiTestHelpers.AssertNoDeadTargets(entMan));
        }

        await pair.RunSeconds(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGAiAsleepComponent>(brain), Is.True, "Precondition: the core has no power.");
            Assert.That(entMan.GetComponent<MindComponent>(mind).OwnedEntity, Is.EqualTo(borg), "The AI was thrown out of its cyborg.");
            remotes.ReturnMindIntoAi(borg);
            Assert.That(entMan.GetComponent<MindComponent>(mind).OwnedEntity, Is.EqualTo(brain), "The AI can't go back into a core without power.");
            remotes.AiTakeControl(brain, borg);
            Assert.That(entMan.GetComponent<MindComponent>(mind).OwnedEntity, Is.EqualTo(brain), "An AI without power took a cyborg over.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A pulse puts an AI to sleep while it lasts, though its cell has charge left.</summary>
    [Test]
    public async Task EmpPutsTheAiToSleepTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid brain = default;
        await server.WaitPost(() => brain = WGAiTestHelpers.SpawnAi(entMan, map.GridCoords));
        await pair.RunSeconds(2);
        await server.WaitPost(() => entMan.System<SharedEmpSystem>().DoEmpEffects(entMan.GetComponent<TransformComponent>(brain).ParentUid, 0f, TimeSpan.FromSeconds(4)));
        await pair.RunSeconds(2);
        await server.WaitAssertion(() => Assert.That(entMan.HasComponent<WGAiAsleepComponent>(brain), Is.True, "A pulse did nothing to the core."));
        await pair.RunSeconds(5);
        await server.WaitAssertion(() => Assert.That(entMan.HasComponent<WGAiAsleepComponent>(brain), Is.False, "The AI never woke after the pulse."));
        await pair.CleanReturnAsync();
    }

    /// <summary>With the cvar off a core runs on nothing.</summary>
    [Test]
    public async Task SwitchedOffTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var cells = entMan.System<WGAiCoreCellSystem>();
        var map = await pair.CreateTestMap();
        await server.WaitPost(() => server.CfgMan.SetCVar(AiCoreCellCVars.NeedsPower, false));

        EntityUid brain = default;
        await server.WaitPost(() =>
        {
            brain = WGAiTestHelpers.SpawnAi(entMan, map.GridCoords);
            entMan.DeleteEntity(cells.CellOf(entMan.GetComponent<TransformComponent>(brain).ParentUid)!.Value);
        });
        await pair.RunSeconds(4);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGAiAsleepComponent>(brain), Is.False);
            Assert.That(entMan.System<SharedStationAiSystem>().TryGetCore(brain, out _), Is.True);
            server.CfgMan.SetCVar(AiCoreCellCVars.NeedsPower, true);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A saved ship keeps its core's cell, and that one was given its cell.</summary>
    [Test]
    public async Task SavedShipKeepsTheCellTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entMan = pair.Server.EntMan;
        var map = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            WGAiTestHelpers.SpawnAi(entMan, map.GridCoords);
            Assert.That(entMan.System<ShipyardSystem>().TrySaveShip(map.Grid.Owner, out var copy), Is.True);
            Assert.That(copy, Does.Contain("PowerCellHigh"), "The cell isn't saved with the ship.");
            Assert.That(copy, Does.Contain("filled: True").IgnoreCase, "A saved core would be given a second cell once its own is out.");
        });
        await pair.CleanReturnAsync();
    }

    private static async Task AssertCovered(Content.IntegrationTests.Pair.TestPair pair, bool covered)
    {
        await pair.RunTicksSync(5);
        await pair.Client.WaitAssertion(() =>
        {
            var overlay = new WGAiAsleepOverlay();
            Assert.That(overlay.Covers, Is.EqualTo(covered), covered ? "An AI without power sees no dark screen." : "An AI with power sees the dark screen.");
            overlay.Dispose();
        });
    }

    private static EntityCoordinates At(EntityUid grid, float x) => new(grid, new Vector2(x, 0.5f));

    private static void Floor(IEntityManager entMan, Entity<MapGridComponent> grid, TestMapData map, int length)
    {
        for (var x = 0; x < length; x++)
        {
            entMan.System<SharedMapSystem>().SetTile(grid.Owner, grid.Comp, new Vector2i(x, 0), map.Tile.Tile);
        }
    }
}
