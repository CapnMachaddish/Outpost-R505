#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.DockingTube;
using Content.Server._WG.DockingTube;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._WG.AsteroidMining;
using Content.Shared._WG.DockingTube;
using Content.Shared.Damage;
using Content.Shared.Doors.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Shuttles.Components;
using Robust.Client.GameObjects;
using Robust.Client.ResourceManagement;
using Robust.Shared.Audio;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations;

namespace Content.IntegrationTests.Tests._WG.DockingTube;

// The port at the front, pushing things aside, the seconds a torn passage lasts, the two models and the looks.
public sealed partial class WGDockingTubeTest
{
    private static readonly WGDockingTubePiece[] Pieces =
    {
        WGDockingTubePiece.Hatch, WGDockingTubePiece.Section, WGDockingTubePiece.End, WGDockingTubePiece.Port,
    };

    /// <summary>What only a boarding tube's style has.</summary>
    private static readonly WGDockingTubePiece[] Boarding = { WGDockingTubePiece.Cut, WGDockingTubePiece.Collar };

    /// <summary>Every look names sprites, states, sounds, an effect and a floor that exist.</summary>
    [Test]
    public async Task EveryStyleIsComplete()
    {
        await using var pair = await PoolManager.GetServerClient();
        var client = pair.Client;
        var protos = client.ResolveDependency<IPrototypeManager>();
        await client.WaitAssertion(() =>
        {
            var cache = client.ResolveDependency<IResourceCache>();
            var files = client.ResolveDependency<IResourceManager>();
            var tiles = client.ResolveDependency<ITileDefinitionManager>();
            var styles = protos.EnumeratePrototypes<WGDockingTubeStylePrototype>().ToList();
            Assert.That(styles, Is.Not.Empty);
            Assert.Multiple(() =>
            {
                foreach (var style in styles)
                {
                    foreach (var kind in Pieces.Concat(Boarding.Where(_ => style.Cut != null && style.Collar != null)))
                    {
                        var piece = style.GetPiece(kind);
                        var where = $"{style.ID}, {kind}";
                        Assert.That(piece.Layers, Is.Not.Empty, where);
                        var door = kind is WGDockingTubePiece.Hatch or WGDockingTubePiece.Port;
                        Assert.That(piece.Layers.Count(layer => layer.Door), Is.EqualTo(door ? 1 : 0), $"{where}: door layers");
                        foreach (var layer in piece.Layers)
                        {
                            var data = layer.Layer;
                            Assert.That(data.RsiPath, Is.Not.Null, $"{where}: a layer names no RSI");
                            if (!cache.TryGetResource<RSIResource>(SpriteSpecifierSerializer.TextureRoot / data.RsiPath!, out var rsi))
                            {
                                Assert.Fail($"{where}: no {data.RsiPath}");
                                continue;
                            }

                            var states = layer.Door ? new[] { data.State!, "closed", "open", "opening", "closing" } : new[] { data.State! };
                            foreach (var state in states)
                            {
                                Assert.That(rsi.RSI.TryGetState(state, out _), Is.True, $"{where}: {data.RsiPath} has no state {state}");
                            }
                        }
                    }

                    Assert.That(tiles.TryGetDefinition(style.Floor.Id, out var floor), Is.True, $"{style.ID}: floor");
                    Assert.That(((ContentTileDefinition) floor!).DeconstructTools, Is.Empty, $"{style.ID}: a tool lifts its floor");
                    Assert.That(style.TearEffect == null || protos.HasIndex(style.TearEffect), Is.True, $"{style.ID}: tear effect");
                    foreach (var sound in new[] { style.StepSound, style.MoveSound, style.DenySound, style.StrainSound, style.TearSound, style.LeakSound, style.AlarmSound }
                                 .Concat(new[] { style.ClampSound, style.CutSound, style.BreachSound, style.KlaxonSound }.Where(_ => style.Cut != null)))
                    {
                        var paths = sound switch
                        {
                            SoundPathSpecifier path => new[] { path.Path },
                            SoundCollectionSpecifier { Collection: { } collection } => protos.Index<SoundCollectionPrototype>(collection).PickFiles.ToArray(),
                            _ => [],
                        };
                        Assert.That(paths, Is.Not.Empty, $"{style.ID}: a sound names no file");
                        foreach (var path in paths)
                        {
                            Assert.That(files.ContentFileExists(path), Is.True, $"{style.ID}: no {path}");
                        }
                    }
                }
            });
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A tube is drawn in its ship's radar colour, made readable, and follows it when it changes.</summary>
    [Test]
    public async Task TakesTheShipsColour()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var ship = await MakeShip(pair, map.MapId, new Vector2(100, 100), Angle.Zero);
        await server.WaitPost(() =>
        {
            server.System<ShuttleSystem>().SetIFFColor(ship.Grid, Color.Red);
            var person = entMan.SpawnAttachedTo("MobHuman", At(ship.Grid, new Vector2i(3, 1)));
            server.PlayerMan.SetAttachedEntity(pair.Player!, person);
        });
        await pair.RunTicksSync(30);
        await Extend(pair, ship);
        await pair.RunTicksSync(30);
        var style = client.ResolveDependency<IPrototypeManager>().Index<WGDockingTubeStylePrototype>("WGDockingTubeStyleStandard");
        foreach (var color in new[] { Color.Red, Color.FromHex("#101040"), Color.White })
        {
            await server.WaitPost(() => server.System<ShuttleSystem>().SetIFFColor(ship.Grid, color));
            await pair.RunTicksSync(20);
            await client.WaitAssertion(() =>
            {
                client.System<WGDockingTubeVisualizerSystem>().FrameUpdate(1f);
                var expected = WGDockingTubeStyleSystem.Readable(color, style.FallbackColor);
                foreach (var piece in new[] { ship.Tube.Owner, ship.Tube.Comp.Sections[0], ship.Tube.Comp.FittedPort!.Value })
                {
                    var uid = pair.ToClientUid(piece);
                    Assert.That(client.EntMan.GetComponent<WGDockingTubeDrawnComponent>(uid).Color, Is.EqualTo(expected), $"{color} on {piece}");
                    var sprite = client.EntMan.GetComponent<SpriteComponent>(uid);
                    Assert.That(sprite.AllLayers.Any(layer => layer.Visible && layer.Color == expected), Is.True, $"{color} isn't drawn on {piece}");
                }

                var hsv = Color.ToHsv(expected);
                Assert.That(hsv.Z, Is.GreaterThanOrEqualTo(0.59f), "Too dark to see.");
                Assert.That(hsv.Y, Is.GreaterThan(0.2f), "A bare white tube.");
            });
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>The port is on the last tile at every step out and in, and the passage never has an open end.</summary>
    [TestCase("WGDockingTube", 4)]
    [TestCase("WGDockingTubeLong", 8)]
    public async Task ThePortRidesAtTheFront(string proto, int reach)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var ship = await MakeShip(pair, map.MapId, new Vector2(100, 100), Angle.Zero, proto: proto);
        var tubes = server.System<WGDockingTubeSystem>();
        var seen = new HashSet<int>();
        await server.WaitPost(() => tubes.TryExtend(ship.Tube));
        for (var i = 0; i < 200 && ship.Tube.Comp.State != WGDockingTubeState.Out; i++)
        {
            await pair.RunTicksSync(6);
            await server.WaitAssertion(Check);
        }

        Assert.That(seen, Has.Count.EqualTo(reach));
        await server.WaitAssertion(() => Assert.That(tubes.TryRetract(ship.Tube), Is.True));
        for (var i = 0; i < 80 && ship.Tube.Comp.State != WGDockingTubeState.Stowed; i++)
        {
            await pair.RunTicksSync(6);
            await server.WaitAssertion(Check);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(ship.Tube.Comp.State, Is.EqualTo(WGDockingTubeState.Stowed));
            Assert.That(ship.Tube.Comp.FittedPort, Is.Null);
            AssertNoLeftovers(server);
        });
        await pair.CleanReturnAsync();

        void Check()
        {
            var length = ship.Tube.Comp.Sections.Count;
            if (length == 0)
                return;

            seen.Add(length);
            var port = server.EntMan.GetComponent<TransformComponent>(ship.Tube.Comp.FittedPort!.Value);
            Assert.That(port.Anchored, Is.True);
            Assert.That(port.LocalPosition, Is.EqualTo(new Vector2(3.5f, 0.5f - length)), "The port isn't at the front.");
        }
    }

    /// <summary>A pilot may dock the port on its way out. It stays at that length and fills.</summary>
    [Test]
    public async Task DockingStopsItWhereItIs()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var ship = await MakeShip(pair, map.MapId, new Vector2(100, 100), Angle.Zero);
        await server.WaitPost(() => server.System<WGDockingTubeSystem>().TryExtend(ship.Tube));
        for (var i = 0; i < 200 && ship.Tube.Comp.Sections.Count < 2; i++)
            await pair.RunTicksSync(1);

        (EntityUid Grid, EntityUid Dock) deck = default;
        await server.WaitPost(() => deck = Deck(server, ship.Grid, new Vector2(3f, -3.1f)));
        await Join(pair, ship, deck.Dock);
        await pair.RunSeconds(15);
        await server.WaitAssertion(() =>
        {
            Assert.That(ship.Tube.Comp.State, Is.EqualTo(WGDockingTubeState.Out));
            Assert.That(ship.Tube.Comp.Sections, Has.Count.EqualTo(2));
            Assert.That(server.EntMan.GetComponent<DockingComponent>(deck.Dock).Docked, Is.True);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>People and things adrift in its path are slid aside unhurt, and it goes out to its full length.</summary>
    [Test]
    public async Task PushesWhatIsAdriftAside()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var ship = await MakeShip(pair, map.MapId, new Vector2(100, 100), Angle.Zero);
        var things = new List<EntityUid>();
        var hurt = new Dictionary<EntityUid, FixedPoint2>();
        await server.WaitPost(() =>
        {
            foreach (var (id, tile) in new[] { ("MobHuman", 1), ("Crowbar", 2), ("CrateGenericSteel", 3), ("MobHuman", 4), ("MechRipley", 4) })
            {
                var uid = entMan.Spawn(id, new MapCoordinates(new Vector2(103.45f, 100.5f - tile), map.MapId));
                things.Add(uid);
                hurt[uid] = Blows(uid);
            }
        });
        await Extend(pair, ship);
        await pair.RunSeconds(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(ship.Tube.Comp.Sections, Has.Count.EqualTo(4));
            foreach (var uid in things)
            {
                var xform = entMan.GetComponent<TransformComponent>(uid);
                var at = server.System<SharedTransformSystem>().GetWorldPosition(uid) - new Vector2(100, 100);
                Assert.That(xform.GridUid, Is.Null, $"{entMan.ToPrettyString(uid)} is in the passage.");
                Assert.That(at.Y, Is.LessThan(0f), $"{entMan.ToPrettyString(uid)} was pushed through the hull.");
                Assert.That(at.Length(), Is.LessThan(12f), $"{entMan.ToPrettyString(uid)} was sent flying.");
                Assert.That(Blows(uid), Is.EqualTo(hurt[uid]), $"{entMan.ToPrettyString(uid)} was hurt.");
                Assert.That(entMan.GetComponent<PhysicsComponent>(uid).LinearVelocity.Length(), Is.LessThan(1f), $"{entMan.ToPrettyString(uid)} drifts on.");
            }
        });
        await pair.CleanReturnAsync();

        // Not what the vacuum does to them.
        FixedPoint2 Blows(EntityUid uid)
        {
            var damage = entMan.GetComponentOrNull<DamageableComponent>(uid)?.Damage.DamageDict;
            return damage == null ? 0 : damage.GetValueOrDefault("Slash") + damage.GetValueOrDefault("Piercing") + damage.GetValueOrDefault("Structural");
        }
    }

    /// <summary>With a hull on both sides and in front, a person has nowhere to go: it stops short of them.</summary>
    [Test]
    public async Task StopsForSomeoneBoxedIn()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var map = await pair.CreateTestMap();
        var ship = await MakeShip(pair, map.MapId, new Vector2(100, 100), Angle.Zero);
        EntityUid person = default;
        var at = new Vector2(103.5f, 98.5f);
        await server.WaitPost(() =>
        {
            // A hull a little way off on each side of the second tile, and one in front.
            foreach (var (corner, wide, high) in new[] { (new Vector2(101.8f, 97.5f), 1, 2), (new Vector2(104.2f, 97.5f), 1, 2), (new Vector2(102f, 95.95f), 3, 1) })
            {
                var hull = maps.CreateGridEntity(map.MapId);
                for (var x = 0; x < wide; x++)
                {
                    for (var y = 0; y < high; y++)
                        maps.SetTile(hull.Owner, hull.Comp, new Vector2i(x, y), new Tile(1));
                }

                server.System<SharedTransformSystem>().SetWorldPosition(hull, corner);
            }

            person = entMan.Spawn("MobHuman", new MapCoordinates(at, map.MapId));
            server.System<WGDockingTubeSystem>().TryExtend(ship.Tube);
        });
        await pair.RunSeconds(18);
        await server.WaitAssertion(() =>
        {
            Assert.That(ship.Tube.Comp.State, Is.EqualTo(WGDockingTubeState.Out));
            Assert.That(ship.Tube.Comp.Sections.Count, Is.EqualTo(1));
            Assert.That((server.System<SharedTransformSystem>().GetWorldPosition(person) - at).Length(), Is.LessThan(1.2f), "They were pushed into a hull.");
            Assert.That(entMan.GetComponent<TransformComponent>(person).GridUid, Is.Null);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A torn passage casts off and lasts five seconds with both ends shut and its air running out. Whoever is inside can
    /// open the hatch or the port by hand, which the port allows at no other time.
    /// </summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task ATornPassageLeaksBeforeItGoes(bool shot)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var ship = await MakeShip(pair, map.MapId, new Vector2(100, 100), Angle.Zero);
        await Extend(pair, ship);
        (EntityUid Grid, EntityUid Dock) deck = default;
        EntityUid person = default;
        await server.WaitPost(() => deck = Deck(server, ship.Grid, new Vector2(3f, -5.1f)));
        await Join(pair, ship, deck.Dock);
        await pair.RunSeconds(2);
        var port = ship.Tube.Comp.FittedPort!.Value;
        await server.WaitAssertion(() =>
        {
            person = entMan.SpawnAttachedTo("MobHuman", At(ship.Grid, new Vector2i(3, -3)));
            if (shot)
                entMan.DeleteEntity(ship.Tube.Comp.Sections[0]);
            else
                server.System<ShuttleSystem>().FTLToCoordinates(deck.Grid, entMan.GetComponent<ShuttleComponent>(deck.Grid),
                    new EntityCoordinates(map.MapUid, new Vector2(3000, 3000)), Angle.Zero, 5.5f, 5f);
        });
        await pair.RunSeconds(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(ship.Tube.Comp.State, Is.EqualTo(WGDockingTubeState.Leaking));
            Assert.That(ship.Tube.Comp.Torn, Is.True);
            Assert.That(entMan.GetComponent<DockingComponent>(deck.Dock).Docked, Is.False, "It holds on to the other ship.");
            Assert.That(entMan.GetComponent<TransformComponent>(person).GridUid, Is.EqualTo(ship.Grid.Owner), "The passage is gone already.");
            Assert.That(entMan.GetComponent<DoorComponent>(port).State, Is.EqualTo(DoorState.Closed));
            Assert.That(entMan.GetComponent<DoorComponent>(ship.Tube).State, Is.EqualTo(DoorState.Closed));
            Assert.That(entMan.GetComponent<WGDockingHatchComponent>(ship.Tube).Locked, Is.False, "They can't open the hatch.");
            Assert.That(server.System<WGDockingTubeSystem>().TryRetract(ship.Tube), Is.False);
            var args = new ActivateInWorldEvent(person, port, true);
            entMan.EventBus.RaiseLocalEvent(port, args);
            Assert.That(entMan.GetComponent<DoorComponent>(port).State, Is.EqualTo(DoorState.Opening), "They can't open the port.");
        });
        await pair.RunSeconds(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(ship.Tube.Comp.State, Is.EqualTo(WGDockingTubeState.Stowed));
            Assert.That(entMan.GetComponent<TransformComponent>(person).GridUid, Is.Null);
            Assert.That(entMan.GetComponent<WGDockingTubeVisualsComponent>(ship.Tube).Look, Is.EqualTo(WGDockingTubeLook.Torn));
            AssertNoLeftovers(server);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>While the drive spools up, an empty passage casts off and comes in, and isn't torn.</summary>
    [TestCase("WGDockingTube", 8f)]
    [TestCase("WGDockingTubeLong", 3f)]
    public async Task AnEmptyPassageComesInForAJump(string proto, float spool)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var ship = await MakeShip(pair, map.MapId, new Vector2(100, 100), Angle.Zero, proto: proto);
        await Extend(pair, ship);
        (EntityUid Grid, EntityUid Dock) deck = default;
        await server.WaitPost(() => deck = Deck(server, ship.Grid, new Vector2(3f, -1.1f - ship.Tube.Comp.Reach)));
        await Join(pair, ship, deck.Dock);
        await pair.RunSeconds(1);
        await server.WaitPost(() => server.System<ShuttleSystem>().FTLToCoordinates(ship.Grid, entMan.GetComponent<ShuttleComponent>(ship.Grid),
            new EntityCoordinates(map.MapUid, new Vector2(3000, 3000)), Angle.Zero, spool, 5f));
        await pair.RunSeconds(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<DockingComponent>(deck.Dock).Docked, Is.False);
            Assert.That(ship.Tube.Comp.State, Is.EqualTo(WGDockingTubeState.Retracting));
        });
        await pair.RunSeconds(spool + 1f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<FTLComponent>(ship.Grid).State, Is.Not.EqualTo(Content.Shared.Shuttles.Systems.FTLState.Starting), "Precondition: the ship has gone.");
            Assert.That(ship.Tube.Comp.State, Is.EqualTo(WGDockingTubeState.Stowed));
            Assert.That(ship.Tube.Comp.Torn, Is.False);
            Assert.That(entMan.HasComponent<FTLComponent>(deck.Grid), Is.False);
            AssertNoLeftovers(server);
        });
        await pair.RunSeconds(8);
        await pair.CleanReturnAsync();
    }

    /// <summary>Hand weapons do nothing or little to a passage's wall; heavy ones go straight through.</summary>
    [TestCase("Piercing", 20, 0f, 40, false)] // a pistol, two magazines
    [TestCase("Slash", 20, 0f, 40, false)] // a knife
    [TestCase("Heat", 15, 0f, 40, false)] // a laser
    [TestCase("Piercing", 65, 100f, 1, true)] // a .50 round
    [TestCase("Structural", 200, 0f, 1, true)] // the smallest ship missile
    public async Task WhatItTakesToTearIt(string type, int amount, float structural, int hits, bool tears)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var ship = await MakeShip(pair, map.MapId, new Vector2(100, 100), Angle.Zero, air: false);
        await Extend(pair, ship);
        await server.WaitPost(() =>
        {
            var damage = new DamageSpecifier { DamageDict = { [type] = amount } };
            if (structural > 0f)
                damage.DamageDict["Structural"] = structural;
            for (var i = 0; i < hits && !server.EntMan.Deleted(ship.Tube.Comp.Sections[1]); i++)
                server.System<DamageableSystem>().TryChangeDamage(ship.Tube.Comp.Sections[1], damage);
        });
        await pair.RunSeconds(1);
        Assert.That(ship.Tube.Comp.Torn, Is.EqualTo(tears));
        await pair.CleanReturnAsync();
    }

    /// <summary>An asteroid in the way is called one.</summary>
    [Test]
    public async Task StopsForAnAsteroid()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var maps = server.System<SharedMapSystem>();
        var map = await pair.CreateTestMap();
        var ship = await MakeShip(pair, map.MapId, new Vector2(100, 100), Angle.Zero, air: false);
        await server.WaitPost(() =>
        {
            var rock = maps.CreateGridEntity(map.MapId);
            maps.SetTile(rock.Owner, rock.Comp, Vector2i.Zero, new Tile(1));
            server.EntMan.EnsureComponent<WGAsteroidGridVisualsComponent>(rock);
            server.System<SharedTransformSystem>().SetWorldPosition(rock, new Vector2(103.2f, 96.7f));
        });
        await Extend(pair, ship);
        Assert.That(ship.Tube.Comp.Sections, Has.Count.EqualTo(2));
        await pair.CleanReturnAsync();
    }
}
