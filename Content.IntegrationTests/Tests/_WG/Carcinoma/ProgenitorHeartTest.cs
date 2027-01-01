#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Content.Client.Audio;
using Content.IntegrationTests.Tests._WG.Numob;
using Content.Server._WG.Carcinoma;
using Content.Server._WG.CavernEncounters;
using Content.Server._WG.LivingWorld;
using Content.Server._WG.Numob;
using Content.Server.NPC.HTN;
using Content.Shared._WG.Fauna;
using Content.Shared._WG.LivingWorld;
using Content.Shared.Audio;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Storage.Components;
using Content.Shared.Tag;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.Mech.EntitySystems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Robust.Shared;
using Robust.Shared.Audio.Components;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;
using static Content.IntegrationTests.Tests._WG.Caverns.CavernFixture;

namespace Content.IntegrationTests.Tests._WG.Carcinoma;

/// <summary>Exercise the generated chamber and a complete bare-handed extraction.</summary>
[TestFixture]
[TestOf(typeof(WGProgenitorHeartSystem))]
public sealed class ProgenitorHeartTest
{
    /// <summary>The heart's description takes a crew from the first touch to the bank.</summary>
    [Test]
    public async Task DescriptionExplainsTheHarvest()
    {
        await using var pair = await PoolManager.GetServerClient();
        await pair.Server.WaitAssertion(() =>
        {
            var description = pair.Server.ProtoMan.Index<EntityPrototype>("WGProgenitorHeart").Description;
            Assert.Multiple(() =>
            {
                Assert.That(description, Does.Contain("grow an ichor bladder"));
                Assert.That(description, Does.Contain("within five metres"));
                Assert.That(description, Does.Contain("waves of defenders"));
                Assert.That(description, Does.Contain("tear the bladder free"));
                Assert.That(description, Does.Contain("deposit ATM"));
                Assert.That(description, Does.Contain("Chimera mutations"));
            });
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The Gut has room for a heart on its real cavern seed.</summary>
    [Test]
    public async Task GutPlacesHeart()
    {
        await using var pair = await PoolManager.GetServerClient();
        await EnableCaverns(pair);
        await DisableClaims(pair);
        var world = await BuildWorld(pair, "WGSurfaceCarcinoma");
        var server = pair.Server;
        var em = server.EntMan;
        try
        {
            await server.WaitAssertion(() =>
            {
                var encounters = server.System<WGCavernEncounterSystem>();
                var sites = em.GetComponent<WGCavernEncounterLayerComponent>(world.Cavern).Sites
                    .Where(site => site.Encounter.Id == "WGProgenitorChamber").ToArray();
                Assert.That(sites.Length, Is.InRange(1, 2));
                Assert.That(sites.Any(site => encounters.TryActivate(world.Cavern, site)
                    && site.Spawned.Any(uid => em.HasComponent<WGProgenitorHeartComponent>(uid))));
            });
        }
        finally
        {
            await Teardown(pair, world);
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>A real player at the tap wakes the pack, which must notice the intruder.</summary>
    [Test]
    public async Task PackSeesCrew()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid uid = default, crew = default;
        var previous = pair.Player!.AttachedEntity;
        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 26, 26, gravity: true);
            var centre = NumobTestKit.Tile(map, 13, 13);
            uid = em.SpawnAttachedTo("WGProgenitorHeart", centre);
            crew = em.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 14, 13));
            server.PlayerMan.SetAttachedEntity(pair.Player, crew);
            em.EventBus.RaiseLocalEvent(uid, new InteractHandEvent(crew, uid));
        });
        await pair.RunSeconds(3f);
        await server.WaitAssertion(() =>
        {
            var heart = em.GetComponent<WGProgenitorHeartComponent>(uid);
            Assert.That(heart.Defenders.Count, Is.EqualTo(3));
            Assert.That(heart.Defenders.Any(guard =>
                em.GetComponent<MobSensesComponent>(guard).Known.Any(target => target.Uid == crew)));
            server.PlayerMan.SetAttachedEntity(pair.Player, previous);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Two conductors give one bonus, blocked by walls, distance and chamber boundaries.</summary>
    [Test]
    public async Task PackSignal()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid runner = default, distant = default, neighbour = default, specialist = default;
        var conductors = new List<EntityUid>();
        var walls = new List<EntityUid>();

        EntityUid Guard(EntityUid heart, string proto, int x, int y)
        {
            var guard = NumobTestKit.Mob(em, proto, NumobTestKit.Tile(map, x, y));
            em.GetComponent<WGHeartDefenderComponent>(guard).Heart = heart;
            em.GetComponent<WGProgenitorHeartComponent>(heart).Defenders.Add(guard);
            return guard;
        }

        float Speed(EntityUid guard) => em.GetComponent<MovementSpeedModifierComponent>(guard).SprintSpeedModifier;

        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 16, 16, gravity: true);
            var heart = em.SpawnAttachedTo("WGProgenitorHeart", NumobTestKit.Tile(map, 5, 5));
            var other = em.SpawnAttachedTo("WGProgenitorHeart", NumobTestKit.Tile(map, 8, 5));
            conductors.Add(Guard(heart, "WGHeartConductor", 4, 7));
            conductors.Add(Guard(heart, "WGHeartConductor", 4, 9));
            runner = Guard(heart, "WGHeartLeukocyte", 8, 8);
            distant = Guard(heart, "WGHeartLeukocyte", 12, 8);
            neighbour = Guard(other, "WGHeartLeukocyte", 5, 7);
            specialist = Guard(heart, "WGHeartSpitter", 5, 9);
        });
        await pair.RunSeconds(1.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(Speed(runner), Is.EqualTo(1.2f).Within(0.001f));
            Assert.That(Speed(distant), Is.EqualTo(1f));
            Assert.That(Speed(neighbour), Is.EqualTo(1f));
            Assert.That(Speed(specialist), Is.EqualTo(1f));
            foreach (var source in conductors)
                Assert.That(Speed(source), Is.EqualTo(1f));

            for (var y = 6; y <= 10; y++)
                walls.Add(em.SpawnAttachedTo("WallSolid", NumobTestKit.Tile(map, 6, y)));
        });
        await pair.RunSeconds(1.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(Speed(runner), Is.EqualTo(1f));
            foreach (var wall in walls)
                em.DeleteEntity(wall);
        });
        await pair.RunSeconds(1.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(Speed(runner), Is.EqualTo(1.2f).Within(0.001f));
            foreach (var source in conductors)
                server.System<MobStateSystem>().ChangeMobState(source, MobState.Dead);
        });
        await pair.RunSeconds(1.2f);
        await server.WaitAssertion(() => Assert.That(Speed(runner), Is.EqualTo(1f)));
        await pair.CleanReturnAsync();
    }

    /// <summary>A brood stays with the pack and cannot refill a slot after the burst.</summary>
    [TestCase(10, 3)]
    [TestCase(2, 1)]
    public async Task BroodRespectsCap(int cap, int expected)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var groups = server.System<MobGroupSystem>();
        EntityUid uid = default, ally = default;
        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 16, 16, gravity: true);
            uid = em.SpawnAttachedTo("WGProgenitorHeart", NumobTestKit.Tile(map, 8, 8));
            var heart = em.GetComponent<WGProgenitorHeartComponent>(uid);
            heart.MaxAlive = cap;
            var mother = NumobTestKit.Mob(em, "WGHeartBroodmother", NumobTestKit.Tile(map, 6, 8));
            ally = NumobTestKit.Mob(em, "WGHeartLeukocyte", NumobTestKit.Tile(map, 10, 8));
            foreach (var guard in new[] { mother, ally })
            {
                em.GetComponent<WGHeartDefenderComponent>(guard).Heart = uid;
                heart.Defenders.Add(guard);
                groups.Refresh(guard);
            }

            server.System<MobStateSystem>().ChangeMobState(mother, MobState.Dead);
        });
        await pair.RunSeconds(1.2f);
        await server.WaitAssertion(() =>
        {
            var heart = em.GetComponent<WGProgenitorHeartComponent>(uid);
            Assert.That(heart.Defenders.Count, Is.EqualTo(expected + 1));
            foreach (var child in heart.Defenders.Where(guard => guard != ally))
            {
                Assert.That(em.GetComponent<MetaDataComponent>(child).EntityPrototype!.ID, Is.EqualTo("WGHeartSwarmer"));
                Assert.That(em.GetComponent<WGHeartDefenderComponent>(child).Heart, Is.EqualTo(uid));
                Assert.That(groups.SameGroup(ally, child));
            }

            heart.MaxAlive = 10;
        });
        await pair.RunSeconds(1.2f);
        await server.WaitAssertion(() =>
        {
            var heart = em.GetComponent<WGProgenitorHeartComponent>(uid);
            Assert.That(heart.Defenders.Count, Is.EqualTo(expected + 1));
            Assert.That(heart.NextWave, Is.Zero);
        });
        await pair.CleanReturnAsync();
    }

    private static List<EntityUid> Pustules(IEntityManager em)
    {
        var result = new List<EntityUid>();
        var plants = em.EntityQueryEnumerator<WGReactiveFloraComponent, MetaDataComponent>();
        while (plants.MoveNext(out var uid, out _, out var meta))
        {
            if (meta.EntityPrototype?.ID == "WGHeartPustule")
                result.Add(uid);
        }

        return result;
    }

    /// <summary>Harvesting the bladder cannot cancel a swelling pustule or restart its countdown.</summary>
    [Test]
    public async Task PustuleBurstsAfterDisconnect()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var hearts = server.System<WGProgenitorHeartSystem>();
        EntityUid pod = default, bystander = default;
        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 16, 16, gravity: true);
            var centre = NumobTestKit.Tile(map, 8, 8);
            var uid = em.SpawnAttachedTo("WGProgenitorHeart", centre);
            var heart = em.GetComponent<WGProgenitorHeartComponent>(uid);
            var crew = em.SpawnAttachedTo("MobHuman", centre);
            var previous = pair.Player!.AttachedEntity;
            server.PlayerMan.SetAttachedEntity(pair.Player, crew);

            // Resume just before the first quarter of the supply is drawn.
            heart.Seconds = 114;
            heart.NextWave = 4;
            heart.Delivered = 123;
            em.EventBus.RaiseLocalEvent(uid, new InteractHandEvent(crew, uid));
            hearts.Pump((uid, heart));
            Assert.That(Pustules(em), Is.Empty);
            hearts.Pump((uid, heart));
            var pods = Pustules(em);
            Assert.That(pods, Has.Count.EqualTo(3));
            pod = pods.First();
            server.System<TagSystem>().AddTag(crew, "InstantDoAfters");
            em.EventBus.RaiseLocalEvent(uid, new InteractHandEvent(crew, uid));
            Assert.That(heart.Spent);
            hearts.Pump((uid, heart));
            Assert.That(Pustules(em), Is.EquivalentTo(pods));
            bystander = em.SpawnAttachedTo("MobHuman", em.GetComponent<TransformComponent>(pod).Coordinates);
            server.PlayerMan.SetAttachedEntity(pair.Player, previous);
        });

        FixedPoint2 Slash() => em.GetComponent<DamageableComponent>(bystander).Damage.DamageDict.GetValueOrDefault("Slash");

        await pair.RunSeconds(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<WGReactiveFloraComponent>(pod).State, Is.EqualTo(WGReactiveFloraState.Armed));
            Assert.That(Slash(), Is.EqualTo(FixedPoint2.Zero));
        });
        await pair.RunSeconds(1.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.EntityExists(pod), Is.False);
            Assert.That(Slash(), Is.GreaterThanOrEqualTo(FixedPoint2.New(30)));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Warnings mark fixed positions. The hazards expire even if the crew harvests the bladder.</summary>
    [TestCase("WGHeartTendril", 133, 5, 149, 2)]
    [TestCase("WGHeartAcid", 166, 6, 199, 2)]
    [TestCase("WGHeartAcid", 216, 8, 298, 2)]
    [TestCase("WGHeartTendril", 283, 10, 457, 3)]
    public async Task FloorResponse(string hazard, int seconds, int wave, int delivered, int perBand)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var hearts = server.System<WGProgenitorHeartSystem>();
        var acid = hazard == "WGHeartAcid";
        var warning = hazard + "Warning";
        var marked = 0;
        EntityUid crew = default, other = default;

        List<EntityUid> Find(string prototype)
        {
            var result = new List<EntityUid>();
            var query = em.EntityQueryEnumerator<TimedDespawnComponent, MetaDataComponent>();
            while (query.MoveNext(out var uid, out _, out var meta))
            {
                if (meta.EntityPrototype?.ID == prototype)
                    result.Add(uid);
            }

            return result;
        }

        int Burn(EntityUid mob) => em.GetComponent<DamageableComponent>(mob)
            .Damage.DamageDict.GetValueOrDefault("Caustic").Int();

        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 26, 26, gravity: true);
            var centre = NumobTestKit.Tile(map, 13, 13);
            var spot = NumobTestKit.Tile(map, 16, 13);
            var uid = em.SpawnAttachedTo("WGProgenitorHeart", centre);
            var heart = em.GetComponent<WGProgenitorHeartComponent>(uid);
            crew = em.SpawnAttachedTo("MobHuman", spot);
            var previous = pair.Player!.AttachedEntity;
            server.PlayerMan.SetAttachedEntity(pair.Player, crew);

            heart.Seconds = seconds;
            heart.NextWave = wave;
            heart.Delivered = delivered;
            em.EventBus.RaiseLocalEvent(uid, new InteractHandEvent(crew, uid));
            // Cross the threshold between reinforcements so defenders cannot displace the test targets.
            hearts.Pump((uid, heart));
            server.System<TagSystem>().AddTag(crew, "InstantDoAfters");
            em.EventBus.RaiseLocalEvent(uid, new InteractHandEvent(crew, uid));
            server.PlayerMan.SetAttachedEntity(pair.Player, previous);

            var marks = Find(warning).Select(mark => em.GetComponent<TransformComponent>(mark).Coordinates).ToArray();
            marked = marks.Length;
            if (acid)
                Assert.That(marked, Is.GreaterThan(3 * perBand));
            else
                Assert.That(marked, Is.EqualTo(3 * perBand));
            Assert.That(marks, Does.Contain(spot));
            Assert.That(marks, Does.Not.Contain(centre));
            var distances = marks.Select(mark => (mark.Position - centre.Position).Length()).ToArray();
            Assert.That(distances.Count(distance => distance <= 4), Is.GreaterThanOrEqualTo(perBand));
            Assert.That(distances.Count(distance => distance > 7), Is.GreaterThanOrEqualTo(perBand));
            var second = marks.First(mark => (mark.Position - centre.Position).Length() > 7);
            Assert.That((second.Position - spot.Position).LengthSquared(), Is.GreaterThanOrEqualTo(9f));
            if (acid)
                em.SpawnAttachedTo("Catwalk", second);
            other = em.SpawnAttachedTo("MobHuman", second);
        });
        await pair.RunSeconds(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(Find(warning), Has.Count.EqualTo(marked));
            Assert.That(Find(hazard), Is.Empty);
            Assert.That(Burn(crew), Is.Zero);
            Assert.That(em.HasComponent<WGFloraGrabbedComponent>(crew), Is.False);
        });
        await pair.RunSeconds(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(Find(warning), Is.Empty);
            Assert.That(Find(hazard), Has.Count.EqualTo(marked));
            if (acid)
            {
                Assert.That(em.HasComponent<DamagedByContactComponent>(crew));
                Assert.That(em.HasComponent<DamagedByContactComponent>(other), Is.False);
                return;
            }

            var grab = em.GetComponent<WGFloraGrabbedComponent>(crew);
            Assert.That(em.HasComponent<WGFloraGrabbedComponent>(other));
            var slash = server.ProtoMan.Index<DamageTypePrototype>("Slash");
            server.System<DamageableSystem>().TryChangeDamage(grab.Plant, new DamageSpecifier(slash, 12), true);
            Assert.That(em.HasComponent<WGFloraGrabbedComponent>(crew), Is.False);
        });
        await pair.RunSeconds(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<WGFloraGrabbedComponent>(other), Is.False);
            if (acid)
            {
                Assert.That(Burn(crew), Is.GreaterThanOrEqualTo(25));
                Assert.That(Burn(other), Is.Zero);
            }
        });
        await pair.RunSeconds(acid ? 6.5f : 4.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(Find(hazard), Is.Empty);
            Assert.That(em.HasComponent<DamagedByContactComponent>(crew), Is.False);
            Assert.That(em.HasComponent<WGFloraGrabbedComponent>(crew), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Multiple marked tiles under one chassis resolve as a single hull hit.</summary>
    [TestCase("MechRipley")]
    [TestCase("VehicleVan")]
    public async Task EruptionHitsHull(string prototype)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 16, 16, gravity: true);
            var at = NumobTestKit.Tile(map, 8, 8);
            var hull = em.SpawnAttachedTo(prototype, at);
            var health = em.GetComponent<DamageableComponent>(hull);
            var before = health.TotalDamage;
            em.SpawnAttachedTo("WGHeartAcid", at);
            var hit = health.TotalDamage;
            Assert.That(hit, Is.GreaterThan(before));
            em.SpawnAttachedTo("WGHeartTendril", at);
            Assert.That(health.TotalDamage, Is.EqualTo(hit));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The Avatar's actions mark the target before the pool or the eight arms erupt.</summary>
    [TestCase("WGHeartRift", "WGHeartTendril", 33)]
    [TestCase("WGHeartDeluge", "WGHeartAcid", 9)]
    public async Task AvatarMarksGround(string pattern, string hazard, int tiles)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        int Count(string id)
        {
            var count = 0;
            var query = em.EntityQueryEnumerator<TimedDespawnComponent, MetaDataComponent>();
            while (query.MoveNext(out _, out _, out var meta))
            {
                if (meta.EntityPrototype?.ID == id)
                    count++;
            }

            return count;
        }

        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 26, 26, gravity: true);
            var avatar = em.SpawnAttachedTo("WGHeartAvatar", NumobTestKit.Tile(map, 3, 13));
            var target = em.SpawnAttachedTo("Jug", NumobTestKit.Tile(map, 13, 13));
            var action = new FaunaBlastActionEvent { Pattern = pattern, Target = target, Performer = avatar };
            em.EventBus.RaiseLocalEvent(avatar, action);
            Assert.That(action.Handled);
        });
        await pair.RunSeconds(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(Count(hazard + "Warning"), Is.EqualTo(tiles));
            Assert.That(Count(hazard), Is.Zero);
        });
        await pair.RunSeconds(1);
        await server.WaitAssertion(() => Assert.That(Count(hazard), Is.EqualTo(tiles)));
        await pair.CleanReturnAsync();
    }

    /// <summary>The surface counts for a cavern heart, while orbit and unrelated maps do not.</summary>
    [Test]
    public async Task PlanetLayers()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        await EnableCaverns(pair);
        await DisableClaims(pair);
        var world = await BuildWorld(pair, "WGSurfaceCarcinoma");
        var server = pair.Server;
        var em = server.EntMan;
        var previous = pair.Player!.AttachedEntity;
        var away = await pair.CreateTestMap();
        try
        {
            await server.WaitAssertion(() =>
            {
                var at = new EntityCoordinates(world.Cavern, 0.5f, 0.5f);
                var uid = em.SpawnAttachedTo("WGProgenitorHeart", at);
                var heart = em.GetComponent<WGProgenitorHeartComponent>(uid);
                var hearts = server.System<WGProgenitorHeartSystem>();
                var visitor = em.SpawnAttachedTo("MobHuman", at);
                server.PlayerMan.SetAttachedEntity(pair.Player, visitor);
                em.EventBus.RaiseLocalEvent(uid, new InteractHandEvent(visitor, uid));

                void Visit(EntityUid layer, int expected)
                {
                    server.System<SharedTransformSystem>().SetCoordinates(visitor, new EntityCoordinates(layer, 30f, 30f));
                    hearts.Pump((uid, heart));
                    Assert.That(heart.PlanetPlayers, Is.EqualTo(expected));
                    Assert.That(heart.Attendants, Is.Empty);
                    Assert.That(heart.Seconds, Is.Zero);
                    Assert.That(heart.Growing);
                }

                Visit(world.Ground, 1);
                Visit(world.Cavern, 1);
                Visit(world.Layers[^1], 0);
                Visit(away.MapUid, 0);
            });
        }
        finally
        {
            await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player, previous));
            await Teardown(pair, world);
        }
        await pair.CleanReturnAsync();
    }

    /// <summary>A pilot counts once. Remote players raise difficulty up to eight without holding the tap.</summary>
    [Test]
    public async Task ArmoredCrew()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var others = await server.AddDummySessions(8);
        var ready = false;
        for (var i = 0; i < 300 && !ready; i++)
        {
            await pair.RunTicksSync(1);
            await server.WaitPost(() => ready = others.All(s => s.Status == SessionStatus.InGame));
            if (!ready)
                await Task.Delay(10);
        }

        Assert.That(ready);
        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 26, 26, gravity: true);
            var centre = NumobTestKit.Tile(map, 13, 13);
            var uid = em.SpawnAttachedTo("WGProgenitorHeart", centre);
            var heart = em.GetComponent<WGProgenitorHeartComponent>(uid);
            var crew = em.SpawnAttachedTo("MobHuman", centre);
            var lookout = em.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 21, 13));
            var mech = em.SpawnAttachedTo("MechRipley", NumobTestKit.Tile(map, 10, 13));
            var pilot = em.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 10, 13));
            var previous = pair.Player!.AttachedEntity;
            server.PlayerMan.SetAttachedEntity(pair.Player, crew);
            server.PlayerMan.SetAttachedEntity(others[0], lookout);
            server.PlayerMan.SetAttachedEntity(others[1], pilot);
            Assert.That(server.System<SharedMechSystem>().TryInsert(mech, pilot));
            var hearts = server.System<WGProgenitorHeartSystem>();
            em.EventBus.RaiseLocalEvent(uid, new InteractHandEvent(crew, uid));
            hearts.Pump((uid, heart));
            Assert.That(heart.Defenders.Count, Is.EqualTo(3));
            foreach (var guard in heart.Defenders)
                em.DeleteEntity(guard);
            heart.Seconds = 60;
            heart.NextWave = 2;
            heart.Delivered = 60;
            hearts.Pump((uid, heart));
            Assert.That(heart.PlanetPlayers, Is.EqualTo(3));
            Assert.That(heart.Defenders.Count, Is.EqualTo(heart.Waves[2].Guards.Count + 4));
            server.System<MobStateSystem>().ChangeMobState(crew, MobState.Dead);
            server.System<MobStateSystem>().ChangeMobState(lookout, MobState.Dead);
            hearts.Pump((uid, heart));
            Assert.That(heart.Seconds, Is.EqualTo(62));
            Assert.That(heart.Growing);
            Assert.That(heart.PlanetPlayers, Is.EqualTo(1));
            foreach (var guard in heart.Defenders)
                em.DeleteEntity(guard);

            var far = NumobTestKit.Tile(map, 1, 1);
            foreach (var remote in others.Where(s => s != others[1]))
                server.PlayerMan.SetAttachedEntity(remote, em.SpawnAttachedTo("MobHuman", far));
            server.PlayerMan.SetAttachedEntity(pair.Player, em.SpawnAttachedTo("MobHuman", far));
            heart.Seconds = 240;
            heart.NextWave = 8;
            heart.Delivered = 350;
            hearts.Pump((uid, heart));
            Assert.That(heart.PlanetPlayers, Is.EqualTo(8));
            Assert.That(heart.Attendants, Is.EquivalentTo(new[] { pilot }));
            Assert.That(heart.Defenders.Count, Is.EqualTo(heart.Waves[8].Guards.Count + 14));
            var boss = heart.Avatar!.Value;
            var thresholds = server.System<MobThresholdSystem>();
            Assert.That(thresholds.TryGetDeadThreshold(boss, out var full));
            Assert.That(full, Is.EqualTo(FixedPoint2.New(15750)));
            var blunt = server.ProtoMan.Index<DamageTypePrototype>("Blunt");
            server.System<DamageableSystem>().TryChangeDamage(boss, new DamageSpecifier(blunt, 7875), true);

            heart.Seconds = 245;
            hearts.Pump((uid, heart));
            Assert.That(heart.Defenders.Count, Is.EqualTo(46));
            foreach (var remote in others.Where(s => s != others[1]))
                server.PlayerMan.SetAttachedEntity(remote, null);
            server.PlayerMan.SetAttachedEntity(pair.Player, boss);
            hearts.Pump((uid, heart));
            Assert.That(heart.PlanetPlayers, Is.EqualTo(1), "Controlling the Avatar must not strengthen it.");
            Assert.That(thresholds.TryGetDeadThreshold(boss, out var solo));
            Assert.That(solo, Is.EqualTo(FixedPoint2.New(3500)));
            Assert.That(em.GetComponent<DamageableComponent>(boss).TotalDamage, Is.EqualTo(FixedPoint2.New(1750)));
            Assert.That(heart.Defenders.Count, Is.EqualTo(46), "Leaving does not despawn an existing pack.");

            server.PlayerMan.SetAttachedEntity(pair.Player, em.SpawnAttachedTo("MobHuman", far));
            hearts.Pump((uid, heart));
            Assert.That(thresholds.TryGetDeadThreshold(boss, out var duo));
            Assert.That(duo, Is.EqualTo(FixedPoint2.New(5250)));
            Assert.That(em.GetComponent<DamageableComponent>(boss).TotalDamage, Is.EqualTo(FixedPoint2.New(2625)));
            server.System<MobStateSystem>().ChangeMobState(pilot, MobState.Dead);
            hearts.Pump((uid, heart));
            Assert.That(heart.Growing, Is.False, "A distant player cannot prevent a local wipe.");
            server.PlayerMan.SetAttachedEntity(others[1], null);
            server.PlayerMan.SetAttachedEntity(pair.Player, previous);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A wipe reabsorbs the attached bladder and resets the encounter. Leaving or going critical only pauses.</summary>
    [Test]
    public async Task WipeReabsorbsBladder()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var hearts = server.System<WGProgenitorHeartSystem>();
        var previous = pair.Player!.AttachedEntity;
        EntityUid uid = default;
        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 30, 30, gravity: true);
            var centre = NumobTestKit.Tile(map, 13, 13);
            uid = em.SpawnAttachedTo("WGProgenitorHeart", centre);
            var heart = em.GetComponent<WGProgenitorHeartComponent>(uid);
            var crew = em.SpawnAttachedTo("MobHuman", centre);
            server.PlayerMan.SetAttachedEntity(pair.Player, crew);
            em.EventBus.RaiseLocalEvent(uid, new InteractHandEvent(crew, uid));
            hearts.Pump((uid, heart));
            var volume = heart.Delivered;
            Assert.That(volume, Is.GreaterThan(FixedPoint2.Zero));
            var transform = server.System<SharedTransformSystem>();
            transform.SetCoordinates(crew, NumobTestKit.Tile(map, 22, 13));
            hearts.Pump((uid, heart));
            Assert.That(heart.Delivered, Is.EqualTo(volume));
            server.System<MobStateSystem>().ChangeMobState(crew, MobState.Critical);
            hearts.Pump((uid, heart));
            Assert.That(heart.Delivered, Is.EqualTo(volume));
            Assert.That(heart.Growing);
            server.System<MobStateSystem>().ChangeMobState(crew, MobState.Dead);
            server.PlayerMan.SetAttachedEntity(pair.Player, previous);
            hearts.Pump((uid, heart));
            Assert.That(heart.Growing, Is.False);
        });
        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            var heart = em.GetComponent<WGProgenitorHeartComponent>(uid);
            var bladders = em.EntityQueryEnumerator<WGIchorBladderComponent>();
            Assert.That(bladders.MoveNext(out _, out _), Is.False);
            Assert.That(heart.Delivered, Is.EqualTo(FixedPoint2.Zero));
            Assert.That(heart.NextWave, Is.Zero);
            Assert.That(heart.Seconds, Is.Zero);
            Assert.That(heart.Defenders, Is.Empty);
            Assert.That(heart.PendingOrders, Is.Not.Null);
            Assert.That(heart.Spent, Is.False);
            Assert.That(em.GetComponent<AmbientSoundComponent>(uid).Enabled);
            var centre = NumobTestKit.Tile(map, 13, 13);
            var crew = em.SpawnAttachedTo("MobHuman", centre);
            server.PlayerMan.SetAttachedEntity(pair.Player, crew);
            em.EventBus.RaiseLocalEvent(uid, new InteractHandEvent(crew, uid));
            hearts.Pump((uid, heart));
            Assert.That(heart.NextWave, Is.EqualTo(1));
            server.System<TagSystem>().AddTag(crew, "InstantDoAfters");
            em.EventBus.RaiseLocalEvent(uid, new InteractHandEvent(crew, uid));
            Assert.That(heart.Spent, Is.False, "A fractional first tick cannot seal the vein.");
            for (var tick = 1; tick < 12; tick++)
                hearts.Pump((uid, heart));
            Assert.That(heart.Delivered, Is.EqualTo(FixedPoint2.New(10)));
            em.EventBus.RaiseLocalEvent(uid, new InteractHandEvent(crew, uid));
            Assert.That(heart.Spent);
            Assert.That(em.GetComponent<AmbientSoundComponent>(uid).Enabled, Is.False);
            Assert.That(heart.Growing, Is.False);
            var held = server.System<SharedHandsSystem>().GetActiveItem(crew);
            Assert.That(held, Is.Not.Null);
            Assert.That(server.System<SharedSolutionContainerSystem>().TryGetDrainableSolution(held!.Value, out _, out var liquid));
            Assert.That(liquid!.GetTotalPrototypeQuantity("WGProgenitorIchor"), Is.EqualTo(heart.Delivered));
            server.PlayerMan.SetAttachedEntity(pair.Player, previous);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A player well outside the chamber is sent the heart and hears its idle beat.</summary>
    [Test]
    public async Task BeatCarriesPastChamber()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var previous = pair.Player!.AttachedEntity;
        EntityUid uid = default;
        await server.WaitPost(() => server.CfgMan.SetCVar(CVars.NetPVS, true));
        try
        {
            await server.WaitPost(() =>
            {
                NumobTestKit.Floor(pair, map, 26, 8, gravity: true);
                uid = em.SpawnAttachedTo("WGProgenitorHeart", NumobTestKit.Tile(map, 0, 3));
                var crew = em.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 19, 3));
                server.PlayerMan.SetAttachedEntity(pair.Player, crew);
            });
            await pair.RunSeconds(2f);
            await client.WaitAssertion(() =>
            {
                var heart = client.EntMan.GetEntity(em.GetNetEntity(uid));
                Assert.That(client.EntMan.TryGetComponent<AmbientSoundComponent>(heart, out var beat),
                    "The heart never reached the client.");
                Assert.That(client.System<AmbientSoundSystem>().IsActive((heart, beat!)),
                    "The heart cannot be heard 19 tiles away.");
            });
        }
        finally
        {
            await server.WaitPost(() =>
            {
                server.PlayerMan.SetAttachedEntity(pair.Player, previous);
                server.CfgMan.SetCVar(CVars.NetPVS, false);
            });
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>Every harvest seals the vein for exactly an hour. Only the sound returns at halfway.</summary>
    [TestCase(25)]
    [TestCase(500)]
    public async Task HeartRegrowth(int amount)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 28, 28, gravity: true);
            var at = NumobTestKit.Tile(map, 13, 13);
            var uid = em.SpawnAttachedTo("WGProgenitorHeart", at);
            var heart = em.GetComponent<WGProgenitorHeartComponent>(uid);
            var fullVolume = em.GetComponent<AmbientSoundComponent>(uid).Volume;
            var crew = em.SpawnAttachedTo("MobHuman", at);
            var previous = pair.Player!.AttachedEntity;
            server.PlayerMan.SetAttachedEntity(pair.Player, crew);
            var hearts = server.System<WGProgenitorHeartSystem>();
            void Touch() => em.EventBus.RaiseLocalEvent(uid, new InteractHandEvent(crew, uid));
            Touch();
            hearts.Pump((uid, heart));
            heart.Delivered = amount;
            server.System<TagSystem>().AddTag(crew, "InstantDoAfters");
            Touch();
            var now = server.ResolveDependency<IGameTiming>().CurTime;
            Assert.That(heart.RecoverAt, Is.EqualTo(now + TimeSpan.FromHours(1)));
            em.DeleteEntity(server.System<SharedHandsSystem>().GetActiveItem(crew)!.Value);
            heart.RecoverAt = now + TimeSpan.FromMinutes(30) + TimeSpan.FromSeconds(1);
            hearts.Pump((uid, heart));
            var sound = em.GetComponent<AmbientSoundComponent>(uid);
            Assert.That(sound.Enabled, Is.False);
            heart.RecoverAt = now + TimeSpan.FromMinutes(30);
            hearts.Pump((uid, heart));
            Assert.That(sound.Enabled);
            Assert.That(sound.Volume, Is.EqualTo(-18));
            heart.RecoverAt = now + TimeSpan.FromSeconds(1);
            Touch();
            Assert.That(heart.Growing, Is.False);
            heart.RecoverAt = now;
            hearts.Pump((uid, heart));
            Assert.That(heart.Spent, Is.False);
            Assert.That(heart.Delivered, Is.EqualTo(FixedPoint2.Zero));
            Assert.That(heart.NextWave, Is.Zero);
            Assert.That(heart.Defenders, Is.Empty);
            Assert.That(heart.PendingOrders, Is.Not.Null);
            Assert.That(sound.Volume, Is.EqualTo(fullVolume));
            Touch();
            hearts.Pump((uid, heart));
            Assert.That(heart.NextWave, Is.EqualTo(1));
            Assert.That(heart.Delivered, Is.GreaterThan(FixedPoint2.Zero));
            server.PlayerMan.SetAttachedEntity(pair.Player, previous);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>At the Avatar cap, an interrupted draw leaves the full partial harvest available.</summary>
    [Test]
    public async Task InterruptedHarvest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var previous = pair.Player!.AttachedEntity;
        var at = NumobTestKit.Tile(map, 13, 13);
        EntityUid uid = default, crew = default;
        void Touch() => em.EventBus.RaiseLocalEvent(uid, new InteractHandEvent(crew, uid));
        bool Harvesting() => em.GetComponent<DoAfterComponent>(crew).DoAfters.Values
            .Any(draw => draw.Args.Event is WGHarvestDoAfterEvent && !draw.Cancelled && !draw.Completed);
        await server.WaitPost(() => NumobTestKit.Floor(pair, map, 26, 26, gravity: true));
        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            NumobTestKit.FillAir(pair, map);
            uid = em.SpawnAttachedTo("WGProgenitorHeart", at);
            crew = em.SpawnAttachedTo("MobHuman", at);
            server.PlayerMan.SetAttachedEntity(pair.Player, crew);
            Touch();
            var heart = em.GetComponent<WGProgenitorHeartComponent>(uid);
            heart.Delivered = 400;
            heart.Seconds = 260;
            heart.NextWave = 9;
            var missing = em.SpawnAttachedTo("WGHeartAvatar", NumobTestKit.Tile(map, 1, 1));
            heart.Avatar = missing;
            em.DeleteEntity(missing);
            server.System<WGProgenitorHeartSystem>().Pump((uid, heart));
            Assert.That(heart.Delivered, Is.EqualTo(FixedPoint2.New(400)));
            Assert.That(heart.Avatar, Is.Not.Null.And.Not.EqualTo(missing));
            Assert.That(heart.Defenders.Single(), Is.EqualTo(heart.Avatar));
            // Keep the reserve locked without letting combat interrupt the pickup.
            var avatar = heart.Avatar!.Value;
            server.System<HTNSystem>().SetHTNEnabled((avatar, em.GetComponent<HTNComponent>(avatar)), false);
            Touch();
            Assert.That(Harvesting());
            Assert.That(heart.Spent, Is.False);
            server.System<SharedTransformSystem>().SetCoordinates(crew, NumobTestKit.Tile(map, 17, 13));
        });
        await pair.RunSeconds(2.5f);
        await server.WaitAssertion(() =>
        {
            var heart = em.GetComponent<WGProgenitorHeartComponent>(uid);
            Assert.That(heart.Growing);
            Assert.That(heart.Delivered, Is.EqualTo(FixedPoint2.New(400)));
            Assert.That(Harvesting(), Is.False);
            server.System<SharedTransformSystem>().SetCoordinates(crew, at);
            Touch();
            Assert.That(Harvesting());
            Assert.That(heart.Spent, Is.False);
        });
        await pair.RunSeconds(2.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<WGProgenitorHeartComponent>(uid).Spent);
            var held = server.System<SharedHandsSystem>().GetActiveItem(crew);
            Assert.That(held, Is.Not.Null);
            Assert.That(server.System<SharedSolutionContainerSystem>().TryGetDrainableSolution(held!.Value, out _, out var liquid));
            Assert.That(liquid!.Volume, Is.EqualTo(FixedPoint2.New(400)));
            server.PlayerMan.SetAttachedEntity(pair.Player, previous);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A single bladder can take the whole supply, with escalating reinforcements and one Avatar.</summary>
    [Test]
    public async Task PumpWithCrew()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var chemistry = server.System<SharedSolutionContainerSystem>();
        var hearts = server.System<WGProgenitorHeartSystem>();
        var groups = server.System<MobGroupSystem>();
        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 26, 26, gravity: true);
            var centre = NumobTestKit.Tile(map, 13, 13);
            var uid = em.SpawnAttachedTo("WGProgenitorHeart", centre);
            var heart = em.GetComponent<WGProgenitorHeartComponent>(uid);
            hearts.Pump((uid, heart));
            Assert.That(heart.NextWave, Is.Zero);

            var crew = em.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 14, 13));
            var previous = pair.Player!.AttachedEntity;
            server.PlayerMan.SetAttachedEntity(pair.Player, crew);
            em.EventBus.RaiseLocalEvent(uid, new InteractHandEvent(crew, uid));
            Assert.That(heart.Growing);
            em.EventBus.RaiseLocalEvent(uid, new InteractHandEvent(crew, uid));
            Assert.That(heart.Spent, Is.False, "An empty bud cannot be pulled off accidentally.");
            // A sealed room cannot farm the heart without facing defenders.
            var walls = new List<EntityUid>();
            for (var x = -2; x <= 2; x++)
            {
                for (var y = -2; y <= 2; y++)
                {
                    if (Math.Abs(x) == 2 || Math.Abs(y) == 2)
                        walls.Add(em.SpawnAttachedTo("WallSolid", NumobTestKit.Tile(map, 13 + x, 13 + y)));
                }
            }

            hearts.Pump((uid, heart));
            Assert.That(heart.NextWave, Is.Zero, "A sealed heart cannot start pumping.");
            foreach (var wall in walls)
                em.DeleteEntity(wall);

            var totals = new[] { 25, 60, 95, 130, 175, 220, 285, 350, 425, 500 };
            var previousCount = 0;
            var avatars = new HashSet<EntityUid>();
            for (var wave = 0; wave < totals.Length; wave++)
            {
                while (heart.Seconds < (wave + 1) * 30)
                {
                    var last = heart.Delivered;
                    if (last == 400)
                    {
                        var avatar = heart.Avatar;
                        Assert.That(avatar, Is.Not.Null);
                        Assert.That(wave, Is.EqualTo(8));
                        Assert.That(heart.Defenders.Single(guard =>
                            em.GetComponent<MetaDataComponent>(guard).EntityPrototype!.ID == "WGHeartAvatar"), Is.EqualTo(avatar));
                        avatars.Add(avatar!.Value);
                        var seconds = heart.Seconds;
                        hearts.Pump((uid, heart));
                        Assert.That(heart.Delivered, Is.EqualTo(last));
                        Assert.That(heart.Seconds, Is.EqualTo(seconds));
                        server.System<MobStateSystem>().ChangeMobState(avatar.Value, MobState.Dead);
                        Assert.That(heart.Avatar, Is.Null);
                    }
                    hearts.Pump((uid, heart));
                    Assert.That(heart.Delivered, Is.GreaterThan(last));
                }

                Assert.That(heart.Delivered, Is.EqualTo(FixedPoint2.New(totals[wave])));
                Assert.That(heart.NextWave, Is.EqualTo(wave + 1));
                var total = totals[wave];
                var level = total switch { < 60 => 1, < 175 => 2, < 350 => 3, < 500 => 4, _ => 5 };
                Assert.That(server.System<SharedAppearanceSystem>().TryGetData<int>(uid, StorageFillVisuals.FillLevel, out var shown));
                Assert.That(shown, Is.EqualTo(level));

                var expectedPods = new[] { 0, 0, 0, 3, 3, 6, 14, 18, 33, 43 }[wave];
                // Pump runs without advancing simulation time, so every burst is still pending.
                Assert.That(Pustules(em).Count, Is.EqualTo(expectedPods));
                Assert.That(em.GetComponent<AmbientSoundComponent>(uid).Enabled, Is.EqualTo(total < 50));
                if (total is >= 50 and < 500)
                {
                    Assert.That(heart.Heartbeat, Is.Not.Null);
                    var beat = em.GetComponent<AudioComponent>(heart.Heartbeat!.Value);
                    Assert.That(beat.Params.Loop);
                    Assert.That(beat.Params.Pitch, Is.EqualTo(total < 350 ? 1.25f : 1.6f).Within(0.001f));
                }
                else
                    Assert.That(heart.Heartbeat, Is.Null);

                Assert.That(heart.Defenders.Count, Is.InRange(heart.Waves[wave].Guards.Count, heart.MaxAlive));
                Assert.That(heart.Defenders.Count, Is.GreaterThanOrEqualTo(previousCount));
                previousCount = heart.Defenders.Count;
                foreach (var guard in heart.Defenders)
                {
                    var position = em.GetComponent<TransformComponent>(guard).Coordinates.Position;
                    Assert.That((position - centre.Position).Length(), Is.InRange(10f, 11f));
                    Assert.That(em.GetComponent<NumobComponent>(guard).ActiveRoot?.Id, Is.EqualTo("WGNumobCompound"));
                    Assert.That(em.GetComponent<WGHeartDefenderComponent>(guard).Heart, Is.EqualTo(uid));
                    if (em.GetComponent<MetaDataComponent>(guard).EntityPrototype!.ID == "WGHeartAvatar")
                    {
                        Assert.That(wave, Is.EqualTo(8));
                        avatars.Add(guard);
                    }
                }

                if (wave == 0)
                {
                    Assert.That(groups.SameGroup(heart.Defenders.First(), heart.Defenders.Last()));
                    var cap = heart.MaxAlive;
                    heart.MaxAlive = heart.Defenders.Count + 1;
                    hearts.Pump((uid, heart));
                    Assert.That(heart.NextWave, Is.EqualTo(1), "Wait for the whole wave to fit.");
                    Assert.That(heart.Delivered, Is.EqualTo(FixedPoint2.New(25)));
                    heart.MaxAlive = cap;
                }

                foreach (var guard in heart.Defenders)
                    em.DeleteEntity(guard);
            }

            hearts.Pump((uid, heart));
            Assert.That(avatars, Has.Count.EqualTo(1));
            server.System<TagSystem>().AddTag(crew, "InstantDoAfters");
            em.EventBus.RaiseLocalEvent(uid, new InteractHandEvent(crew, uid));
            var hands = server.System<SharedHandsSystem>();
            var held = hands.GetActiveItem(crew);
            Assert.That(held, Is.Not.Null);
            Assert.That(em.HasComponent<WGIchorBladderComponent>(held!.Value));
            Assert.That(chemistry.TryGetDrainableSolution(held.Value, out _, out var liquid));
            Assert.That(liquid!.GetTotalPrototypeQuantity("WGProgenitorIchor"), Is.EqualTo(FixedPoint2.New(500)));
            Assert.That(heart.Spent);
            Assert.That(server.System<SharedAppearanceSystem>().TryGetData<int>(uid, StorageFillVisuals.FillLevel, out var hidden));
            Assert.That(hidden, Is.Zero);
            em.DeleteEntity(held.Value);
            em.EventBus.RaiseLocalEvent(uid, new InteractHandEvent(crew, uid));
            Assert.That(heart.Growing, Is.False);
            Assert.That(hands.GetActiveItem(crew), Is.Null);
            server.PlayerMan.SetAttachedEntity(pair.Player, previous);
        });
        await pair.CleanReturnAsync();
    }
}
