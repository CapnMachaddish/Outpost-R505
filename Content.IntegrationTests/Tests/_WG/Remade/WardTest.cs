#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._Crescent.ShipShields;
using Content.Server._WG.Remade.Director;
using Content.Server._WG.Remade.Monolith;
using Content.Server._WG.Remade.Ward;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._Crescent.ShipShields;
using Content.Shared._Mono.SpaceArtillery;
using Content.Shared._WG.Remade;
using Content.Shared._WG.Remade.Ward;
using Content.Shared._WG.ShipShields;
using Content.Shared.CCVar;
using Content.Shared.Projectiles;
using Content.Shared.Tiles;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._WG.Remade;

/// <summary>The Ward gift: the stone as a ship shield generator, its dial, its climb, and what a rooted stone does.</summary>
[TestFixture]
public sealed class WardTest
{
    private const string Scion = "WGMonolithScion";

    private static EntityCoordinates At(TestMapData map, float x, float y) => WGRemadeDirectorTest.At(map, x, y);

    private static Entity<WGMonolithComponent> SpawnScion(IEntityManager entMan, EntityCoordinates at, float resonance)
    {
        var uid = entMan.SpawnAttachedTo(Scion, at);
        entMan.RemoveComponent<WGRemadeDirectorComponent>(uid);
        var comp = entMan.GetComponent<WGMonolithComponent>(uid);
        comp.Resonance = resonance;
        return (uid, comp);
    }

    [Test]
    public async Task WardSetsHowHardTheShieldIsToBreak()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var monoliths = entMan.System<WGMonolithSystem>();
        Entity<WGMonolithComponent> scion = default;
        float fortress = 0f;

        await server.WaitPost(() =>
        {
            WGRemadeDirectorTest.LayDeck(pair, map);
            scion = SpawnScion(entMan, At(map, 0, 0), 20f);
            var biggest = entMan.SpawnAttachedTo("ShieldGeneratorPOI", At(map, 8, 8));
            fortress = entMan.GetComponent<ShipShieldEmitterComponent>(biggest).DamageLimit;
            entMan.DeleteEntity(biggest);
            Assert.That(monoliths.GetDial(scion, WGGift.Ward), Is.Zero, "the Ward starts up.");
            monoliths.SetDial(scion, WGGift.Ward, 0.5f);
        });
        await pair.RunSeconds(4f);

        await server.WaitAssertion(() =>
        {
            var emitter = entMan.GetComponent<ShipShieldEmitterComponent>(scion);
            var half = WGMonolithMath.WardStrength(0.5f, scion.Comp!.Resonance);
            Assert.That(emitter.DamageLimit, Is.EqualTo(half).Within(half * 0.01f), "the shield's strength isn't what the dial and resonance give.");
            Assert.That(emitter.DamageLimit, Is.GreaterThan(fortress), "the stone's shield is no stronger than the strongest ship generator.");
            Assert.That(emitter.Shield, Is.Not.Null, "the stone raised no field.");
            Assert.That(entMan.GetComponent<ShipShieldedComponent>(map.Grid.Owner).Source, Is.EqualTo(scion.Owner));
            Assert.That(entMan.GetComponent<ApcPowerReceiverComponent>(scion).Load, Is.Zero, "the stone's shield draws power.");
            monoliths.SetDial(scion, WGGift.Ward, 1f);
        });
        await pair.RunSeconds(2f);

        await server.WaitAssertion(() =>
        {
            var emitter = entMan.GetComponent<ShipShieldEmitterComponent>(scion);
            var full = WGMonolithMath.WardStrength(1f, scion.Comp!.Resonance);
            Assert.That(emitter.DamageLimit, Is.EqualTo(full).Within(full * 0.01f));
            Assert.That(emitter.HealPerSecond, Is.EqualTo(WGMonolithMath.WardMendRate(1f, scion.Comp!.Resonance)).Within(50f));
            scion.Comp!.Resonance = 60f;
        });
        await pair.RunSeconds(2f);

        await server.WaitAssertion(() =>
        {
            var emitter = entMan.GetComponent<ShipShieldEmitterComponent>(scion);
            Assert.That(emitter.DamageLimit, Is.GreaterThan(WGMonolithMath.WardStrength(1f, 50f)), "resonance added nothing to the shield.");

            monoliths.SetDial(scion, WGGift.Ward, 0f);
        });
        await pair.RunSeconds(4f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<ShipShieldEmitterComponent>(scion).Shield, Is.Null, "the field stayed up with the dial off.");
            entMan.DeleteEntity(scion);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A Ward keeps its damage fraction and any overload across a trip through zero on the dial.</summary>
    [TestCase(1f, false)]
    [TestCase(0.5f, false)]
    [TestCase(1f, true)]
    public async Task WardDialPreservesImpactDamage(float restoredDial, bool overload)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var monoliths = entities.System<WGMonolithSystem>();
        var shields = entities.System<ShipShieldsSystem>();
        Entity<WGMonolithComponent> scion = default;
        await server.WaitPost(() =>
        {
            WGRemadeDirectorTest.LayDeck(pair, map);
            scion = SpawnScion(entities, At(map, 0, 0), 20f);
            entities.System<SharedTransformSystem>().AnchorEntity(scion.Owner);
            monoliths.SetDial(scion, WGGift.Ward, 1f);
        });
        await pair.RunSeconds(4f);

        await server.WaitAssertion(() =>
        {
            var emitter = entities.GetComponent<ShipShieldEmitterComponent>(scion);
            var point = entities.System<SharedTransformSystem>().GetWorldPosition(map.Grid.Owner);
            var energy = emitter.DamageLimit * (overload ? 2f : 1f);
            var left = shields.AbsorbWolfgateCollision(map.Grid.Owner, point, energy, 1f, ramming: true);
            Assert.That(left, Is.EqualTo(energy * 0.5f).Within(1f));
            Assert.That(emitter.OverloadAccumulator > 0f, Is.EqualTo(overload));
            monoliths.SetDial(scion, WGGift.Ward, 0f);
        });
        await pair.RunSeconds(2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<ShipShieldEmitterComponent>(scion).Shield, Is.Null);
            monoliths.SetDial(scion, WGGift.Ward, restoredDial);
        });
        await pair.RunSeconds(3f);
        await server.WaitAssertion(() =>
        {
            var emitter = entities.GetComponent<ShipShieldEmitterComponent>(scion);
            // Five seconds of natural mending should leave most of the original damage.
            var fraction = overload ? 1f : 0.5f;
            Assert.That(emitter.Damage / emitter.DamageLimit, Is.InRange(fraction - 0.1f, fraction));
            Assert.That(emitter.OverloadAccumulator > 0f, Is.EqualTo(overload));
            Assert.That(emitter.Recharging, Is.EqualTo(overload));
            Assert.That(emitter.Shield == null, Is.EqualTo(overload));
            entities.DeleteEntity(scion);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WardAddsToTheClimb()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var monoliths = entMan.System<WGMonolithSystem>();
        Entity<WGMonolithComponent> plain = default, warded = default;

        await server.WaitPost(() =>
        {
            WGRemadeDirectorTest.LayDeck(pair, map);
            plain = SpawnScion(entMan, At(map, -15, 0), 0f);
            warded = SpawnScion(entMan, At(map, 15, 0), 0f);
            monoliths.SetDial(plain, WGGift.Power, 0.5f);
            monoliths.SetDial(warded, WGGift.Power, 0.5f);
            monoliths.SetDial(warded, WGGift.Ward, 0.5f);
            Assert.That(monoliths.EffectiveDraw(warded), Is.GreaterThan(monoliths.EffectiveDraw(plain)));
        });
        await pair.RunSeconds(60f);

        await server.WaitAssertion(() =>
        {
            Assert.That(plain.Comp!.Resonance, Is.GreaterThan(0f));
            Assert.That(warded.Comp!.Resonance, Is.GreaterThan(plain.Comp!.Resonance * 1.4f),
                $"a Ward dial climbed {warded.Comp!.Resonance} against {plain.Comp!.Resonance} without it.");
            entMan.DeleteEntity(plain);
            entMan.DeleteEntity(warded);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AStationBarsTheWard()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var monoliths = entMan.System<WGMonolithSystem>();
        Entity<WGMonolithComponent> scion = default;

        await server.WaitPost(() =>
        {
            WGRemadeDirectorTest.LayDeck(pair, map);
            entMan.EnsureComponent<Content.Server._WG.Remade.Corruption.WGRemadeSanctuaryComponent>(map.Grid.Owner);
            scion = SpawnScion(entMan, At(map, 0, 0), 100f);
            monoliths.SetDial(scion, WGGift.Ward, 1f);
        });
        await pair.RunSeconds(5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(monoliths.IsBarred(scion), Is.True, "the test grid isn't a sanctuary.");
            Assert.That(monoliths.GetDial(scion, WGGift.Ward), Is.Zero);
            Assert.That(entMan.GetComponent<ShipShieldEmitterComponent>(scion).Shield, Is.Null, "a stone on a sanctuary grid raised a field.");
            Assert.That(entMan.System<WGWardSystem>().IsWalled(scion), Is.False, "a stone on a sanctuary grid raised a wall.");
            entMan.DeleteEntity(scion);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Spawns a small dynamic ship at a world position, flying at a velocity.</summary>
    private static EntityUid SpawnShip(TestPair pair, TestMapData map, Vector2 at, Vector2 velocity)
    {
        var entMan = pair.Server.EntMan;
        var maps = entMan.System<SharedMapSystem>();
        var grid = maps.CreateGridEntity(map.MapId);
        for (var x = 0; x < 3; x++)
        for (var y = 0; y < 3; y++)
            maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), map.Tile.Tile);

        var physics = entMan.System<SharedPhysicsSystem>();
        var body = entMan.GetComponent<PhysicsComponent>(grid.Owner);
        physics.SetBodyType(grid.Owner, BodyType.Dynamic, body: body);
        physics.SetFixedRotation(grid.Owner, false, body: body);
        entMan.System<SharedTransformSystem>().SetWorldPosition(grid.Owner, at);
        physics.SetLinearVelocity(grid.Owner, velocity, body: body);
        return grid.Owner;
    }

    [Test]
    public async Task ARootedStoneStopsShipsAndShipGunsButLetsPeopleCross()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var transforms = entMan.System<SharedTransformSystem>();
        var physics = entMan.System<SharedPhysicsSystem>();
        Entity<WGMonolithComponent> scion = default;
        EntityUid ship = default, walker = default, round = default;
        var radius = 0f;

        await server.WaitPost(() =>
        {
            // Friction would damp a ship to a stop in the vacuum.
            server.CfgMan.SetCVar(CCVars.MinFriction, 0f);
            server.CfgMan.SetCVar(CCVars.AirFriction, 0f);
            server.CfgMan.SetCVar(CCVars.OffgridFriction, 0f);
            WGRemadeDirectorTest.LayDeck(pair, map);
            // Rapture: a field, but no wall yet.
            scion = SpawnScion(entMan, At(map, 0, 0), 90f);
            entMan.System<WGMonolithSystem>().SetDial(scion, WGGift.Ward, 1f);
        });
        await pair.RunSeconds(4f);

        await server.WaitPost(() =>
        {
            var emitter = entMan.GetComponent<ShipShieldEmitterComponent>(scion);
            Assert.That(emitter.Shield, Is.Not.Null, "no field to measure.");
            var contours = entMan.GetComponent<WGShipShieldVisualsComponent>(emitter.Shield!.Value).Contours;
            radius = contours.SelectMany(contour => contour).Max(point => point.X);
            Assert.That(entMan.System<WGWardSystem>().IsWalled(scion), Is.False, "a stone short of the Crescendo raised a wall.");
            ship = SpawnShip(pair, map, new Vector2(radius + 25f, 0f), new Vector2(-8f, 0f));
        });
        await pair.RunSeconds(12f);

        await server.WaitAssertion(() =>
        {
            var x = transforms.GetWorldPosition(ship).X;
            Assert.That(x, Is.LessThan(radius - 3f), $"the control ship didn't fly into an unwalled shield (x {x}, shield {radius}).");
            transforms.SetWorldPosition(ship, new Vector2(radius + 25f, 0f));
            physics.SetLinearVelocity(ship, new Vector2(-8f, 0f));
            physics.SetAngularVelocity(ship, 0f);

            // Now it roots.
            scion.Comp!.Resonance = 100f;
        });
        await pair.RunSeconds(4f);

        await server.WaitAssertion(() =>
        {
            Assert.That(scion.Comp!.Stage, Is.EqualTo(WGMonolithStage.Crescendo));
            var emitter = entMan.GetComponent<ShipShieldEmitterComponent>(scion);
            Assert.That(emitter.Shield, Is.Not.Null);
            Assert.That(emitter.DamageLimit, Is.EqualTo(WGMonolithMath.WardRootedCapacity));
            var ward = entMan.GetComponent<WGWardComponent>(scion);
            Assert.That(entMan.System<WGWardSystem>().IsWalled(scion), Is.True, "a rooted stone raised no wall.");
            Assert.That(ward.Friendly, Does.Contain(map.Grid.Owner));
            Assert.That(ward.Friendly, Does.Not.Contain(ship));
            transforms.SetWorldPosition(ship, new Vector2(radius + 25f, 0f));
            physics.SetLinearVelocity(ship, new Vector2(-8f, 0f));
            physics.SetAngularVelocity(ship, 0f);
            walker = entMan.SpawnAttachedTo("MobCarp", new EntityCoordinates(map.MapUid, new Vector2(radius + 6f, 6f)));
            physics.SetLinearVelocity(walker, new Vector2(-12f, 0f));

            // A ship's shell fired at the stone from outside.
            round = entMan.SpawnAttachedTo("BulletDebugZoom", new EntityCoordinates(map.MapUid, new Vector2(-radius - 40f, 0f)));
            entMan.EnsureComponent<ShipWeaponProjectileComponent>(round);
            physics.SetLinearVelocity(round, new Vector2(120f, 0f));
            entMan.GetComponent<ShipShieldEmitterComponent>(scion).Damage = 5_000_000f;
        });
        await pair.RunSeconds(12f);

        await server.WaitAssertion(() =>
        {
            var x = transforms.GetWorldPosition(ship).X;
            Assert.That(x, Is.GreaterThan(radius - 1f), $"a second ship flew inside a rooted stone's shield (x {x}, shield {radius}, turned back {entMan.GetComponent<WGWardComponent>(scion).Turned} times).");
            Assert.That(transforms.GetWorldPosition(walker).X, Is.LessThan(radius - 2f), "a mob couldn't cross a rooted stone's shield.");
            Assert.That(entMan.Deleted(round) || entMan.GetComponent<ProjectileComponent>(round).ProjectileSpent, Is.True,
                "a ship's shell got through a rooted stone's shield.");

            var emitter = entMan.GetComponent<ShipShieldEmitterComponent>(scion);
            Assert.That(emitter.Shield, Is.Not.Null, "the rooted stone's field fell.");
            Assert.That(emitter.Damage, Is.Zero, "a rooted stone's shield kept damage.");
            entMan.DeleteEntity(scion);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Raises a shield hit on a grid as if fired by a weapon.</summary>
    private static void Hit(IEntityManager entMan, EntityUid grid, EntityUid attacker, EntityUid weapon, int times)
    {
        for (var i = 0; i < times; i++)
        {
            var ev = new Content.Server._WG.ShipShields.WGShipShieldAttackedEvent(grid, attacker, null, weapon);
            entMan.EventBus.RaiseLocalEvent(grid, ref ev, true);
        }
    }

    [Test]
    public async Task ABreakingGunShattersTheWardEvenRooted()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var wards = entMan.System<WGWardSystem>();
        Entity<WGMonolithComponent> scion = default;
        WGWardComponent ward = default!;
        EntityUid lance = default, plain = default, attacker = default;

        await server.WaitPost(() =>
        {
            WGRemadeDirectorTest.LayDeck(pair, map);
            scion = SpawnScion(entMan, At(map, 0, 0), 20f);
            entMan.System<WGMonolithSystem>().SetDial(scion, WGGift.Ward, 1f);
            ward = entMan.GetComponent<WGWardComponent>(scion);
            ward.ShatterTime = TimeSpan.FromSeconds(4);
            var far = new MapCoordinates(new Vector2(500f, 0f), map.MapId);
            lance = entMan.Spawn("WGLatticeWardenLance", far);
            plain = entMan.Spawn(null, far);
            attacker = entMan.System<SharedMapSystem>().CreateGridEntity(map.MapId).Owner;
        });
        await pair.RunSeconds(4f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGWardBreakerComponent>(lance), Is.True, "the anchor lance doesn't break Wards.");
            Assert.That(entMan.GetComponent<ShipShieldEmitterComponent>(scion).Shield, Is.Not.Null, "the stone raised no field.");
            Hit(entMan, map.Grid.Owner, attacker, plain, 500);
            Assert.That(ward.Fracture, Is.Zero, "an ordinary gun cracked the Ward.");
            Hit(entMan, map.Grid.Owner, attacker, lance, (int) ward.FractureLimit - 1);
            Assert.That(wards.IsShattered(scion), Is.False, "the Ward shattered short of its limit.");
            Hit(entMan, map.Grid.Owner, attacker, lance, 1);
            Assert.That(wards.IsShattered(scion), Is.True, "the Ward didn't shatter at its limit.");
            Assert.That(entMan.GetComponent<ShipShieldEmitterComponent>(scion).Shield, Is.Null, "the field outlived the shatter.");
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<ShipShieldEmitterComponent>(scion).Shield, Is.Null, "a shattered Ward's field stayed up.");
        });
        await pair.RunSeconds(5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(wards.IsShattered(scion), Is.False);
            Assert.That(entMan.GetComponent<ShipShieldEmitterComponent>(scion).Shield, Is.Not.Null, "the Ward didn't come back after its shatter.");
            Hit(entMan, map.Grid.Owner, attacker, lance, 50);
        });
        await pair.RunSeconds((float) ward.FractureQuiet.TotalSeconds + 4f);

        await server.WaitAssertion(() =>
        {
            Assert.That(ward.Fracture, Is.LessThan(50f), "the cracks didn't close once the guns fell quiet.");
            ward.Fracture = 0f;
            scion.Comp!.Resonance = 100f;
        });
        await pair.RunSeconds(4f);

        await server.WaitAssertion(() =>
        {
            Assert.That(scion.Comp!.Stage, Is.EqualTo(WGMonolithStage.Crescendo));
            Assert.That(wards.IsWalled(scion), Is.True, "the rooted stone raised no wall.");
            Hit(entMan, map.Grid.Owner, attacker, lance, (int) ward.FractureLimit);
            Assert.That(wards.IsShattered(scion), Is.False, "a rooted Ward shattered at the loose limit.");
            Hit(entMan, map.Grid.Owner, attacker, lance, (int) (ward.RootedFractureLimit - ward.FractureLimit));
            Assert.That(wards.IsShattered(scion), Is.True, "a rooted Ward didn't shatter at its limit.");
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<ShipShieldEmitterComponent>(scion).Shield, Is.Null, "a shattered rooted Ward's field stayed up.");
            Assert.That(wards.IsWalled(scion), Is.False, "a shattered rooted Ward still holds ships out.");
            entMan.DeleteEntity(scion);
            entMan.DeleteEntity(lance);
            entMan.DeleteEntity(plain);
            entMan.DeleteEntity(attacker);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheStonesFieldIsMarkedForClientsAndAnOrdinaryShipFieldIsNot()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var monoliths = entMan.System<WGMonolithSystem>();
        Entity<WGMonolithComponent> scion = default;
        EntityUid ordinary = default, ordinaryShield = default;

        await server.WaitPost(() =>
        {
            WGRemadeDirectorTest.LayDeck(pair, map);
            scion = SpawnScion(entMan, At(map, 0, 0), 20f);
            monoliths.SetDial(scion, WGGift.Ward, 0.5f);

            // A plain ship generator on a ship of its own.
            var maps = entMan.System<SharedMapSystem>();
            var ship = maps.CreateGridEntity(map.MapId);
            entMan.System<SharedTransformSystem>().SetLocalPosition(ship.Owner, new Vector2(300f, 0f));
            for (var x = 0; x < 4; x++)
            for (var y = 0; y < 4; y++)
                maps.SetTile(ship.Owner, ship.Comp, new Vector2i(x, y), map.Tile.Tile);

            ordinary = entMan.SpawnAttachedTo("ShieldGeneratorPOI", new EntityCoordinates(ship.Owner, new Vector2(1.5f, 1.5f)));
        });
        await pair.RunSeconds(5f);

        EntityUid shield = default;
        await server.WaitAssertion(() =>
        {
            shield = entMan.GetComponent<ShipShieldEmitterComponent>(scion).Shield ?? default;
            Assert.That(shield, Is.Not.EqualTo(default(EntityUid)), "the stone raised no field.");
            var marked = entMan.GetComponent<WGWardFieldComponent>(shield);
            Assert.That(marked.Stage, Is.EqualTo(WGMonolithStage.Hymn));
            Assert.That(marked.Rooted, Is.False);

            ordinaryShield = entMan.GetComponent<ShipShieldEmitterComponent>(ordinary).Shield ?? default;
            if (ordinaryShield != default)
                Assert.That(entMan.HasComponent<WGWardFieldComponent>(ordinaryShield), Is.False, "an ordinary ship generator's field is marked as the Ward's.");

            scion.Comp!.Resonance = 100f;
        });
        await pair.RunSeconds(4f);

        await server.WaitAssertion(() =>
        {
            var field = entMan.GetComponent<ShipShieldEmitterComponent>(scion).Shield ?? default;
            var marked = entMan.GetComponent<WGWardFieldComponent>(field);
            Assert.That(marked.Stage, Is.EqualTo(WGMonolithStage.Crescendo));
            Assert.That(marked.Rooted, Is.True, "the rooted stone's field isn't marked rooted.");
            shield = field;
        });

        await client.WaitAssertion(() =>
        {
            var seen = client.EntMan.GetComponent<WGWardFieldComponent>(pair.ToClientUid(shield));
            Assert.That(seen.Rooted, Is.True, "the client doesn't know the field is rooted.");
            Assert.That(seen.Stage, Is.EqualTo(WGMonolithStage.Crescendo));
        });

        await server.WaitPost(() =>
        {
            entMan.DeleteEntity(scion);
            entMan.DeleteEntity(ordinary);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheWardsShaderParsesAndItsHardnessLooksHarder()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var protos = client.ProtoMan;
            var shader = protos.Index<Robust.Client.Graphics.ShaderPrototype>("WGRemadeWardField");
            Assert.That(shader, Is.Not.Null);

            // The headless client compiles no GL, but Robust's own shader parser runs, which catches bad syntax and unknown types.
            var resources = client.ResolveDependency<Robust.Shared.ContentPack.IResourceManager>();
            var parser = typeof(Robust.Client.Graphics.ShaderPrototype).Assembly.GetType("Robust.Client.Graphics.ShaderParser")!;
            var parse = parser.GetMethod("Parse", new[] { typeof(string), typeof(Robust.Shared.ContentPack.IResourceManager) })!;
            foreach (var path in new[] { "/Textures/_WG/Remade/Shaders/ward.swsl", "/Textures/_WG/Remade/Shaders/dread.swsl" })
            {
                using var stream = resources.ContentFileRead(path);
                using var reader = new System.IO.StreamReader(stream);
                var code = reader.ReadToEnd();
                try
                {
                    parse.Invoke(null, new object[] { code, resources });
                }
                catch (System.Reflection.TargetInvocationException e)
                {
                    Assert.Fail($"{path} doesn't parse: {e.InnerException?.Message}");
                }
            }

            // The field looks harder as the stone climbs, and fully hard only once rooted.
            var loose = new WGWardFieldComponent { Stage = WGMonolithStage.Growth };
            var harvest = new WGWardFieldComponent { Stage = WGMonolithStage.Harvest };
            var rooted = new WGWardFieldComponent { Stage = WGMonolithStage.Crescendo, Rooted = true };
            Assert.That(Content.Client._WG.Remade.Ward.WGWardOverlay.Hardness(harvest), Is.GreaterThan(Content.Client._WG.Remade.Ward.WGWardOverlay.Hardness(loose)));
            Assert.That(Content.Client._WG.Remade.Ward.WGWardOverlay.Hardness(rooted), Is.EqualTo(1f));
            Assert.That(Content.Client._WG.Remade.Ward.WGWardOverlay.Hardness(harvest), Is.LessThan(1f));
        });
        await pair.CleanReturnAsync();
    }
}
