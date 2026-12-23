using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Ci;
using Content.Server._WG.Lattice;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.Remade.Director;
using Content.Server._WG.Remade.Monolith;
using Content.Server.NPC.HTN;
using Content.Shared._Crescent.ShipShields;
using Content.Shared._Mono.Company;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.Remade;
using Content.Shared.CCVar;
using Content.Shared.Damage;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Lattice;

/// <summary>The anchor stations' heavier defences.</summary>
public sealed class WGLatticeArmouryTest
{
    /// <summary>Sets up the Lattice, friction off, and returns its first station.</summary>
    private static async Task<EntityUid> SetupStation(TestPair pair, TestMapData map)
    {
        var server = pair.Server;
        EntityUid station = default;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(WGLatticeEndgameCVars.AnchorFade, 0f);
            server.CfgMan.SetCVar(CCVars.MinFriction, 0f);
            server.CfgMan.SetCVar(CCVars.AirFriction, 0f);
            server.CfgMan.SetCVar(CCVars.OffgridFriction, 0f);
            server.EntMan.System<WGLatticeBreachObserver>().Breaches = 0;
            server.EntMan.System<WGLatticeSystem>().Setup(map.MapUid);
            station = server.EntMan.EntityQuery<WGLatticeAnchorStationComponent>().First().Owner;
        });

        // Let the shield come up.
        await pair.RunSeconds(5f);
        return station;
    }

    /// <summary>A square dynamic ship of plating at a world position.</summary>
    private static EntityUid Ship(TestPair pair, TestMapData map, Vector2 at, int size = 3)
    {
        var entMan = pair.Server.EntMan;
        var maps = entMan.System<SharedMapSystem>();
        var grid = maps.CreateGridEntity(map.MapId);
        var plating = new Tile(pair.Server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
        for (var x = 0; x < size; x++)
        for (var y = 0; y < size; y++)
            maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), plating);

        var physics = entMan.System<SharedPhysicsSystem>();
        var body = entMan.GetComponent<PhysicsComponent>(grid.Owner);
        physics.SetBodyType(grid.Owner, BodyType.Dynamic, body: body);
        entMan.System<SharedTransformSystem>().SetWorldPosition(grid.Owner, at);
        return grid.Owner;
    }

    private static Vector2 At(IEntityManager entMan, EntityUid uid) => entMan.System<SharedTransformSystem>().GetWorldPosition(uid);

    /// <summary>
    /// An anchor's call sets a neutral NPC crew on its target, but not a crew of the target's own faction, nor one that
    /// is itself fighting the anchor.
    /// </summary>
    [Test]
    public async Task TheAnchorsCallSparesTheTargetsSideAndItsOwnFoes()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var station = await SetupStation(pair, map);
        await server.WaitAssertion(() =>
        {
            var from = At(entMan, station);
            var target = Crewed(new Vector2(0f, 900f), "WGAshfallReavers");
            var kin = Crewed(new Vector2(200f, 900f), "WGAshfallReavers");
            var foe = Crewed(new Vector2(400f, 900f), "PDV");
            var neutral = Crewed(new Vector2(600f, 900f), "TSF");
            var comp = entMan.GetComponent<WGLatticeAnchorStationComponent>(station);
            comp.Hostiles[foe] = server.ResolveDependency<IGameTiming>().CurTime + TimeSpan.FromMinutes(5);

            entMan.System<WGLatticeSystem>().Rally(station, comp, entMan.GetComponent<TransformComponent>(station), new WGLatticeArmoury(), target);
            var alerts = entMan.System<WGCrewAlertSystem>();
            Assert.That(alerts.GetHostileShips(kin, "rally"), Is.Empty, "The target's own faction doesn't turn on it.");
            Assert.That(alerts.GetHostileShips(foe, "rally"), Is.Empty, "A crew attacking the anchor doesn't fight for it.");
            Assert.That(alerts.GetHostileShips(neutral, "rally"), Is.EquivalentTo(new[] { target }), "Anyone else answers.");

            EntityUid Crewed(Vector2 at, string company)
            {
                var ship = Ship(pair, map, from + at);
                entMan.EnsureComponent<CompanyComponent>(ship).CompanyName = company;
                var pilot = entMan.System<WGCrewSystem>().SpawnCrewman("WGCrewPilot", new EntityCoordinates(ship, new Vector2(1.5f, 1.5f)), "rally")!.Value;
                entMan.GetComponent<HTNComponent>(pilot).Enabled = false;
                return ship;
            }
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Attackers are slowed to the stillness cap; a ship ramming the wall is thrown back.</summary>
    [Test]
    public async Task StillnessHoldsAttackersAndTheWallThrowsRammersBack()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var physics = entMan.System<SharedPhysicsSystem>();
        var station = await SetupStation(pair, map);
        var armoury = new WGLatticeArmoury();
        EntityUid attacker = default, rammer = default;
        var start = 0f;

        await server.WaitPost(() =>
        {
            var from = At(entMan, station);
            attacker = Ship(pair, map, from + new Vector2(0f, 700f));
            var comp = entMan.GetComponent<WGLatticeAnchorStationComponent>(station);
            comp.Hostiles[attacker] = server.ResolveDependency<IGameTiming>().CurTime + TimeSpan.FromMinutes(5);
            physics.SetLinearVelocity(attacker, new Vector2(25f, 0f));

            // Just outside the station's wall, flying at it.
            var hull = entMan.System<SharedTransformSystem>().GetWorldMatrix(station)
                .TransformBox(entMan.GetComponent<MapGridComponent>(station).LocalAABB);
            rammer = Ship(pair, map, new Vector2(hull.Left - 60f, hull.Center.Y));
            physics.SetLinearVelocity(rammer, new Vector2(15f, 0f));
            start = Vector2.Distance(At(entMan, rammer), hull.Center);
        });

        await pair.RunSeconds(6f);
        await server.WaitAssertion(() =>
        {
            var speed = entMan.GetComponent<PhysicsComponent>(attacker).LinearVelocity.Length();
            Assert.That(speed, Is.LessThan(armoury.StillnessSpeed + 1f), $"the stillness field left an attacker at {speed} m/s.");

            var hull = entMan.System<SharedTransformSystem>().GetWorldMatrix(station)
                .TransformBox(entMan.GetComponent<MapGridComponent>(station).LocalAABB);
            var distance = Vector2.Distance(At(entMan, rammer), hull.Center);
            Assert.That(distance, Is.GreaterThan(start + armoury.RejectDistance * 0.6f),
                $"a ship that flew at the wall wasn't thrown back (from {start} m to {distance} m).");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A loosed core sets itself back down at a cost, and mends once left alone.</summary>
    [Test]
    public async Task ALoosedCoreHoldsAndMends()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var station = await SetupStation(pair, map);
        EntityUid core = default;

        await server.WaitPost(() =>
        {
            core = entMan.GetComponent<WGLatticeAnchorStationComponent>(station).Core;
            var maps = entMan.System<SharedMapSystem>();
            var grid = entMan.GetComponent<MapGridComponent>(station);
            var tile = maps.TileIndicesFor(station, grid, entMan.GetComponent<TransformComponent>(core).Coordinates);
            maps.SetTile(station, grid, tile, Tile.Empty);
        });

        await pair.RunSeconds(1f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<TransformComponent>(core).Anchored, Is.True, "the loosed core didn't set itself back down.");
            Assert.That(entMan.GetComponent<WGLatticeAnchorComponent>(core).Active, Is.True, "the loosed core was lost.");
            Assert.That(entMan.System<WGLatticeBreachObserver>().Breaches, Is.Zero, "a loosed core was announced as a breach.");
            Assert.That(entMan.GetComponent<DamageableComponent>(core).TotalDamage.Float(), Is.GreaterThan(0f), "setting itself down cost the core nothing.");

            // Long enough ago, even on a fresh server's clock.
            entMan.GetComponent<WGLatticeAnchorStationComponent>(station).LastHit =
                server.ResolveDependency<IGameTiming>().CurTime - TimeSpan.FromMinutes(5);
        });

        var before = 0f;
        await server.WaitPost(() => before = entMan.GetComponent<DamageableComponent>(core).TotalDamage.Float());
        await pair.RunSeconds(3f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<DamageableComponent>(core).TotalDamage.Float(), Is.LessThan(before), "the core didn't mend once left alone.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Walls on every tile of a ship, to see what a burn does to it.</summary>
    private static List<EntityUid> Walls(IEntityManager entMan, EntityUid ship)
    {
        var walls = new List<EntityUid>();
        for (var x = 0; x < 3; x++)
        for (var y = 0; y < 3; y++)
            walls.Add(entMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(ship, new Vector2(x + 0.5f, y + 0.5f))));

        return walls;
    }

    /// <summary>Whether any of these was hurt or destroyed.</summary>
    private static bool Hurt(IEntityManager entMan, List<EntityUid> walls)
    {
        return walls.Any(wall => entMan.Deleted(wall)
                                 || entMan.GetComponent<DamageableComponent>(wall).TotalDamage.Float() > 0f);
    }

    /// <summary>A standing beam burns a foe sitting on it and leaves an ordinary ship be.</summary>
    [Test]
    public async Task LiveBeamsBurnFoesOnly()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var station = await SetupStation(pair, map);
        EntityUid foe = default, passer = default;
        List<EntityUid> foeWalls = new(), passerWalls = new();

        await server.WaitPost(() =>
        {
            // Middle of the beam between the first two anchors.
            var corners = entMan.EntityQuery<WGLatticeAnchorComponent>()
                .Where(a => a.Primary)
                .Select(a => At(entMan, a.Owner))
                .OrderBy(p => MathF.Atan2(p.Y, p.X))
                .ToList();
            var middle = (corners[0] + corners[1]) / 2f;
            var along = Vector2.Normalize(corners[1] - corners[0]);
            foe = Ship(pair, map, middle);
            passer = Ship(pair, map, middle + along * 100f);
            foeWalls = Walls(entMan, foe);
            passerWalls = Walls(entMan, passer);
            // An attacker past the strike limit: the station is answering it, so the beams burn it.
            var comp = entMan.GetComponent<WGLatticeAnchorStationComponent>(station);
            var now = server.ResolveDependency<IGameTiming>().CurTime;
            comp.Hostiles[foe] = now + TimeSpan.FromMinutes(5);
            comp.Strikes[foe] = (10f, now);
        });

        await pair.RunSeconds(4f);
        await server.WaitAssertion(() =>
        {
            Assert.That(Hurt(entMan, foeWalls), Is.True, "a beam didn't burn a ship the Lattice is fighting.");
            Assert.That(Hurt(entMan, passerWalls), Is.False, "a beam burned an ordinary ship crossing it.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A Scion ship in reach is fought with marks, the swarm, the Hymnbreaker and both neighbours.</summary>
    [Test]
    public async Task AScionShipIsFoughtWithEverything()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var station = await SetupStation(pair, map);
        // Straight out from the ring's centre, so coming in never crosses a standing beam.
        var outward = Vector2.Normalize(At(entMan, station));
        EntityUid ship = default, crewman = default, scion = default;

        await server.WaitPost(() =>
        {
            ship = Ship(pair, map, At(entMan, station) + outward * 8000f, 5);
            crewman = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(ship, new Vector2(0.5f, 0.5f)));
            var players = server.ResolveDependency<Robust.Server.Player.IPlayerManager>();
            players.SetAttachedEntity(players.Sessions.Single(), crewman, force: true);
            scion = entMan.SpawnAttachedTo("WGMonolithScion", new EntityCoordinates(ship, new Vector2(2.5f, 2.5f)));
            entMan.RemoveComponent<WGRemadeDirectorComponent>(scion);
            entMan.GetComponent<WGMonolithComponent>(scion).Resonance = 20f;
            entMan.System<WGMonolithSystem>().SetDial((scion, entMan.GetComponent<WGMonolithComponent>(scion)), WGGift.Ward, 1f);
        });

        // Raise the Ward out of reach, then come in.
        await pair.RunSeconds(4f);
        await server.WaitPost(() =>
        {
            Assert.That(entMan.GetComponent<ShipShieldEmitterComponent>(scion).Shield, Is.Not.Null, "the Scion raised no Ward.");
            entMan.System<SharedTransformSystem>().SetWorldPosition(ship, At(entMan, station) + outward * 700f);
        });

        var targeted = false;
        var marked = false;
        var fixedInSpace = true;
        var swarmed = false;
        var hymned = false;
        var neighbours = 0;
        for (var i = 0; i < 40 && !(targeted && marked && swarmed && hymned && neighbours >= 2); i++)
        {
            await pair.RunSeconds(0.25f);
            await server.WaitPost(() =>
            {
                var comp = entMan.GetComponent<WGLatticeAnchorStationComponent>(station);
                targeted |= comp.Target == ship;
                marked |= comp.Marks.Count > 0;
                fixedInSpace &= comp.Marks.All(m => entMan.Deleted(m) || entMan.GetComponent<TransformComponent>(m).ParentUid == map.MapUid);
                hymned |= comp.HymnMark != null;
                swarmed |= entMan.EntityQuery<MetaDataComponent>().Any(m => m.EntityPrototype?.ID == "WGLatticeGlyphMissile");
                neighbours = Math.Max(neighbours, entMan.EntityQuery<WGLatticeAnchorStationComponent>().Count(s => s.Assist == ship));
            });
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(targeted, Is.True, "the station never fought the Scion ship.");
            Assert.That(marked, Is.True, "the station painted no strike on the Scion ship.");
            Assert.That(fixedInSpace, Is.True, "a painted strike's mark rode along with the ship.");
            Assert.That(swarmed, Is.True, "the station loosed no glyph swarm at the Ward.");
            Assert.That(hymned, Is.True, "the Hymnbreaker didn't mark the Scion ship.");
            Assert.That(neighbours, Is.EqualTo(2), "the station's neighbours on the ring weren't asked to join in.");
            var core = entMan.GetComponent<WGLatticeAnchorStationComponent>(station).Core;
            Assert.That(entMan.GetComponent<DamageableComponent>(core).TotalDamage.Float(), Is.Zero, "the station's own fire hurt its core.");
            if (entMan.EntityExists(crewman))
                entMan.DeleteEntity(crewman);
            if (entMan.EntityExists(scion))
                entMan.DeleteEntity(scion);
        });

        await WGStaleSpriteBounds.Guard(pair, () => pair.RunSeconds(1f));
        await pair.CleanReturnAsync();
    }

    /// <summary>Polls a station for a few seconds: whether it fought a ship, fired its lances and painted a strike.</summary>
    private static async Task<(bool Fought, bool Fired, bool Painted)> Watch(TestPair pair, EntityUid station, EntityUid ship)
    {
        var entMan = pair.Server.EntMan;
        var fought = false;
        var fired = false;
        var painted = false;
        for (var i = 0; i < 40 && !(fought && fired && painted); i++)
        {
            await pair.RunSeconds(0.25f);
            await pair.Server.WaitPost(() =>
            {
                var comp = entMan.GetComponent<WGLatticeAnchorStationComponent>(station);
                fought |= comp.Target == ship;
                painted |= comp.Target == ship && comp.Marks.Count > 0;
                fired |= entMan.EntityQuery<MetaDataComponent>().Any(m => m.EntityPrototype?.ID == "WGLatticeLanceProjectile");
            });
        }

        return (fought, fired, painted);
    }

    /// <summary>With its first threat gone, the station fights the next Monolith carrier and a persistent attacker.</summary>
    [Test]
    public async Task TheStationKeepsFightingAfterItsFirstThreat()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var lattice = entMan.System<WGLatticeSystem>();
        var station = await SetupStation(pair, map);
        EntityUid first = default, second = default, third = default, crewman = default;

        // An empty hull with a Scion.
        await server.WaitPost(() =>
        {
            first = Ship(pair, map, At(entMan, station) + new Vector2(0f, 700f));
            var scion = entMan.SpawnAttachedTo("WGMonolithScion", new EntityCoordinates(first, new Vector2(1.5f, 1.5f)));
            entMan.RemoveComponent<WGRemadeDirectorComponent>(scion);
        });

        var (fought, fired, _) = await Watch(pair, station, first);
        Assert.That(fought, Is.True, "the station didn't fight an empty hull carrying a Scion.");
        Assert.That(fired, Is.True, "the lances didn't fire on an empty hull carrying a Scion.");

        // Then an empty hull with a splinter.
        await server.WaitPost(() =>
        {
            entMan.DeleteEntity(first);
            second = Ship(pair, map, At(entMan, station) + new Vector2(0f, -700f));
            var splinter = entMan.SpawnAttachedTo("WGMonolithSplinter", new EntityCoordinates(second, new Vector2(1.5f, 1.5f)));
            entMan.RemoveComponent<WGRemadeDirectorComponent>(splinter);
        });

        (fought, fired, _) = await Watch(pair, station, second);
        Assert.That(fought, Is.True, "after its first threat the station didn't fight a hull carrying a splinter.");
        Assert.That(fired, Is.True, "after its first threat the lances didn't fire on a hull carrying a splinter.");

        // Then a crewed ship shooting the raised shield.
        await server.WaitPost(() =>
        {
            entMan.DeleteEntity(second);
            third = Ship(pair, map, At(entMan, station) + new Vector2(700f, 0f), 5);
            crewman = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(third, new Vector2(0.5f, 0.5f)));
            var players = server.ResolveDependency<Robust.Server.Player.IPlayerManager>();
            players.SetAttachedEntity(players.Sessions.Single(), crewman, force: true);
            Assert.That(lattice.ShieldDown(station), Is.False, "the station's shield isn't up.");
            for (var i = 0; i < 10; i++)
                lattice.Strike(station, third, 1f);
        });

        (fought, fired, var painted) = await Watch(pair, station, third);
        await server.WaitAssertion(() =>
        {
            Assert.That(fought, Is.True, "the station didn't fight a ship that kept shooting its shield.");
            Assert.That(fired, Is.True, "the lances didn't answer a ship that kept shooting the shield.");
            Assert.That(painted, Is.True, "the station painted no strike on a ship it was fighting.");
            if (entMan.EntityExists(crewman))
                entMan.DeleteEntity(crewman);
        });

        await WGStaleSpriteBounds.Guard(pair, () => pair.RunSeconds(1f));
        await pair.CleanReturnAsync();
    }

    /// <summary>A glyph missile flies straight through its own anchor and bursts on its target.</summary>
    [Test]
    public async Task GlyphsNeverBurstOnAnAnchor()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var station = await SetupStation(pair, map);
        EntityUid glyph = default, core = default;
        var tiles = 0;

        await server.WaitPost(() =>
        {
            var maps = entMan.System<SharedMapSystem>();
            var grid = entMan.GetComponent<MapGridComponent>(station);
            tiles = maps.GetAllTiles(station, grid).Count();
            core = entMan.GetComponent<WGLatticeAnchorStationComponent>(station).Core;
            var hull = entMan.System<SharedTransformSystem>().GetWorldMatrix(station).TransformBox(grid.LocalAABB);
            var target = Ship(pair, map, new Vector2(hull.Right + 120f, hull.Center.Y));

            // Aimed through the middle of the station.
            glyph = entMan.Spawn("WGLatticeGlyphMissile", new MapCoordinates(new Vector2(hull.Left - 20f, hull.Center.Y), map.MapId));
            var missile = entMan.GetComponent<Content.Server._WG.Pyramid.WGPyramidMissileComponent>(glyph);
            entMan.System<WGLatticeSystem>().SpareAnchors(missile.Spared);
            missile.Aim = new EntityCoordinates(target, new Vector2(1.5f, 1.5f));
            missile.Velocity = new Vector2(40f, 0f);
            missile.Born = server.ResolveDependency<IGameTiming>().CurTime;
            missile.Speed = 40f;
            missile.Turn = 2f;
            missile.Life = TimeSpan.FromSeconds(20);
            missile.ShieldDamage = 3000f;
            missile.Explosion = "Default";
            missile.Intensity = 15f;
            missile.Slope = 5f;
            missile.MaxTile = 5f;
        });

        await pair.RunSeconds(1.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(glyph), Is.False, "a glyph burst on its own anchor.");
        });

        await pair.RunSeconds(6f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(glyph), Is.True, "the glyph never reached its target.");
            var maps = entMan.System<SharedMapSystem>();
            Assert.That(maps.GetAllTiles(station, entMan.GetComponent<MapGridComponent>(station)).Count(), Is.EqualTo(tiles),
                "a glyph tore up its own anchor's deck.");
            Assert.That(entMan.GetComponent<DamageableComponent>(core).TotalDamage.Float(), Is.Zero, "a glyph hurt its own anchor's core.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The Lattice's wrath shaders load and parse.</summary>
    [Test]
    public async Task TheWrathShadersParse()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            foreach (var id in new[] { "WGLatticeTear", "WGLatticeWrathWave", "WGLatticeJolt", "WGLatticeLance" })
                Assert.That(client.ProtoMan.HasIndex<Robust.Client.Graphics.ShaderPrototype>(id), Is.True, $"no shader {id}.");

            var resources = client.ResolveDependency<Robust.Shared.ContentPack.IResourceManager>();
            var parser = typeof(Robust.Client.Graphics.ShaderPrototype).Assembly.GetType("Robust.Client.Graphics.ShaderParser")!;
            var parse = parser.GetMethod("Parse", new[] { typeof(string), typeof(Robust.Shared.ContentPack.IResourceManager) })!;
            foreach (var path in new[]
                     {
                         "/Textures/_WG/Lattice/Shaders/lattice_tear.swsl",
                         "/Textures/_WG/Lattice/Shaders/lattice_wrath_wave.swsl",
                         "/Textures/_WG/Lattice/Shaders/lattice_jolt.swsl",
                         "/Textures/_WG/Lattice/Shaders/lattice_lance.swsl",
                     })
            {
                using var stream = resources.ContentFileRead(path);
                using var reader = new System.IO.StreamReader(stream);
                try
                {
                    parse.Invoke(null, new object[] { reader.ReadToEnd(), resources });
                }
                catch (System.Reflection.TargetInvocationException e)
                {
                    Assert.Fail($"{path} doesn't parse: {e.InnerException?.Message}");
                }
            }
        });

        await pair.CleanReturnAsync();
    }
}
