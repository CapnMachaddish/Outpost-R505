#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.UserInterface.Systems.Chat;
using Content.Server._WG.Cyborgs;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared._CorvaxNext.Silicons.Borgs.Components;
using Content.Shared._ES.TileFires;
using Content.Shared._Mono.Company;
using Content.Shared._WG.Cyborgs;
using Content.Shared._WG.Drydock;
using Content.Shared.APC;
using Content.Shared.Atmos;
using Content.Shared.CCVar;
using Content.Shared.Mind;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Stealth;
using Content.Shared.Stealth.Components;
using Content.Shared.Storage.EntitySystems;
using Robust.Client.UserInterface;
using Robust.Shared.Audio.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Cyborgs;

/// <summary>An AI's menu lists only what it could click, and its ship's alarms are grouped, muted on request and careful about strangers.</summary>
[TestFixture]
[TestOf(typeof(WGAiAlarmSystem))]
public sealed class WGAiSystemsTest
{
    [Test]
    public async Task MenuListsClickableConsolesTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var menu = entMan.System<WGAiSystemsMenuSystem>();
        var power = entMan.System<PowerReceiverSystem>();

        EntityUid brain = default, near = default, far = default;
        await server.WaitPost(() =>
        {
            Floor(entMan, map, 40);
            brain = WGAiTestHelpers.SpawnAi(entMan, At(map, 0.5f));
            near = entMan.SpawnAttachedTo("WGComputerMobileDrydock", At(map, 3.5f));
            far = entMan.SpawnAttachedTo("WGComputerMobileDrydock", At(map, 38.5f));
            power.SetNeedsPower(near, false);
            power.SetNeedsPower(far, false);
        });
        await server.WaitRunTicks(60);

        await server.WaitAssertion(() =>
        {
            Assert.That(menu.Consoles(brain), Is.EquivalentTo(new[] { near }), "The menu doesn't list just the console the core's camera covers.");
            Assert.That(menu.TryOpen(brain, far), Is.False, "An AI opened a console no camera shows.");

            var wire = (near, entMan.GetComponent<StationAiWhitelistComponent>(near));
            entMan.System<SharedStationAiSystem>().SetWhitelistEnabled(wire, false);
            Assert.That(menu.Consoles(brain), Is.Empty, "The menu lists a console with its AI wire cut.");
            Assert.That(menu.TryOpen(brain, near), Is.False, "A console was opened after its AI wire was cut.");
            entMan.System<SharedStationAiSystem>().SetWhitelistEnabled(wire, true);

            Assert.That(menu.TryOpen(brain, near), Is.True);
            Assert.That(entMan.System<SharedUserInterfaceSystem>().IsUiOpen(near, WGDrydockConsoleUiKey.Key, brain), Is.True,
                "Picking a console didn't open its window.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AlarmsTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var alarms = entMan.System<WGAiAlarmSystem>();

        await server.WaitAssertion(() =>
        {
            Floor(entMan, map, 40);
            entMan.EnsureComponent<CompanyComponent>(map.Grid.Owner).CompanyName = "TSF";
            var brain = WGAiTestHelpers.SpawnAi(entMan, At(map, 0.5f));
            var early = Person(entMan, At(map, 1.5f), "None");
            server.PlayerMan.SetAttachedEntity(pair.Player!, brain);

            // Whoever and whatever is there at first is no news.
            alarms.Look();
            var comp = entMan.GetComponent<WGAiAlarmsComponent>(brain);
            Assert.That(comp.Alarms, Is.Empty, $"{early} was aboard before the AI and raised an alarm.");

            // Its own faction isn't a boarding.
            Person(entMan, At(map, 2.5f), "TSF");
            alarms.Look();
            Assert.That(comp.Alarms, Is.Empty, "A crewmate raised a boarding alarm.");

            // A stranger where no camera looks has no place.
            var hidden = Person(entMan, At(map, 38.5f), "None");
            alarms.Look();
            Assert.That(comp.Alarms, Has.Count.EqualTo(1));
            Assert.That(comp.Alarms[0].Kind, Is.EqualTo(WGAiAlarmKind.Boarding));
            Assert.That(comp.Alarms[0].At, Is.Null, "An alarm gave the place of someone no camera shows.");
            Assert.That(alarms.View(brain, comp.Alarms[0].Id), Is.False);

            // More of them wait for the quiet time, added up.
            Person(entMan, At(map, 37.5f), "None");
            Person(entMan, At(map, 36.5f), "None");
            alarms.Look();
            Assert.That(comp.Alarms, Has.Count.EqualTo(1), "A second boarding alarm came at once.");
            Assert.That(comp.Waiting[WGAiAlarmKind.Boarding].Count, Is.EqualTo(2));

            // Seen, the first one has a place.
            entMan.System<SharedTransformSystem>().SetCoordinates(hidden, At(map, 3.5f));
            alarms.Look();
            Assert.That(comp.Waiting[WGAiAlarmKind.Boarding].At, Is.Not.Null, "A camera shows the stranger and the alarm still has no place.");

            // Fire is a kind of its own. One blaze is one alarm.
            foreach (var x in new[] { 5.5f, 6.5f, 7.5f })
            {
                var fire = new ESTileFireCreatedEvent(At(map, x));
                entMan.EventBus.RaiseEvent(EventSource.Local, ref fire);
            }

            alarms.SetMuted(brain, true);
            alarms.Look();
            var burning = comp.Alarms.Single(alarm => alarm.Kind == WGAiAlarmKind.Fire);
            Assert.That(burning.Count, Is.EqualTo(1), "One fire counted as several.");

            // One click moves the view there.
            Assert.That(alarms.ViewLatest(brain), Is.True);
            Assert.That(entMan.System<SharedStationAiSystem>().TryGetCore(brain, out var core), Is.True);
            var eye = entMan.GetComponent<TransformComponent>(core.Comp!.RemoteEntity!.Value);
            Assert.That(eye.LocalPosition.X, Is.EqualTo(5.5f).Within(0.01f));

            server.PlayerMan.SetAttachedEntity(pair.Player!, null);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An alarm speaks in chat and sounds once, and neither while the AI has them muted.</summary>
    [Test]
    public async Task MutedAlarmsAreSilentTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var alarms = entMan.System<WGAiAlarmSystem>();
        var chat = pair.Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
        var line = server.ResolveDependency<ILocalizationManager>().GetString("wg-ai-alarm-fire", ("count", 1));

        EntityUid brain = default;
        await server.WaitPost(() =>
        {
            Floor(entMan, map, 40);
            brain = WGAiTestHelpers.SpawnAi(entMan, At(map, 0.5f));
            server.PlayerMan.SetAttachedEntity(pair.Player!, brain);
            alarms.Look();
        });

        var expected = 0;
        foreach (var (x, muted) in new[] { (5.5f, false), (20.5f, true), (35.5f, false) })
        {
            await server.WaitAssertion(() =>
            {
                alarms.SetMuted(brain, muted);
                var before = Chimes(entMan);
                var known = Fires(entMan, brain);
                var fire = new ESTileFireCreatedEvent(At(map, x));
                entMan.EventBus.RaiseEvent(EventSource.Local, ref fire);
                alarms.Look();
                Assert.That(Fires(entMan, brain), Is.EqualTo(known + 1), $"The fire at {x} raised no alarm.");
                Assert.That(Chimes(entMan) - before, Is.EqualTo(muted ? 0 : 1), $"The alarm for the fire at {x} sounded wrongly, muted: {muted}.");
            });
            await pair.RunTicksSync(10);

            if (!muted)
                expected++;
            await pair.Client.WaitAssertion(() =>
                Assert.That(chat.History.Count(entry => entry.Msg.Message == line), Is.EqualTo(expected), $"Chat is wrong after the fire at {x}, muted: {muted}."));

            // The next one is out of the quiet time.
            await pair.RunSeconds((float) WGAiAlarmSystem.Quiet.TotalSeconds + 1f);
        }

        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, null));
        await pair.CleanReturnAsync();
    }

    /// <summary>A room that starts venting raises an alarm at its hole.</summary>
    [Test]
    public async Task BreachAlarmTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var alarms = entMan.System<WGAiAlarmSystem>();
        var hole = new Vector2i(6, 3);

        EntityUid brain = default;
        await server.WaitPost(() =>
        {
            for (var x = 0; x <= 6; x++)
            {
                for (var y = 0; y <= 6; y++)
                {
                    var tile = new Vector2i(x, y);
                    entMan.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, tile, map.Tile.Tile);
                    if ((x is 0 or 6 || y is 0 or 6) && tile != hole)
                        entMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(map.Grid.Owner, new Vector2(x + 0.5f, y + 0.5f)));
                }
            }

            entMan.EnsureComponent<GridAtmosphereComponent>(map.Grid.Owner);
            brain = WGAiTestHelpers.SpawnAi(entMan, new EntityCoordinates(map.Grid.Owner, new Vector2(1.5f, 1.5f)));
            server.PlayerMan.SetAttachedEntity(pair.Player!, brain);
        });
        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            alarms.Look();
            Assert.That(Alarms(entMan, brain, WGAiAlarmKind.Breach), Is.Empty, "A room without air raised a breach alarm.");

            var atmos = entMan.System<AtmosphereSystem>();
            for (var x = 1; x < 6; x++)
            {
                for (var y = 1; y < 6; y++)
                {
                    atmos.GetTileMixture(map.Grid.Owner, null, new Vector2i(x, y), true)!.AdjustMoles(Gas.Nitrogen, Atmospherics.MolesCellStandard);
                }
            }
        });
        await pair.RunSeconds(5);

        await server.WaitAssertion(() =>
        {
            var breaches = Alarms(entMan, brain, WGAiAlarmKind.Breach);
            Assert.That(breaches, Has.Count.EqualTo(1), "A venting room raised no breach alarm.");
            Assert.That(breaches[0].At?.Position, Is.EqualTo(new Vector2(6.5f, 3.5f)), "The breach alarm isn't at the hole.");
            server.PlayerMan.SetAttachedEntity(pair.Player!, null);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Gas thrown overboard through a passive vent raises no breach alarm from a chamber of four tiles or fewer, or from a
    /// larger room with half its tiles beside space. The same chamber without a vent does, and so does a vented room with
    /// less of it open (report 3009). The room is <paramref name="side"/> tiles square with its walls, and each of the
    /// <paramref name="holes"/> in them is one more tile of it, beside space.
    /// </summary>
    [TestCase(3, 1, false, 1)]
    [TestCase(3, 1, true, 0)]
    [TestCase(7, 1, true, 1)]
    [TestCase(4, 4, true, 0)] // 8 tiles, 4 beside space
    [TestCase(4, 3, true, 1)] // 7 tiles, 3 beside space
    public async Task ExhaustAlarmTest(int side, int holes, bool vented, int expected)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var alarms = entMan.System<WGAiAlarmSystem>();
        var open = new Vector2i[] { new(side - 1, 1), new(side - 1, 2), new(1, side - 1), new(2, side - 1) }.Take(holes).ToList();

        EntityUid brain = default;
        await server.WaitPost(() =>
        {
            // A ripped tile would change how much of the room is open.
            server.CfgMan.SetCVar(CCVars.MonstermosRipTiles, false);
            var maps = entMan.System<SharedMapSystem>();
            for (var x = 0; x < side; x++)
            {
                for (var y = 0; y < side; y++)
                {
                    var tile = new Vector2i(x, y);
                    maps.SetTile(map.Grid.Owner, map.Grid.Comp, tile, map.Tile.Tile);
                    if ((x == 0 || y == 0 || x == side - 1 || y == side - 1) && !open.Contains(tile))
                        entMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(map.Grid.Owner, new Vector2(x + 0.5f, y + 0.5f)));
                }
            }

            // The core sits outside the room.
            maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(-1, 1), map.Tile.Tile);
            entMan.EnsureComponent<GridAtmosphereComponent>(map.Grid.Owner);
            brain = WGAiTestHelpers.SpawnAi(entMan, new EntityCoordinates(map.Grid.Owner, new Vector2(-0.5f, 1.5f)));
            server.PlayerMan.SetAttachedEntity(pair.Player!, brain);
            if (vented)
                entMan.SpawnAttachedTo("GasPassiveVent", new EntityCoordinates(map.Grid.Owner, new Vector2(1.5f, 1.5f)));
        });
        await pair.RunTicksSync(30);

        await server.WaitPost(() =>
        {
            // The first look is what was there before.
            alarms.Look();
            var atmos = entMan.System<AtmosphereSystem>();
            for (var x = 1; x < side - 1; x++)
            {
                for (var y = 1; y < side - 1; y++)
                {
                    atmos.GetTileMixture(map.Grid.Owner, null, new Vector2i(x, y), true)!.AdjustMoles(Gas.Nitrogen, Atmospherics.MolesCellStandard);
                }
            }
        });
        await pair.RunSeconds(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(Alarms(entMan, brain, WGAiAlarmKind.Breach), Has.Count.EqualTo(expected));
            server.PlayerMan.SetAttachedEntity(pair.Player!, null);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An APC that loses its supply raises an alarm once, and its core's own short outage loses none of them.</summary>
    [Test]
    public async Task PowerAlarmTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var alarms = entMan.System<WGAiAlarmSystem>();

        EntityUid brain = default, core = default;
        await server.WaitPost(() =>
        {
            Floor(entMan, map, 10);
            brain = WGAiTestHelpers.SpawnAi(entMan, At(map, 0.5f));
            core = entMan.GetComponent<TransformComponent>(brain).ParentUid;
        });
        // A core that never had any power loses none, and how soon a machine gets it varies.
        await PoolManager.WaitUntil(server, () => entMan.System<PowerReceiverSystem>().IsPowered(core));

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<PowerReceiverSystem>().IsPowered(core), Is.True, "Precondition: the core has power.");
            server.PlayerMan.SetAttachedEntity(pair.Player!, brain);
            var apc = entMan.GetComponent<ApcComponent>(entMan.SpawnAttachedTo("APCBasic", At(map, 4.5f)));

            apc.LastExternalState = ApcExternalPowerState.Good;
            alarms.Look();
            Assert.That(Alarms(entMan, brain, WGAiAlarmKind.Power), Is.Empty);

            apc.LastExternalState = ApcExternalPowerState.None;
            alarms.Look();
            var power = Alarms(entMan, brain, WGAiAlarmKind.Power);
            Assert.That(power, Has.Count.EqualTo(1), "An APC without supply raised no alarm.");
            Assert.That(power[0].At?.Position.X, Is.EqualTo(4.5f).Within(0.01f));

            alarms.Look();
            Assert.That(entMan.GetComponent<WGAiAlarmsComponent>(brain).Waiting[WGAiAlarmKind.Power].Count, Is.Zero,
                "An APC still without supply counts as lost again.");

            alarms.SetMuted(brain, true);
            entMan.System<PowerReceiverSystem>().SetPowerDisabled(core, true);
        });
        await pair.RunSeconds(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<SharedStationAiSystem>().TryGetCore(brain, out _), Is.False, "Precondition: the core lost its power, and its eye with it.");
            alarms.Look();
            entMan.System<PowerReceiverSystem>().SetPowerDisabled(core, false);
        });
        await pair.RunSeconds(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<SharedStationAiSystem>().TryGetCore(brain, out _), Is.True, "Precondition: the core has its power back.");
            Assert.That(Alarms(entMan, brain, WGAiAlarmKind.Power), Is.Not.Empty, "The alarms were lost with the core's power.");
            Assert.That(entMan.GetComponent<WGAiAlarmsComponent>(brain).Muted, Is.True, "The mute was lost with the core's power.");
            server.PlayerMan.SetAttachedEntity(pair.Player!, null);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Animals and the crew's cyborgs are no boarders. Someone in a locker or cloaked is one once they show themselves.</summary>
    [Test]
    public async Task WhoCountsAsBoarderTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var alarms = entMan.System<WGAiAlarmSystem>();
        var minds = entMan.System<SharedMindSystem>();

        await server.WaitAssertion(() =>
        {
            Floor(entMan, map, 10);
            entMan.EnsureComponent<CompanyComponent>(map.Grid.Owner).CompanyName = "TSF";
            var brain = WGAiTestHelpers.SpawnAi(entMan, At(map, 0.5f));
            server.PlayerMan.SetAttachedEntity(pair.Player!, brain);
            alarms.Look();
            var comp = entMan.GetComponent<WGAiAlarmsComponent>(brain);
            int Boarders() => Alarms(entMan, brain, WGAiAlarmKind.Boarding).Sum(alarm => alarm.Count)
                + (comp.Waiting.TryGetValue(WGAiAlarmKind.Boarding, out var waiting) ? waiting.Count : 0);
            void Inhabit(EntityUid body) => minds.TransferTo(minds.CreateMind(null).Owner, body);

            var mouse = entMan.SpawnAttachedTo("MobMouse", At(map, 2.5f));
            Inhabit(mouse);
            Inhabit(entMan.SpawnAttachedTo("MobMonkey", At(map, 2.5f)));
            var built = entMan.SpawnAttachedTo("BorgChassisEngineer", At(map, 3.5f));
            alarms.Look();
            Assert.That(Boarders(), Is.Zero, "An animal or an empty cyborg raised a boarding alarm.");
            Inhabit(built);
            alarms.Look();
            Assert.That(Boarders(), Is.Zero, "A cyborg built aboard raised a boarding alarm.");

            // The AI's own, wherever it was built.
            var own = entMan.SpawnAttachedTo("BorgChassisEngineer", At(map, 3.5f));
            entMan.EnsureComponent<AiRemoteControllerComponent>(own);
            entMan.System<WGAiRemoteLinkSystem>().Link(brain, own);
            Inhabit(own);
            alarms.Look();
            Assert.That(Boarders(), Is.Zero, "The AI's own cyborg raised a boarding alarm.");

            // In a locker the camera looks at.
            var storage = entMan.System<SharedEntityStorageSystem>();
            var locker = entMan.SpawnAttachedTo("LockerSteel", At(map, 4.5f));
            var stowaway = Person(entMan, At(map, 4.5f), "None");
            Assert.That(storage.Insert(stowaway, locker), Is.True);
            alarms.Look();
            Assert.That(Boarders(), Is.Zero, "Someone in a locker raised a boarding alarm.");
            Assert.That(entMan.System<SharedContainerSystem>().TryRemoveFromContainer(stowaway, true), Is.True);
            alarms.Look();
            Assert.That(Boarders(), Is.EqualTo(1), "A stowaway who came out raised no boarding alarm.");
            Assert.That(Alarms(entMan, brain, WGAiAlarmKind.Boarding)[0].At, Is.Not.Null, "A camera shows the stowaway and the alarm has no place.");

            // Cloaked in view of the camera.
            var cloaked = Person(entMan, At(map, 5.5f), "None");
            var stealth = entMan.EnsureComponent<StealthComponent>(cloaked);
            entMan.System<SharedStealthSystem>().SetVisibility(cloaked, -1f, stealth);
            alarms.Look();
            var pending = comp.Waiting[WGAiAlarmKind.Boarding];
            Assert.That(pending.Count, Is.Zero, "Someone cloaked raised a boarding alarm.");

            entMan.System<SharedStealthSystem>().SetEnabled(cloaked, false, stealth);
            alarms.Look();
            Assert.That(pending.Count, Is.EqualTo(1), "Someone who dropped their cloak raised no boarding alarm.");
            Assert.That(pending.At, Is.Not.Null, "The cloak is off and the alarm has no place.");

            // Hiding again, someone already announced isn't announced twice.
            entMan.System<SharedStealthSystem>().SetEnabled(cloaked, true, stealth);
            alarms.Look();
            entMan.System<SharedStealthSystem>().SetEnabled(cloaked, false, stealth);
            alarms.Look();
            Assert.That(pending.Count, Is.EqualTo(1), "The same stranger raised a second alarm.");
            server.PlayerMan.SetAttachedEntity(pair.Player!, null);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A crew member back in a new body is no boarder; someone else's new body is.</summary>
    [Test]
    public async Task ReturningCrewTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var alarms = entMan.System<WGAiAlarmSystem>();
        var names = entMan.System<MetaDataSystem>();
        var crew = await server.AddDummySession();

        await server.WaitAssertion(() =>
        {
            Floor(entMan, map, 10);
            entMan.EnsureComponent<CompanyComponent>(map.Grid.Owner).CompanyName = "TSF";
            var brain = WGAiTestHelpers.SpawnAi(entMan, At(map, 0.5f));
            server.PlayerMan.SetAttachedEntity(pair.Player!, brain);

            void Board(string name, string company)
            {
                var body = Person(entMan, At(map, 2.5f), company);
                names.SetEntityName(body, name);
                var last = crew.AttachedEntity;
                server.PlayerMan.SetAttachedEntity(crew, body);
                if (last != null)
                    entMan.DeleteEntity(last);
                alarms.Look();
            }

            Board("Alex Morgan", "TSF");
            Board("Alex Morgan", "None");
            Assert.That(Alarms(entMan, brain, WGAiAlarmKind.Boarding), Is.Empty, "A crew member in a new body raised a boarding alarm.");
            Board("Robin Vale", "None");
            Assert.That(Alarms(entMan, brain, WGAiAlarmKind.Boarding), Has.Count.EqualTo(1), "The same player as someone else raised no boarding alarm.");

            server.PlayerMan.SetAttachedEntity(crew, null);
            server.PlayerMan.SetAttachedEntity(pair.Player!, null);
        });

        await pair.CleanReturnAsync();
    }

    private static List<WGAiAlarmsComponent.Alarm> Alarms(IEntityManager entMan, EntityUid brain, WGAiAlarmKind kind)
    {
        return entMan.GetComponent<WGAiAlarmsComponent>(brain).Alarms.Where(alarm => alarm.Kind == kind).ToList();
    }

    private static int Fires(IEntityManager entMan, EntityUid brain) => Alarms(entMan, brain, WGAiAlarmKind.Fire).Count;

    private static int Chimes(IEntityManager entMan)
    {
        var count = 0;
        var query = entMan.AllEntityQueryEnumerator<AudioComponent>();
        while (query.MoveNext(out var audio))
        {
            if (audio.FileName is { } file && file.EndsWith("twobeep.ogg"))
                count++;
        }

        return count;
    }

    private static void Floor(IEntityManager entMan, TestMapData map, int length)
    {
        for (var x = 0; x < length; x++)
        {
            entMan.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);
        }
    }

    private static EntityCoordinates At(TestMapData map, float x) => new(map.Grid.Owner, new Vector2(x, 0.5f));

    private static EntityUid Person(IEntityManager entMan, EntityCoordinates at, string company)
    {
        var person = entMan.SpawnAttachedTo("MobHuman", at);
        entMan.EnsureComponent<CompanyComponent>(person).CompanyName = company;
        return person;
    }
}
