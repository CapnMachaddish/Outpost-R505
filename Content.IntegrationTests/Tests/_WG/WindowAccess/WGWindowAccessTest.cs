#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Cyborgs;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._Mono.FireControl;
using Content.Server._WG.Cyborgs;
using Content.Server._WG.Synthetics;
using Content.Server.Power.EntitySystems;
using Content.Server.Station.Systems;
using Content.Shared._Mono.FireControl;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.RMCCore.Dialog;
using Content.Shared._WG.Synthetics;
using Content.Shared._WG.WindowAccess;
using Content.Shared.DoAfter;
using Content.Shared.Preferences;
using Content.Shared.Silicons.Laws.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Stunnable;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.WindowAccess;

/// <summary>
/// Who a window takes messages from when the engine doesn't check it. The client sends the same messages its own windows
/// send, so the server's answer is what counts.
/// </summary>
[TestFixture]
[TestOf(typeof(WGWindowAccessSystem))]
public sealed class WGWindowAccessTest
{
    /// <summary>The chassis panel takes a mechanic only while linked, and its own body.</summary>
    [Test]
    public async Task ChassisPanelTakesItsBodyAndLinkedMechanicsTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await WolfmedGameTest.CreateTestMap(pair);
        var ui = entMan.System<SharedUserInterfaceSystem>();
        var key = WGChassisPanelUiKey.Key;

        EntityUid body = default, mechanic = default;
        WGChassisComponent chassis = default!;
        await server.WaitPost(() =>
        {
            var profile = HumanoidCharacterProfile.RandomWithSpecies("Human").WithBiotype(WGBiotype.Synthetic);
            body = entMan.System<StationSpawningSystem>().SpawnPlayerMob(map.GridCoords, job: null, profile, station: null);
            chassis = entMan.GetComponent<WGChassisComponent>(body);
            mechanic = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, mechanic);
        });
        await pair.RunTicksSync(10);

        await Send(pair, body, key, new OpenBoundInterfaceMessage(), new WGChassisMuteSoftwareMessage(true), new WGChassisToggleBayMessage());
        await server.WaitAssertion(() => Assert.Multiple(() =>
        {
            Assert.That(ui.IsUiOpen(body, key, mechanic), Is.False, "The panel opened for someone with no link into it.");
            Assert.That(chassis.MuteSoftware, Is.False, "The panel took an order from someone with no link into it.");
            Assert.That(entMan.HasComponent<ActiveDoAfterComponent>(mechanic), Is.False, "The panel started on the bay for someone with no link into it.");
        }));

        await server.WaitPost(() => server.System<WGChassisPanelSystem>().Link(body, mechanic));
        await pair.RunTicksSync(10);
        await Send(pair, body, key, new WGChassisMuteSoftwareMessage(true));
        await server.WaitAssertion(() => Assert.Multiple(() =>
        {
            Assert.That(ui.IsUiOpen(body, key, mechanic), Is.True, "A linked mechanic has no panel.");
            Assert.That(chassis.MuteSoftware, Is.True, "The panel ignored a linked mechanic.");
        }));

        // The link ends with its window.
        await Send(pair, body, key, new CloseBoundInterfaceMessage());
        await Send(pair, body, key, new OpenBoundInterfaceMessage(), new WGChassisMuteSoftwareMessage(false));
        await server.WaitAssertion(() => Assert.Multiple(() =>
        {
            Assert.That(ui.IsUiOpen(body, key, mechanic), Is.False, "The panel opened again without a new link.");
            Assert.That(chassis.MuteSoftware, Is.True, "The panel took an order after the link had ended.");
        }));

        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, body));
        await pair.RunTicksSync(10);
        await server.WaitPost(() => entMan.EventBus.RaiseLocalEvent(body, new WGOpenChassisPanelActionEvent { Performer = body }));
        await pair.RunTicksSync(10);
        await Send(pair, body, key, new WGChassisMuteSoftwareMessage(false));
        await server.WaitAssertion(() => Assert.Multiple(() =>
        {
            Assert.That(ui.IsUiOpen(body, key, body), Is.True, "A synthetic could not open its own panel.");
            Assert.That(chassis.MuteSoftware, Is.False, "A synthetic's own panel ignored it.");
        }));

        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, null));
        await pair.CleanReturnAsync();
    }

    /// <summary>A gunnery console takes orders from the gunner beside it and an AI that sees it, and from nobody else.</summary>
    [Test]
    public async Task GunneryConsoleTakesItsGunnerAndAiTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await WolfmedGameTest.CreateTestMap(pair);
        var ui = entMan.System<SharedUserInterfaceSystem>();
        var key = FireControlConsoleUiKey.Key;

        EntityUid near = default, far = default, brain = default, gunner = default, stranger = default, ghost = default;
        await server.WaitAssertion(() =>
        {
            var maps = entMan.System<SharedMapSystem>();
            for (var x = 0; x < 40; x++)
            {
                maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);
            }

            brain = WGAiTestHelpers.SpawnAi(entMan, At(0.5f));
            near = entMan.SpawnAttachedTo("ComputerGunneryConsole", At(3.5f));
            far = entMan.SpawnAttachedTo("ComputerGunneryConsole", At(38.5f));
            gunner = entMan.SpawnAttachedTo("MobHuman", At(4.5f));
            stranger = entMan.SpawnAttachedTo("MobHuman", At(14.5f));
            ghost = entMan.SpawnAttachedTo("MobObserver", At(4.5f));
            var power = entMan.System<PowerReceiverSystem>();
            power.SetNeedsPower(near, false);
            power.SetNeedsPower(far, false);
        });
        // The AI's camera has to come up before it sees anything.
        await pair.RunTicksSync(60);

        await server.WaitPost(() =>
        {
            var host = entMan.SpawnAttachedTo(null, At(1.5f));
            var link = entMan.AddComponent<FireControlServerComponent>(host);
            link.ConnectedGrid = map.Grid.Owner;
            entMan.EnsureComponent<FireControlGridComponent>(map.Grid.Owner).ControllingServer = host;
            foreach (var console in new[] { near, far })
            {
                link.Consoles.Add(console);
                entMan.GetComponent<FireControlConsoleComponent>(console).ConnectedServer = host;
            }
        });

        // Across the ship.
        await Attach(stranger);
        await Send(pair, near, key, new OpenBoundInterfaceMessage(), Fire(near));
        await AssertRefused(near, stranger, "someone across the ship");

        // Watching is a ghost's right, shooting isn't.
        await server.WaitPost(() => ui.OpenUi(near, key, ghost));
        await Attach(ghost);
        await Send(pair, near, key, Fire(near));
        await server.WaitAssertion(() => Assert.Multiple(() =>
        {
            Assert.That(ui.IsUiOpen(near, key, ghost), Is.True, "A ghost could not watch the console.");
            Assert.That(Fired(near), Is.False, "The console took a ghost's order to fire.");
        }));

        await server.WaitPost(() => ui.OpenUi(near, key, gunner));
        await Attach(gunner);
        await Send(pair, near, key, Fire(near));
        await AssertTaken(near, gunner, "the gunner beside it");

        // The window is still up, but a stunned gunner can't shoot.
        await server.WaitAssertion(() =>
            Assert.That(entMan.System<SharedStunSystem>().TryStun(gunner, TimeSpan.FromMinutes(1), true), Is.True));
        await Attach(gunner);
        await Send(pair, near, key, Fire(near));
        await server.WaitAssertion(() => Assert.That(Fired(near), Is.False, "The console took an order from a stunned gunner."));

        // An AI works what its cameras cover or what reports to it.
        await server.WaitAssertion(() => Assert.That(server.System<WGAiSystemsMenuSystem>().TryOpen(brain, near), Is.True,
            "Precondition: the AI can click the console."));
        await Attach(brain);
        await Send(pair, near, key, Fire(near));
        await AssertTaken(near, brain, "the ship's AI");
        await server.WaitPost(() => entMan.System<SharedStationAiSystem>()
            .SetWhitelistEnabled((far, entMan.GetComponent<StationAiWhitelistComponent>(far)), false));
        await Send(pair, far, key, new OpenBoundInterfaceMessage(), Fire(far));
        await AssertRefused(far, brain, "an AI with no camera on it and its wire cut");

        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, null));
        await pair.CleanReturnAsync();
        return;

        EntityCoordinates At(float x) => new(map.Grid.Owner, new Vector2(x, 0.5f));

        FireControlConsoleFireMessage Fire(EntityUid console)
        {
            // Any mount will do: the console notes the order to fire whether or not the gun can.
            var target = entMan.GetNetCoordinates(new EntityCoordinates(map.Grid.Owner, new Vector2(20f, 20f)));
            return new FireControlConsoleFireMessage(new List<NetEntity> { entMan.GetNetEntity(console) }, target);
        }

        bool Fired(EntityUid console) => entMan.GetComponent<FireControlConsoleComponent>(console).NextLog != null;

        async Task Attach(EntityUid actor)
        {
            await server.WaitPost(() =>
            {
                entMan.GetComponent<FireControlConsoleComponent>(near).NextLog = null;
                server.PlayerMan.SetAttachedEntity(pair.Player!, actor);
            });
            await pair.RunTicksSync(10);
        }

        async Task AssertRefused(EntityUid console, EntityUid actor, string who)
        {
            await server.WaitAssertion(() => Assert.Multiple(() =>
            {
                Assert.That(ui.IsUiOpen(console, key, actor), Is.False, $"The console opened for {who}.");
                Assert.That(Fired(console), Is.False, $"The console took an order to fire from {who}.");
            }));
        }

        async Task AssertTaken(EntityUid console, EntityUid actor, string who)
        {
            await server.WaitAssertion(() => Assert.Multiple(() =>
            {
                Assert.That(ui.IsUiOpen(console, key, actor), Is.True, $"The console did not stay open for {who}.");
                Assert.That(Fired(console), Is.True, $"The console ignored {who}.");
            }));
        }
    }

    /// <summary>A silicon's laws show to the silicon alone.</summary>
    [Test]
    public async Task LawsShowToTheirSiliconTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await WolfmedGameTest.CreateTestMap(pair);
        var ui = entMan.System<SharedUserInterfaceSystem>();
        var key = SiliconLawsUiKey.Key;

        EntityUid borg = default, person = default;
        await server.WaitPost(() =>
        {
            borg = entMan.SpawnAttachedTo("BorgChassisEngineer", map.GridCoords);
            person = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, person);
        });
        await pair.RunTicksSync(10);

        await Send(pair, borg, key, new OpenBoundInterfaceMessage());
        await server.WaitAssertion(() =>
        {
            Assert.That(ui.IsUiOpen(borg, key, person), Is.False, "The laws opened for somebody else.");
            Assert.That(ui.TryGetUiState<SiliconLawBuiState>(borg, key, out _), Is.False, "The laws were sent out for somebody else.");

            ui.OpenUi(borg, key, borg);
            Assert.That(ui.IsUiOpen(borg, key, borg), Is.True, "A cyborg can't read its own laws.");
            Assert.That(ui.TryGetUiState<SiliconLawBuiState>(borg, key, out _), Is.True);
            server.PlayerMan.SetAttachedEntity(pair.Player!, null);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Only whoever a dialog was opened for can answer it, and nobody else's window closing takes it away.</summary>
    [Test]
    public async Task DialogTakesItsReaderTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await WolfmedGameTest.CreateTestMap(pair);
        var ui = entMan.System<SharedUserInterfaceSystem>();
        var key = DialogUiKey.Key;

        EntityUid reader = default, other = default;
        await server.WaitPost(() =>
        {
            reader = entMan.SpawnAttachedTo("MobObserver", map.GridCoords);
            other = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            entMan.System<DialogSystem>().OpenOptions(reader, "Title", new List<DialogOption> { new("Option") });
            server.PlayerMan.SetAttachedEntity(pair.Player!, other);
        });
        await pair.RunTicksSync(10);

        await Send(pair, reader, key, new OpenBoundInterfaceMessage(), new DialogOptionBuiMsg(0));
        await server.WaitAssertion(() =>
        {
            Assert.That(ui.IsUiOpen(reader, key, other), Is.False, "The dialog opened for somebody else.");
            Assert.That(ui.IsUiOpen(reader, key, reader), Is.True, "Somebody else's answer closed the dialog.");
            Assert.That(entMan.HasComponent<DialogComponent>(reader), Is.True, "Somebody else took the dialog away.");

            ui.RaiseUiMessage(reader, key, new DialogOptionBuiMsg(0) { Actor = reader });
            Assert.That(entMan.HasComponent<DialogComponent>(reader), Is.False, "The dialog ignored its reader.");
            server.PlayerMan.SetAttachedEntity(pair.Player!, null);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Sends window messages from the pair's client in one go, whether or not it has the window open.</summary>
    private static async Task Send(TestPair pair, EntityUid window, Enum key, params BoundUserInterfaceMessage[] messages)
    {
        await pair.Client.WaitPost(() =>
        {
            var sender = new Sender(pair.ToClientUid(window), key);
            foreach (var message in messages)
            {
                pair.Client.System<SharedUserInterfaceSystem>().SendPredictedUiMessage(sender, message);
            }
        });
        await pair.RunTicksSync(5);
    }

    /// <summary>The address a client's message goes to.</summary>
    private sealed class Sender(EntityUid owner, Enum key) : BoundUserInterface(owner, key);
}
