#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.ShipBody;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Cyborgs;
using Content.Server._WG.ShipBody;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.ShipBody;
using Content.Shared.Doors.Components;
using Content.Shared.Light.Components;
using Robust.Shared.Audio.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.ShipBody;

/// <summary>A ship's gestures are only a picture, keep to their limits, and stay on their own ship.</summary>
[TestFixture]
[TestOf(typeof(WGShipBodySystem))]
public sealed class WGShipBodyTest
{
    private const string Nod = "WGGestureNod";
    private const string Laugh = "WGGestureLaugh";
    private const string LookOut = "WGGestureLookOut";
    private const string Sulk = "WGGestureSulk";
    private const string ThisOne = "WGGestureThisOne";
    private const string BareTeeth = "WGGestureBareTeeth";

    /// <summary>A deck with an AI that a player is in, and a lit lamp the core's camera shows.</summary>
    private sealed class Scene
    {
        public TestMapData Map = default!;
        public EntityUid Ai;
        public EntityUid Core;
        public EntityUid Lamp;
        public ICommonSession Player = default!;
        public EntityCoordinates At(float x, float y = 0.5f) => new(Map.Grid.Owner, new Vector2(x, y));
    }

    private static async Task<Scene> Build(TestPair pair)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var scene = new Scene { Map = await pair.CreateTestMap() };
        scene.Player = await server.AddDummySession();
        await server.WaitPost(() =>
        {
            for (var x = 0; x < 10; x++)
            {
                for (var y = -1; y < 3; y++)
                    entMan.System<SharedMapSystem>().SetTile(scene.Map.Grid.Owner, scene.Map.Grid.Comp, new Vector2i(x, y), scene.Map.Tile.Tile);
            }

            scene.Ai = WGAiTestHelpers.SpawnAi(entMan, scene.At(0.5f));
            scene.Core = entMan.GetComponent<TransformComponent>(scene.Ai).ParentUid;
            scene.Lamp = entMan.SpawnAttachedTo("Poweredlight", scene.At(3.5f));
            entMan.System<PowerReceiverSystem>().SetNeedsPower(scene.Core, false);
            entMan.System<PowerReceiverSystem>().SetNeedsPower(scene.Lamp, false);
            server.PlayerMan.SetAttachedEntity(scene.Player, scene.Ai);
        });
        await PoolManager.WaitUntil(server, () => entMan.GetComponent<PoweredLightComponent>(scene.Lamp).CurrentLit);
        await server.WaitAssertion(() =>
            Assert.That(entMan.GetComponent<PoweredLightComponent>(scene.Lamp).CurrentLit, Is.True, "Precondition: the lamp is lit."));
        return scene;
    }

    private static float Energy(IEntityManager entMan, EntityUid lamp)
    {
        return entMan.System<SharedPointLightSystem>().TryGetLight(lamp, out var light) ? light.Energy : 0f;
    }

    /// <summary>Every gesture somebody can choose has a name, words and an icon, and none dips faster than the limit.</summary>
    [Test]
    public async Task EveryGestureKeepsTheFlashLimit()
    {
        await using var pair = await PoolManager.GetServerClient();
        var client = pair.Client;
        await client.WaitAssertion(() =>
        {
            var loc = client.ResolveDependency<ILocalizationManager>();
            Assert.Multiple(() =>
            {
                foreach (var gesture in client.ProtoMan.EnumeratePrototypes<WGShipGesturePrototype>())
                {
                    if (gesture.Chosen)
                    {
                        Assert.That(gesture.Name is { } name && loc.HasString(name), Is.True, $"{gesture.ID} has no name.");
                        Assert.That(gesture.Words is { } words && loc.HasString(words), Is.True, $"{gesture.ID} has no words.");
                        Assert.That(WGFontAwesome.TryGetGlyph(gesture.Icon, out _), Is.True, $"{gesture.ID} has no icon {gesture.Icon}.");
                    }

                    foreach (var track in gesture.Tracks.Where(entry => entry.Part <= WGGesturePart.Target))
                    {
                        CheckTrack(gesture, track);
                    }
                }
            });
        });
        await pair.CleanReturnAsync();
    }

    private static void CheckTrack(WGShipGesturePrototype gesture, WGGestureTrack track)
    {
        var rest = WGGestureScore.Rest(track.Part);
        var last = double.NegativeInfinity;
        var peak = rest;
        var trough = rest;
        var down = false;
        for (var i = 0; i < gesture.Length * 60f; i++)
        {
            var time = i / 60f;
            var level = WGGestureScore.Sample(track, time, rest);
            if (track.Part == WGGesturePart.Lamps)
                Assert.That(level, Is.InRange(WGFlashGuard.LampFloor - 0.001f, WGFlashGuard.LampCeiling + 0.001f), $"{gesture.ID} asks for a lamp at {level}.");

            if (down)
            {
                trough = MathF.Min(trough, level);
                if (level > trough + WGFlashGuard.Notice)
                {
                    down = false;
                    peak = level;
                }

                continue;
            }

            peak = MathF.Max(peak, level);
            if (level >= peak - WGFlashGuard.Notice)
                continue;

            Assert.That(time - last, Is.GreaterThan(0.45), $"{gesture.ID} dips its {track.Part} twice within half a second, at {time:0.0} s.");
            down = true;
            trough = level;
            last = time;
        }
    }

    /// <summary>A lamp comes back as it is, also when the server changed it halfway, and the server's own lamp never moves.</summary>
    [Test]
    public async Task ALampComesBackAsItIs()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var body = entMan.System<WGShipBodySystem>();
        var scene = await Build(pair);
        var before = Energy(entMan, scene.Lamp);

        await server.WaitAssertion(() =>
        {
            // Breath would keep a hand on the lamps.
            server.CfgMan.SetCVar(WGShipBodyCVars.Reflexes, false);
            server.PlayerMan.SetAttachedEntity(pair.Player!, entMan.SpawnAttachedTo("MobHuman", scene.At(2.5f)));
            Assert.That(body.TryGesture(scene.Ai, Sulk), Is.EqualTo(WGGestureResult.Done));
        });
        await pair.RunSeconds(4);

        var lamp = pair.ToClientUid(scene.Lamp);
        await client.WaitAssertion(() =>
        {
            Assert.That(client.System<WGShipBodyPlayerSystem>().HeldLamps, Is.GreaterThan(0));
            Assert.That(Energy(client.EntMan, lamp), Is.EqualTo(before * 0.6f).Within(before * 0.05f), "The lamps of a sulking ship aren't low.");
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(Energy(entMan, scene.Lamp), Is.EqualTo(before), "A gesture changed the server's lamp.");
            entMan.System<SharedPointLightSystem>().SetEnergy(scene.Lamp, before * 2f);
            entMan.System<SharedPointLightSystem>().SetColor(scene.Lamp, Color.Red);
        });
        await pair.RunSeconds(1);
        await client.WaitAssertion(() =>
            Assert.That(Energy(client.EntMan, lamp), Is.EqualTo(before * 1.2f).Within(before * 0.1f), "The mood isn't on the lamp's new light."));

        await server.WaitAssertion(() => Assert.That(body.EndMood(scene.Map.Grid.Owner), Is.True));
        await pair.RunSeconds(3);
        await client.WaitAssertion(() =>
        {
            Assert.That(client.System<WGShipBodyPlayerSystem>().HeldLamps, Is.Zero, "A lamp was kept after the mood.");
            Assert.That(client.EntMan.System<SharedPointLightSystem>().TryGetLight(lamp, out var light), Is.True);
            Assert.That(light!.Energy, Is.EqualTo(before * 2f), "The lamp isn't as bright as it is.");
            Assert.That(light.Color, Is.EqualTo(Color.Red), "The lamp hasn't its own colour.");
        });

        await server.WaitPost(() =>
        {
            server.PlayerMan.SetAttachedEntity(pair.Player!, null);
            server.CfgMan.SetCVar(WGShipBodyCVars.Reflexes, WGShipBodyCVars.Reflexes.DefaultValue);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>No door opens, closes or bolts by a gesture, whatever it looks like.</summary>
    [Test]
    public async Task DoorsOnlyLookAlive()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var body = entMan.System<WGShipBodySystem>();
        var scene = await Build(pair);
        EntityUid door = default;
        await server.WaitPost(() => door = entMan.SpawnAttachedTo("Airlock", scene.At(5.5f)));
        await pair.RunTicksSync(30);

        foreach (var gesture in new[] { BareTeeth, Laugh, "WGGestureShrug" })
        {
            await server.WaitAssertion(() => Assert.That(body.TryGesture(scene.Ai, gesture), Is.EqualTo(WGGestureResult.Done), gesture));
            for (var i = 0; i < 6; i++)
            {
                await pair.RunSeconds(0.5f);
                await server.WaitAssertion(() =>
                {
                    Assert.That(entMan.GetComponent<DoorComponent>(door).State, Is.EqualTo(DoorState.Closed), gesture);
                    Assert.That(entMan.GetComponent<DoorBoltComponent>(door).BoltsDown, Is.False, gesture);
                });
            }
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>One gesture is one message. Past the budget, with the switch off, or right after itself it is refused.</summary>
    [Test]
    public async Task LimitsHold()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var body = entMan.System<WGShipBodySystem>();
        var scene = await Build(pair);
        var sent = new List<WGShipGestureEvent>();
        void Note(WGShipGestureEvent msg, Filter _) => sent.Add(msg);

        await server.WaitAssertion(() =>
        {
            body.Sent += Note;
            Assert.That(body.TryGesture(scene.Ai, Nod), Is.EqualTo(WGGestureResult.Done));
            Assert.That(sent.Count(msg => msg.Gesture.Id == Nod), Is.EqualTo(1), "A nod isn't one message.");
            Assert.That(sent[^1].Lead, Is.EqualTo(WGGesturePart.Lamps));
            Assert.That(sent[^1].Lamps, Is.EquivalentTo(new[] { entMan.GetNetEntity(scene.Lamp) }));
            Assert.That(body.TryGesture(scene.Ai, Nod), Is.EqualTo(WGGestureResult.TooSoon), "A nod came right after a nod.");

            // What only happens by itself can't be asked for.
            Assert.That(body.TryGesture(scene.Ai, "WGGestureWaking"), Is.EqualTo(WGGestureResult.Unknown));

            foreach (var gesture in new[] { "WGGestureShake", "WGGestureShrug", Laugh, "WGGestureHello", LookOut })
            {
                Assert.That(body.TryGesture(scene.Ai, gesture), Is.EqualTo(WGGestureResult.Done), gesture);
            }

            Assert.That(body.TryGesture(scene.Ai, ThisOne, scene.Lamp), Is.EqualTo(WGGestureResult.TooSoon), "A seventh gesture at once was allowed.");
            server.CfgMan.SetCVar(WGShipBodyCVars.Enabled, false);
            Assert.That(body.TryGesture(scene.Ai, Nod), Is.EqualTo(WGGestureResult.Disabled));
            server.CfgMan.SetCVar(WGShipBodyCVars.Enabled, true);
            body.Sent -= Note;
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>With nothing lit a nod is a knock in the hull, and without power in its core an AI makes no gesture and its mood ends.</summary>
    [Test]
    public async Task PowerDecides()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var body = entMan.System<WGShipBodySystem>();
        var power = entMan.System<PowerReceiverSystem>();
        var scene = await Build(pair);
        WGShipGestureEvent? last = null;
        void Note(WGShipGestureEvent msg, Filter _) => last = msg;

        await server.WaitPost(() => power.SetPowerDisabled(scene.Lamp, true));
        await PoolManager.WaitUntil(server, () => !entMan.GetComponent<PoweredLightComponent>(scene.Lamp).CurrentLit);
        await server.WaitAssertion(() =>
        {
            body.Sent += Note;
            Assert.That(body.TryGesture(scene.Ai, Nod), Is.EqualTo(WGGestureResult.Done));
            Assert.That(last?.Lead, Is.EqualTo(WGGesturePart.Hull), "A room without light nods with something that isn't there.");
            Assert.That(body.TryGesture(scene.Ai, Sulk), Is.EqualTo(WGGestureResult.Done));
            body.Sent -= Note;
            power.SetNeedsPower(scene.Core, true);
            power.SetPowerDisabled(scene.Core, true);
        });
        await pair.RunSeconds(5);
        await server.WaitAssertion(() =>
        {
            var ship = entMan.GetComponent<WGShipBodyComponent>(scene.Map.Grid.Owner);
            Assert.That(ship.Awake, Is.False, "A ship whose core has no power is still awake.");
            Assert.That(ship.Mood, Is.Null, "Its mood goes on.");
            Assert.That(ship.Breath, Is.Zero, "It still breathes.");
            Assert.That(body.TryGesture(scene.Ai, Nod), Is.EqualTo(WGGestureResult.NoBody));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>An AI moves its own ship only, and points at nothing its cameras don't show.</summary>
    [Test]
    public async Task OnlyTheOwnShip()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var body = entMan.System<WGShipBodySystem>();
        var scene = await Build(pair);
        await server.WaitAssertion(() =>
        {
            var maps = entMan.System<SharedMapSystem>();
            var other = maps.CreateGridEntity(scene.Map.MapId);
            entMan.System<SharedTransformSystem>().SetWorldPosition(other.Owner, new Vector2(100f, 0f));
            maps.SetTile(other.Owner, other.Comp, Vector2i.Zero, scene.Map.Tile.Tile);
            var theirs = entMan.SpawnAttachedTo("Poweredlight", new EntityCoordinates(other.Owner, new Vector2(0.5f, 0.5f)));
            Assert.That(body.TryGesture(scene.Ai, ThisOne, theirs), Is.EqualTo(WGGestureResult.Elsewhere), "It pointed at another ship's lamp.");

            for (var x = 10; x < 40; x++)
                maps.SetTile(scene.Map.Grid.Owner, scene.Map.Grid.Comp, new Vector2i(x, 0), scene.Map.Tile.Tile);
            var far = entMan.SpawnAttachedTo("Table", scene.At(38.5f));
            Assert.That(body.TryGesture(scene.Ai, ThisOne, far), Is.EqualTo(WGGestureResult.Unseen), "It pointed at what no camera shows.");
            Assert.That(body.TryGesture(scene.Ai, ThisOne, scene.Lamp), Is.EqualTo(WGGestureResult.Done));

            Assert.That(body.TryGetBody(scene.Ai, out _, out var view, out _), Is.True);
            entMan.System<SharedTransformSystem>().SetCoordinates(view, new EntityCoordinates(other.Owner, new Vector2(0.5f, 0.5f)));
            Assert.That(body.TryGesture(scene.Ai, Nod), Is.EqualTo(WGGestureResult.Elsewhere), "It nodded with another ship.");

            var stranger = entMan.SpawnAttachedTo("MobHuman", scene.At(1.5f));
            Assert.That(body.TryGesture(stranger, Nod), Is.EqualTo(WGGestureResult.NoBody));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A shushed room keeps still but for warnings, until it is asked to speak. A pat ends a sulk.</summary>
    [Test]
    public async Task TheCrewCanShushIt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var body = entMan.System<WGShipBodySystem>();
        var scene = await Build(pair);
        await server.WaitAssertion(() =>
        {
            body.Look();
            var crew = entMan.SpawnAttachedTo("MobHuman", scene.At(2.5f));
            var ship = entMan.GetComponent<WGShipBodyComponent>(scene.Map.Grid.Owner);
            Assert.That(body.TryGesture(scene.Ai, Sulk), Is.EqualTo(WGGestureResult.Done));
            Assert.That(ship.Mood?.Id, Is.EqualTo(Sulk));
            Assert.That(body.TryTouch(crew, scene.Lamp, WGShipTouch.Pat), Is.True);
            Assert.That(ship.Mood, Is.Null, "A pat didn't end the sulk.");

            Assert.That(body.TryTouch(crew, scene.Lamp, WGShipTouch.Shush), Is.True);
            Assert.That(ship.Quiet, Does.Contain(entMan.GetNetEntity(scene.Lamp)), "Clients aren't told that the lamp is to stay still.");
            Assert.That(body.TryGesture(scene.Ai, Laugh), Is.EqualTo(WGGestureResult.Shushed));
            Assert.That(body.TryGesture(scene.Ai, LookOut), Is.EqualTo(WGGestureResult.Done), "A warning was shushed.");

            Assert.That(body.TryTouch(crew, scene.Lamp, WGShipTouch.Speak), Is.True);
            Assert.That(ship.Quiet, Is.Empty);
            Assert.That(body.TryGesture(scene.Ai, Laugh), Is.EqualTo(WGGestureResult.Done));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Only a helm lifts what a helm shushed, only from aboard, and what plays ends with the shush.</summary>
    [Test]
    public async Task OnlyTheHelmLiftsItsShush()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var body = entMan.System<WGShipBodySystem>();
        var scene = await Build(pair);
        await server.WaitAssertion(() =>
        {
            body.Look();
            var mind = entMan.GetComponent<WGShipMindComponent>(scene.Map.Grid.Owner);
            var helm = entMan.SpawnAttachedTo("ComputerShuttle", scene.At(4.5f));
            var captain = entMan.SpawnAttachedTo("MobHuman", scene.At(2.5f));
            var crew = entMan.SpawnAttachedTo("MobHuman", scene.At(2.5f));
            var outside = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(scene.Map.MapUid, new Vector2(60f, 60f)));

            // Each of these goes on for a while.
            foreach (var gesture in new[] { "WGGestureFollowMe", "WGGestureStare", "WGGestureEmbrace", LookOut })
            {
                var target = gesture == "WGGestureFollowMe" ? helm : crew;
                Assert.That(body.TryGesture(scene.Ai, gesture, target), Is.EqualTo(WGGestureResult.Done), gesture);
            }

            Assert.That(mind.Playing.Count(running => !running.Warning), Is.GreaterThanOrEqualTo(3), "Precondition: they play.");
            Assert.That(body.TryTouch(captain, helm, WGShipTouch.Shush), Is.True);
            Assert.That(mind.Playing.All(running => running.Warning), Is.True, "A shushed ship goes on with a gesture.");
            Assert.That(mind.Playing.Any(running => running.Warning), Is.True, "The shush ended a warning.");

            Assert.That(body.TryTouch(crew, scene.Lamp, WGShipTouch.Speak), Is.False, "A lamp lifted the helm's shush.");
            Assert.That(body.TryGesture(scene.Ai, Nod), Is.EqualTo(WGGestureResult.Shushed));
            Assert.That(body.TryTouch(outside, helm, WGShipTouch.Speak), Is.False, "Someone outside the hull lifted the shush.");
            Assert.That(body.TryTouch(outside, scene.Lamp, WGShipTouch.Shush), Is.False, "Someone outside the hull shushed a room.");
            Assert.That(body.TryTouch(captain, helm, WGShipTouch.Speak), Is.True);
            Assert.That(body.TryGesture(scene.Ai, Nod), Is.EqualTo(WGGestureResult.Done));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Nothing outside a shushed room points into it, and asking twice for quiet leaves one entry.</summary>
    [Test]
    public async Task NothingPointsIntoAShushedRoom()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var body = entMan.System<WGShipBodySystem>();
        var scene = await Build(pair);
        await server.WaitAssertion(() =>
        {
            body.Look();
            var mind = entMan.GetComponent<WGShipMindComponent>(scene.Map.Grid.Owner);

            // A wall with a window across the deck, so the camera sees into the far room.
            for (var y = -1; y < 3; y++)
                entMan.SpawnAttachedTo("ReinforcedWindow", scene.At(5.5f, y + 0.5f));
            var table = entMan.SpawnAttachedTo("Table", scene.At(7.5f));
            var far = entMan.SpawnAttachedTo("Poweredlight", scene.At(8.5f));
            var crew = entMan.SpawnAttachedTo("MobHuman", scene.At(6.5f));

            Assert.That(body.TryTouch(crew, far, WGShipTouch.Shush), Is.True);
            Assert.That(body.TryTouch(crew, far, WGShipTouch.Shush), Is.True);
            Assert.That(mind.Shushed, Has.Count.EqualTo(1), "Asking twice for quiet left two entries.");

            // With nobody in view, the way starts where the AI looks, outside the room.
            entMan.DeleteEntity(crew);

            Assert.That(body.TryGesture(scene.Ai, "WGGesturePoint", table), Is.EqualTo(WGGestureResult.Shushed));
            Assert.That(body.TryGesture(scene.Ai, "WGGestureFollowMe", table), Is.EqualTo(WGGestureResult.Shushed));
            Assert.That(body.TryGesture(scene.Ai, Nod), Is.EqualTo(WGGestureResult.Done), "The shush reached the next room.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A gesture that was refused doesn't count towards leaving somebody alone.</summary>
    [Test]
    public async Task ARefusedGestureSinglesNobodyOut()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var body = entMan.System<WGShipBodySystem>();
        var scene = await Build(pair);
        await server.WaitAssertion(() =>
        {
            body.Look();
            var mind = entMan.GetComponent<WGShipMindComponent>(scene.Map.Grid.Owner);
            var crew = entMan.SpawnAttachedTo("MobHuman", scene.At(2.5f));
            server.CfgMan.SetCVar(WGShipBodyCVars.Budget, 0);
            for (var i = 0; i < WGShipBodySystem.AtOnePerson + 1; i++)
                Assert.That(body.TryGesture(scene.Ai, "WGGestureShoo", crew), Is.EqualTo(WGGestureResult.TooSoon));

            Assert.That(mind.SingledOut, Is.Empty, "Refused gestures counted.");
            server.CfgMan.SetCVar(WGShipBodyCVars.Budget, WGShipBodyCVars.Budget.DefaultValue);
            Assert.That(body.TryGesture(scene.Ai, "WGGestureShoo", crew), Is.EqualTo(WGGestureResult.Done));
            Assert.That(mind.SingledOut[crew].Times, Has.Count.EqualTo(1));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>An attacker's place is boiled down to one of four sides, however far off it is.</summary>
    [Test]
    public void AnAttackerIsOnlyASide()
    {
        var hull = new Box2(-10f, -20f, 10f, 20f);
        Assert.That(WGShipBodySystem.HullSide(hull, new Vector2(300f, 40f)), Is.EqualTo(new Vector2(1f, 0f)));
        Assert.That(WGShipBodySystem.HullSide(hull, new Vector2(300f, 260f)), Is.EqualTo(new Vector2(1f, 0f)));
        Assert.That(WGShipBodySystem.HullSide(hull, new Vector2(12f, -700f)), Is.EqualTo(new Vector2(0f, -1f)));
    }

    /// <summary>A knock is heard on both sides of a wall, and the ship's mind feels it and can knock the rhythm back.</summary>
    [Test]
    public async Task AKnockReachesTheShipAndTheNextRoom()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var body = entMan.System<WGShipBodySystem>();
        var scene = await Build(pair);
        var listeners = await server.AddDummySessions(2);
        await server.WaitAssertion(() =>
        {
            // The real client is the ship here, to see what it feels.
            server.PlayerMan.SetAttachedEntity(scene.Player, null);
            server.PlayerMan.SetAttachedEntity(pair.Player!, scene.Ai);
            body.Look();
            Assert.That(body.TryGesture(scene.Ai, "WGGestureKnockBack"), Is.EqualTo(WGGestureResult.NoKnock));

            for (var y = -1; y < 3; y++)
                entMan.SpawnAttachedTo("WallSolid", scene.At(6.5f, y + 0.5f));
            var wall = entMan.SpawnAttachedTo("WallSolid", scene.At(8.5f));
            var near = entMan.SpawnAttachedTo("MobHuman", scene.At(7.5f));
            var far = entMan.SpawnAttachedTo("MobHuman", scene.At(9.5f));
            server.PlayerMan.SetAttachedEntity(listeners[0], near);
            server.PlayerMan.SetAttachedEntity(listeners[1], far);

            var sounds = entMan.Count<AudioComponent>();
            Assert.That(body.TryTouch(near, wall, WGShipTouch.Knock), Is.True);
            Assert.That(entMan.Count<AudioComponent>(), Is.EqualTo(sounds + 2), "The knock isn't heard once on each side.");
            Assert.That(body.TryTouch(near, near, WGShipTouch.Knock), Is.False, "Someone knocked on themselves.");
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
            Assert.That(client.System<WGShipBodyClientSystem>().Marks, Has.Count.EqualTo(1), "The ship's mind felt no knock."));
        await server.WaitAssertion(() =>
        {
            Assert.That(body.TryGesture(scene.Ai, "WGGestureKnockBack"), Is.EqualTo(WGGestureResult.Done));
            server.PlayerMan.SetAttachedEntity(pair.Player!, null);
        });
        await pair.CleanReturnAsync();
    }
}
