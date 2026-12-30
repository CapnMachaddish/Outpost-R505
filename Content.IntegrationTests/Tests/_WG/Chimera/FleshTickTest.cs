#nullable enable
using System.Linq;
using System.Numerics;
using Content.Server._WG.Chimera;
using Content.Server.Body.Components;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Maps;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Content.Shared.Interaction;
using Content.Shared.Weapons.Melee.Events;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Shared.Projectiles;
using Robust.Client.GameObjects;
using Content.Shared.Tag;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Chimera;

[TestFixture, NonParallelizable]
public sealed class FleshTickTest
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task PlanetLeapDoesNotKillTheTick(bool misses)
    {
        await using var pair = await PoolManager.GetServerClient();
        await PlanetFixture.EnableFeature(pair);
        var layers = await PlanetFixture.BuildStandalone(pair);
        var server = pair.Server;
        var em = server.EntMan;
        EntityUid tick = default, host = default;
        await server.WaitPost(() =>
        {
            var ground = layers[0];
            var maps = server.System<SharedMapSystem>();
            var floor = server.ResolveDependency<ITileDefinitionManager>()["FloorFlesh"];
            for (var x = -4; x <= 4; x++)
            for (var y = -4; y <= 4; y++)
                maps.SetTile((ground, em.GetComponent<Robust.Shared.Map.Components.MapGridComponent>(ground)), new Vector2i(x, y), new Tile(floor.TileId));
            host = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(ground, new Vector2(3.3f, 0.5f)));
            tick = em.SpawnAttachedTo("WGMobFleshTick", new EntityCoordinates(ground, new Vector2(0.5f, 0.5f)));
        });
        await pair.RunSeconds(0.25f);
        await server.WaitAssertion(() => Assert.That(em.GetComponent<WGFleshTickComponent>(tick).Leaping, Is.True, "The tick must actually be in flight before testing a miss."));
        if (misses)
            await server.WaitPost(() => em.DeleteEntity(host));
        await pair.RunSeconds(5);
        await server.WaitAssertion(() =>
        {
            var damage = em.GetComponent<DamageableComponent>(tick);
            Assert.That(server.System<MobStateSystem>().IsAlive(tick), Is.True,
                $"Tick died after jumping: {string.Join(", ", damage.Damage.DamageDict)}");
            Assert.That(damage.TotalDamage.Float(), Is.Zero,
                $"Jump damaged tick: {string.Join(", ", damage.Damage.DamageDict)}");
        });
        await PlanetFixture.Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MeleeBiteLatchesButCannotAttackWhileAttachedOrJustRemoved()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        await server.WaitAssertion(() =>
        {
            server.System<SharedMapSystem>().CreateMap(out var mapId);
            var coords = new MapCoordinates(Vector2.Zero, mapId);
            var host = em.Spawn("MobHuman", coords);
            var tick = em.Spawn("WGMobFleshTick", coords);
            var hit = new MeleeHitEvent(new() { host }, tick, tick, new DamageSpecifier(), null);
            hit.IsHit = false;
            em.EventBus.RaiseLocalEvent(tick, hit);
            Assert.That(em.GetComponent<WGFleshTickComponent>(tick).Host, Is.Null);
            hit.IsHit = true;
            em.EventBus.RaiseLocalEvent(tick, hit);
            Assert.That(em.GetComponent<WGFleshTickComponent>(tick).Host, Is.EqualTo(host));
            var attempt = new AttemptMeleeEvent();
            em.EventBus.RaiseLocalEvent(tick, ref attempt);
            Assert.That(attempt.Cancelled, Is.True);
            server.System<WGFleshTickSystem>().RemoveFromHost((tick, em.GetComponent<WGFleshTickComponent>(tick)), host);
            attempt = new AttemptMeleeEvent();
            em.EventBus.RaiseLocalEvent(tick, ref attempt);
            Assert.That(attempt.Cancelled, Is.True);
            em.EventBus.RaiseLocalEvent(tick, hit);
            Assert.That(em.GetComponent<WGFleshTickComponent>(tick).Host, Is.Null);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NearbyTickLeapsAndRemovalAllowsTimeToReact()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        EntityUid map = default, tick = default, host = default;
        await server.WaitPost(() =>
        {
            var maps = server.System<SharedMapSystem>();
            map = maps.CreateMap(out var mapId);
            var grid = server.System<SharedMapSystem>().CreateGridEntity(mapId);
            var floor = server.ResolveDependency<ITileDefinitionManager>()["FloorFlesh"];
            for (var x = -4; x <= 4; x++)
            for (var y = -4; y <= 4; y++)
                maps.SetTile(grid, new Vector2i(x, y), new Tile(floor.TileId));
            host = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, new Vector2(2.5f, 0.5f)));
            tick = em.SpawnAttachedTo("WGMobFleshTick", new EntityCoordinates(grid, new Vector2(0.5f, 0.5f)));
        });
        await pair.RunSeconds(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<EmbeddableProjectileComponent>(tick).EmbeddedIntoUid, Is.EqualTo(host), "The real movement/collision path did not latch.");
            Assert.That(server.System<SharedInteractionSystem>().InteractHand(host, tick), Is.True);
            Assert.That(em.GetComponent<EmbeddableProjectileComponent>(tick).EmbeddedIntoUid, Is.EqualTo(host), "Pulling a tick off must take a moment.");
        });
        // Longer than the pulse interval, so a bite lands during the pull.
        await pair.RunSeconds(2.5f);
        await server.WaitAssertion(() => Assert.That(em.GetComponent<EmbeddableProjectileComponent>(tick).EmbeddedIntoUid, Is.Null));
        await server.WaitPost(() => em.DeleteEntity(map));
        await pair.CleanReturnAsync();
    }

    /// <summary>Ticks that bite from a tile away are drawn on the host's body, apart and over it, and beside it once pulled off.</summary>
    [Test]
    public async Task LatchedTicksAreDrawnOnTheBody()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var em = server.EntMan;
        var xforms = server.System<SharedTransformSystem>();
        EntityUid grid = default, host = default;
        var ticks = new EntityUid[3];
        await server.WaitAssertion(() =>
        {
            var maps = server.System<SharedMapSystem>();
            maps.CreateMap(out var mapId);
            var made = maps.CreateGridEntity(mapId);
            grid = made.Owner;
            var floor = server.ResolveDependency<ITileDefinitionManager>()["FloorFlesh"];
            for (var x = -3; x <= 3; x++)
            for (var y = -3; y <= 3; y++)
                maps.SetTile(made, new Vector2i(x, y), new Tile(floor.TileId));

            host = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, new Vector2(0.5f, 0.5f)));
            var bites = new[] { new Vector2(0f, -1.2f), new Vector2(1.2f, 0f), new Vector2(-1.2f, 0f) };
            for (var i = 0; i < ticks.Length; i++)
            {
                ticks[i] = em.SpawnAttachedTo("WGMobFleshTick", new EntityCoordinates(grid, new Vector2(0.5f, 0.5f) + bites[i]));
                var hit = new MeleeHitEvent(new() { host }, ticks[i], ticks[i], new DamageSpecifier(), null) { IsHit = true };
                em.EventBus.RaiseLocalEvent(ticks[i], hit);
                Assert.That(em.GetComponent<WGFleshTickComponent>(ticks[i]).Host, Is.EqualTo(host));
            }

            // The client is sent what its player is near.
            server.PlayerMan.SetAttachedEntity(pair.Player!, host);
        });
        await pair.RunTicksSync(10);

        await client.WaitAssertion(() =>
        {
            var clientXforms = client.System<SharedTransformSystem>();
            var clientHost = pair.ToClientUid(host);
            var middle = clientXforms.GetWorldPosition(clientHost);
            var depth = client.EntMan.GetComponent<SpriteComponent>(clientHost).DrawDepth;
            var places = ticks.Select(tick => clientXforms.GetWorldPosition(pair.ToClientUid(tick))).ToArray();
            Assert.Multiple(() =>
            {
                foreach (var tick in ticks)
                {
                    var uid = pair.ToClientUid(tick);
                    Assert.That((clientXforms.GetWorldPosition(uid) - middle).Length(), Is.LessThan(0.3f), "On the body.");
                    Assert.That(client.EntMan.GetComponent<SpriteComponent>(uid).DrawDepth, Is.GreaterThan(depth), "Over the body.");
                }

                Assert.That((places[0] - places[1]).Length(), Is.GreaterThan(0.2f));
                Assert.That((places[1] - places[2]).Length(), Is.GreaterThan(0.2f));
                Assert.That((places[0] - places[2]).Length(), Is.GreaterThan(0.2f));
            });
        });

        await server.WaitAssertion(() =>
            Assert.That(server.System<WGFleshTickSystem>().TryStartPullOff((ticks[0], em.GetComponent<WGFleshTickComponent>(ticks[0])), host), Is.True));
        for (var i = 0; i < 30 && !Freed(); i++)
            await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(Freed(), Is.True, "It was not pulled off.");
            Assert.That((xforms.GetWorldPosition(ticks[0]) - xforms.GetWorldPosition(host)).Length(), Is.GreaterThan(0.5f), "Pulled off, it is beside the host.");
        });

        await server.WaitPost(() =>
        {
            server.PlayerMan.SetAttachedEntity(pair.Player!, null);
            em.DeleteEntity(em.GetComponent<TransformComponent>(grid).MapUid!.Value);
        });
        await pair.CleanReturnAsync();

        bool Freed() => em.GetComponent<EmbeddableProjectileComponent>(ticks[0]).EmbeddedIntoUid == null;
    }

    /// <summary>A plain click attacks in combat mode, so an alt-click has to work there, from the host or a helper.</summary>
    [TestCase(false, 1)]
    [TestCase(true, 1)]
    [TestCase(false, 2)]
    public async Task AltClickPullsOffInCombatModeWithAFreeHand(bool byHelper, int heldItems)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        EntityUid map = default, tick = default, host = default;
        await server.WaitAssertion(() =>
        {
            var maps = server.System<SharedMapSystem>();
            map = maps.CreateMap(out var mapId);
            var grid = maps.CreateGridEntity(mapId);
            var floor = server.ResolveDependency<ITileDefinitionManager>()["FloorFlesh"];
            for (var x = -2; x <= 2; x++)
            for (var y = -2; y <= 2; y++)
                maps.SetTile(grid, new Vector2i(x, y), new Tile(floor.TileId));

            var coords = new EntityCoordinates(grid, new Vector2(0.5f, 0.5f));
            host = em.SpawnAttachedTo("MobHuman", coords);
            tick = em.SpawnAttachedTo("WGMobFleshTick", coords);
            Assert.That(server.System<WGFleshTickSystem>().TryLatch((tick, em.GetComponent<WGFleshTickComponent>(tick)), host), Is.True);

            var user = byHelper ? em.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, new Vector2(1.3f, 0.5f))) : host;
            var hands = server.System<SharedHandsSystem>();
            for (var i = 0; i < heldItems; i++)
                Assert.That(hands.TryPickupAnyHand(user, em.SpawnAttachedTo("Crowbar", coords), checkActionBlocker: false), Is.True);

            server.System<SharedCombatModeSystem>().SetInCombatMode(user, true);
            var interaction = server.System<SharedInteractionSystem>();
            var tickCoords = em.GetComponent<TransformComponent>(tick).Coordinates;
            interaction.UserInteraction(user, tickCoords, tick, altInteract: true);
            Assert.That(em.GetComponent<WGFleshTickComponent>(tick).Host, Is.EqualTo(host), "Pulling a tick off must take a moment.");
        });
        await pair.RunSeconds(2.5f);
        await server.WaitAssertion(() =>
        {
            var embeddedIn = em.GetComponent<EmbeddableProjectileComponent>(tick).EmbeddedIntoUid;
            if (heldItems < 2)
                Assert.That(embeddedIn, Is.Null);
            else
                Assert.That(embeddedIn, Is.EqualTo(host), "Full hands must not pull a tick off.");
        });
        await server.WaitPost(() => em.DeleteEntity(map));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LatchPulseRemovalAndDetachedNoOp()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        await server.WaitAssertion(() =>
        {
            server.System<SharedMapSystem>().CreateMap(out var mapId);
            var coordinates = new MapCoordinates(Vector2.Zero, mapId);
            // Latch before the NPC gets a turn to bite the host on its own.
            var host = em.Spawn("MobHuman", coordinates);
            var tick = em.Spawn("WGMobFleshTick", coordinates);
            var system = server.System<WGFleshTickSystem>();
            var component = em.GetComponent<WGFleshTickComponent>(tick);
            Assert.That(system.TryLatch((tick, component), host), Is.True);
            Assert.That(em.GetComponent<EmbeddableProjectileComponent>(tick).EmbeddedIntoUid, Is.EqualTo(host));

            var bloodstream = em.GetComponent<BloodstreamComponent>(host);
            var solutions = server.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.ResolveSolution(host,
                bloodstream.ChemicalSolutionName,
                ref bloodstream.ChemicalSolution,
                out var chemicals), Is.True);
            Assert.That(solutions.ResolveSolution(host,
                bloodstream.BloodSolutionName,
                ref bloodstream.BloodSolution,
                out var blood), Is.True);

            var target = component.TargetPart!.Value;
            var (type, symmetry) = server.System<SharedBodySystem>().ConvertTargetBodyPart(target);
            var part = server.System<SharedBodySystem>()
                .GetBodyChildrenOfType(host, type, symmetry: symmetry)
                .First().Id;
            var partDamage = em.GetComponent<DamageableComponent>(part);

            var chemicalBefore = chemicals!.GetReagentQuantity(new ReagentId("NaturalLetoferol", null));
            var bloodBefore = blood!.Volume;
            var damageBefore = partDamage.TotalDamage;

            Assert.That(system.Pulse((tick, component)), Is.True);
            Assert.That(chemicals.GetReagentQuantity(new ReagentId("NaturalLetoferol", null)), Is.EqualTo(chemicalBefore + FixedPoint2.New(0.5)));
            Assert.That(blood.Volume, Is.EqualTo(bloodBefore - 1));
            // Native limb modifiers scale the pulse, but it must injure the chosen attachment site.
            Assert.That(partDamage.TotalDamage, Is.GreaterThan(damageBefore));

            Assert.That(system.RemoveFromHost((tick, component), host), Is.True);
            Assert.That(em.GetComponent<EmbeddableProjectileComponent>(tick).EmbeddedIntoUid, Is.Null);

            chemicalBefore = chemicals.GetReagentQuantity(new ReagentId("NaturalLetoferol", null));
            bloodBefore = blood.Volume;
            damageBefore = partDamage.TotalDamage;
            Assert.That(system.Pulse((tick, component)), Is.False);
            Assert.That(chemicals.GetReagentQuantity(new ReagentId("NaturalLetoferol", null)), Is.EqualTo(chemicalBefore));
            Assert.That(blood.Volume, Is.EqualTo(bloodBefore));
            Assert.That(partDamage.TotalDamage, Is.EqualTo(damageBefore));
            Assert.That(system.TryLatch((tick, component), host), Is.True);
            server.System<MobStateSystem>().ChangeMobState(tick, MobState.Dead);
            Assert.That(em.GetComponent<EmbeddableProjectileComponent>(tick).EmbeddedIntoUid, Is.Null);
            Assert.That(em.GetComponent<EmbeddedContainerComponent>(host).EmbeddedObjects.Contains(tick), Is.False);
            Assert.That(component.DeathSoundPlayed, Is.True);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A tick adds half as much to blood that carries enough letoferol of either kind.</summary>
    [TestCase("NaturalLetoferol", 5f, 0.25f)]
    [TestCase("Letoferol", 5f, 0.25f)]
    [TestCase("NaturalLetoferol", 4.5f, 0.5f)]
    public async Task InjectsLessIntoAHostFullOfLetoferol(string carried, float units, float injected)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        await server.WaitAssertion(() =>
        {
            server.System<SharedMapSystem>().CreateMap(out var mapId);
            var coordinates = new MapCoordinates(Vector2.Zero, mapId);
            var host = em.Spawn("MobHuman", coordinates);
            var tick = em.Spawn("WGMobFleshTick", coordinates);
            var component = em.GetComponent<WGFleshTickComponent>(tick);
            var system = server.System<WGFleshTickSystem>();
            Assert.That(system.TryLatch((tick, component), host), Is.True);

            Assert.That(server.System<Content.Server.Body.Systems.BloodstreamSystem>().TryAddToChemicals(host,
                new Content.Shared.Chemistry.Components.Solution(carried, FixedPoint2.New(units))), Is.True);
            Assert.That(server.System<SharedSolutionContainerSystem>()
                .TryGetSolution(host, BloodstreamComponent.DefaultChemicalsSolutionName, out _, out var chemicals), Is.True);
            var before = chemicals!.Volume;
            Assert.That(system.Pulse((tick, component)), Is.True);
            Assert.That(chemicals.Volume - before, Is.EqualTo(FixedPoint2.New(injected)));
            em.DeleteEntity(server.System<SharedMapSystem>().GetMap(mapId));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ChimeraTargetsAreImmuneAndHostCapIsThree()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;

        await server.WaitAssertion(() =>
        {
            server.System<SharedMapSystem>().CreateMap(out var mapId);
            var coordinates = new MapCoordinates(Vector2.Zero, mapId);
            var host = em.Spawn("MobHuman", coordinates);
            var system = server.System<WGFleshTickSystem>();

            server.System<TagSystem>().AddTag(host, new ProtoId<TagPrototype>("Chimera"));
            var immuneTick = em.Spawn("WGMobFleshTick", coordinates);
            var immuneComponent = em.GetComponent<WGFleshTickComponent>(immuneTick);
            Assert.That(system.TryLatch((immuneTick, immuneComponent), host), Is.False);

            server.System<TagSystem>().RemoveTag(host, new ProtoId<TagPrototype>("Chimera"));
            for (var i = 0; i < 3; i++)
            {
                var tick = em.Spawn("WGMobFleshTick", coordinates);
                Assert.That(system.TryLatch((tick, em.GetComponent<WGFleshTickComponent>(tick)), host), Is.True);
            }

            var fourth = em.Spawn("WGMobFleshTick", coordinates);
            Assert.That(system.TryLatch((fourth, em.GetComponent<WGFleshTickComponent>(fourth)), host), Is.False);
        });

        await pair.CleanReturnAsync();
    }
}
