#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client.UserInterface.Systems.Actions;
using Content.IntegrationTests.Pair;
using Content.Server.Projectiles;
using Content.Shared._WG.RMCCore.Actions;
using Content.Shared._WG.RMCCore.Slow;
using Content.Shared._WG.Xenonids.AcidMine;
using Content.Shared._WG.Xenonids.Bombard;
using Content.Shared._WG.Xenonids.Construction.DeployedTraps;
using Content.Shared._WG.Xenonids.DeployTraps;
using Content.Shared._WG.Xenonids.Hive;
using Content.Shared._WG.Xenonids.Insight;
using Content.Shared._WG.Xenonids.Plasma;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Melee;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;

namespace Content.IntegrationTests.Tests._WG.Xenonids;

/// <summary>Boiler area damage and Sapper placement on ships and in open space (report 2538).</summary>
[TestFixture]
public sealed class XenoBoilerTest
{
    /// <summary>Check real projectile impacts, including the shotgun's separate insight and bonus damage path.</summary>
    [Test]
    public async Task ImpactsRespectHiveAndDamageObjects()
    {
        await using var pair = await PoolManager.GetServerClient();
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        await pair.Server.WaitAssertion(() =>
        {
            var hives = em.System<SharedXenoHiveSystem>();
            var projectiles = em.System<ProjectileSystem>();
            var shooter = em.SpawnAttachedTo("RMCXenoBoilerSapper", map.GridCoords);
            var insight = em.System<XenoInsightSystem>();
            var index = 0;

            void Hit(string proto, string targetProto, bool damage)
            {
                var tile = new Vector2i(++index, 0);
                em.System<SharedMapSystem>().SetTile(map.Grid, tile, map.Tile.Tile);
                var coords = new EntityCoordinates(map.Grid, index + 0.5f, 0.5f);
                var target = em.SpawnAttachedTo(targetProto, coords);
                var shot = em.SpawnAttachedTo(proto, coords);
                hives.SetSameHive(shooter, shot);
                var projectile = em.GetComponent<ProjectileComponent>(shot);
                projectiles.SetShooter(shot, projectile, shooter);
                var body = em.GetComponent<DamageableComponent>(target);
                var before = body.TotalDamage;
                var physics = em.GetComponent<PhysicsComponent>(shot);
                if (targetProto is "WallXenoResin" or "WGXenoRunnerWild")
                {
                    var collision = new PreventCollideEvent(shot, target, physics, em.GetComponent<PhysicsComponent>(target),
                        em.GetComponent<FixturesComponent>(shot).Fixtures.Values.First(),
                        em.GetComponent<FixturesComponent>(target).Fixtures.Values.First());
                    em.EventBus.RaiseLocalEvent(shot, ref collision);
                    Assert.That(collision.Cancelled, Is.EqualTo(targetProto == "WGXenoRunnerWild"), targetProto);
                }

                projectiles.ProjectileCollide((shot, projectile, physics), target);
                Assert.That(body.TotalDamage > before, Is.EqualTo(damage), $"{proto} against {targetProto}");
            }

            foreach (var target in new[] { "WallSolid", "CrateGenericSteel", "WeaponTurretNanoTrasen" })
                Hit("XenoBombardAcidProjectile", target, true);

            foreach (var target in new[] { "WGXenoRunnerWild", "CMXenoRunner", "WallXenoResin", "XenoTrapperTrap" })
            {
                Hit("XenoBombardAcidProjectile", target, false);
                Hit("XenoAcidShotgunProjectile", target, false);
            }

            Assert.That(insight.GetInsight(shooter), Is.Zero);
            Hit("XenoAcidShotgunProjectile", "MobHuman", true);
            Assert.That(insight.GetInsight(shooter), Is.EqualTo(1));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>All three acid clouds inherit the caster's wild brood protection.</summary>
    [TestCase("RMCSmokeAcid")]
    [TestCase("RMCSmokeAcidShroud")]
    [TestCase("RMCSmokeAcidDeathcloud")]
    public async Task GasSparesWilds(string gas)
    {
        await using var pair = await PoolManager.GetServerClient();
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid wild = default, human = default;
        await pair.Server.WaitPost(() =>
        {
            var boiler = em.SpawnAttachedTo("RMCXenoBoiler", map.GridCoords.Offset(new Vector2(4, 0)));
            wild = em.SpawnAttachedTo("WGXenoRunnerWild", map.GridCoords);
            human = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            var smoke = em.SpawnAttachedTo(gas, map.GridCoords);
            em.System<SharedXenoHiveSystem>().SetSameHive(boiler, smoke);
        });

        await pair.RunTicksSync(5);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<DamageableComponent>(wild).TotalDamage.Float(), Is.Zero);
            Assert.That(em.GetComponent<DamageableComponent>(human).TotalDamage.Float(), Is.Positive);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A player walks to cancel Bombard, so only a wild Boiler is rooted while it casts (report 2521).</summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task OnlyWildBoilersAreRootedByBombard(bool player)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid boiler = default;
        await server.WaitPost(() =>
        {
            boiler = em.SpawnAttachedTo("RMCXenoBoiler", map.GridCoords);
            if (player)
                server.PlayerMan.SetAttachedEntity(pair.Player!, boiler);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var bombard = new XenoBombardActionEvent
            {
                Action = em.System<SharedRMCActionsSystem>().GetActionsWithEvent<XenoBombardActionEvent>(boiler).Single(),
                Target = map.GridCoords.Offset(new Vector2(5, 0)),
                Performer = boiler,
            };
            em.EventBus.RaiseLocalEvent(boiler, bombard);
            Assert.That(bombard.Handled, Is.True);
            Assert.That(em.HasComponent<ActiveDoAfterComponent>(boiler), Is.True, "Bombard never started.");
            Assert.That(em.HasComponent<RMCRootedComponent>(boiler), Is.EqualTo(!player));
            if (player)
                server.PlayerMan.SetAttachedEntity(pair.Player!, null);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Repeated placement requests must not also swing the claws or bypass the action cooldown.</summary>
    [Test]
    public async Task PlacementConsumesCombatClicks()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        EntityUid sapper = default;
        await server.WaitPost(() =>
        {
            sapper = server.EntMan.SpawnAttachedTo("RMCXenoBoilerSapper", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, sapper);
        });
        await pair.RunTicksSync(20);

        await client.WaitAssertion(() =>
        {
            var em = client.EntMan;
            var user = em.GetEntity(server.EntMan.GetNetEntity(sapper));
            var actions = em.System<SharedRMCActionsSystem>();
            var controller = client.ResolveDependency<IUserInterfaceManager>().GetUIController<ActionUIController>();
            var blocker = em.System<ActionBlockerSystem>();
            var claws = em.GetComponent<MeleeWeaponComponent>(user);
            var selection = typeof(ActionUIController).GetProperty(nameof(ActionUIController.SelectingTargetFor))!;
            Assert.That(blocker.CanAttack(user, weapon: (user, claws)), Is.True);

            void ClickTwice(EntityUid action, float x)
            {
                selection.SetValue(controller, action);
                Assert.That(blocker.CanAttack(user, weapon: (user, claws)), Is.False);
                foreach (var offset in new[] { 0f, 4f })
                {
                    var aim = new EntityCoordinates(map.CMapUid, x, offset);
                    em.RaisePredictiveEvent(new RequestPerformActionEvent(em.GetNetEntity(action), em.GetNetCoordinates(aim)));
                }
            }

            ClickTwice(actions.GetActionsWithEvent<XenoDeployTrapsActionEvent>(user).Single(), 3f);
            ClickTwice(actions.GetActionsWithEvent<XenoAcidMineActionEvent>(user).Single(), 6f);
            selection.SetValue(controller, null);
            Assert.That(blocker.CanAttack(user, weapon: (user, claws)), Is.True);
        });
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            Assert.That(em.EntityQuery<XenoDeployedTrapsComponent>().Count(t => t.PlacedBy == sapper), Is.EqualTo(5));
            Assert.That(em.EntityQuery<XenoAcidBlastComponent>().Count(t => t.Attached == sapper), Is.EqualTo(9));
            server.PlayerMan.SetAttachedEntity(pair.Player!, null);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Open-space support must not let a Sapper cast through a ship hull or beyond range.</summary>
    [Test]
    public async Task RejectedTargetsCostNoPlasma()
    {
        await using var pair = await PoolManager.GetServerClient();
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid sapper = default;
        await pair.Server.WaitPost(() =>
        {
            em.System<SharedMapSystem>().SetTile(map.Grid, new Vector2i(1, 0), map.Tile.Tile);
            em.SpawnAttachedTo("WallSolid", new EntityCoordinates(map.Grid, 1.5f, 0.5f));
            sapper = em.SpawnAttachedTo("RMCXenoBoilerSapper", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
        });
        await pair.RunTicksSync(3);
        await pair.Server.WaitAssertion(() =>
        {
            var plasma = em.GetComponent<XenoPlasmaComponent>(sapper);
            var before = plasma.Plasma;
            var actions = em.System<SharedRMCActionsSystem>();
            foreach (var target in new[] { new EntityCoordinates(map.MapUid, 5, 0.5f), new EntityCoordinates(map.MapUid, -13, 0) })
            {
                var trap = new XenoDeployTrapsActionEvent
                {
                    Action = actions.GetActionsWithEvent<XenoDeployTrapsActionEvent>(sapper).Single(),
                    Target = target,
                    Performer = sapper,
                };
                var mine = new XenoAcidMineActionEvent
                {
                    Action = actions.GetActionsWithEvent<XenoAcidMineActionEvent>(sapper).Single(),
                    Target = target,
                    Performer = sapper,
                };
                em.EventBus.RaiseLocalEvent(sapper, trap);
                em.EventBus.RaiseLocalEvent(sapper, mine);
                Assert.That(trap.Handled, Is.False);
                Assert.That(mine.Handled, Is.False);
                Assert.That(plasma.Plasma, Is.EqualTo(before));
            }
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A map-relative click must match the rotated deck or remain at the cursor beyond its edge.</summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task SapperPlacementAndActivation(bool onDeck)
    {
        await using var pair = await PoolManager.GetServerClient();
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        var xform = em.System<SharedTransformSystem>();
        var actions = em.System<SharedRMCActionsSystem>();
        EntityUid sapper = default, victim = default;
        EntityCoordinates center = default;
        await pair.Server.WaitPost(() =>
        {
            var maps = em.System<SharedMapSystem>();
            for (var x = 0; x <= 5; x++)
            for (var y = -2; y <= 2; y++)
                maps.SetTile(map.Grid, new Vector2i(x, y), map.Tile.Tile);

            xform.SetWorldPosition(map.Grid, new Vector2(12.2f, -21.4f));
            xform.SetWorldRotation(map.Grid, Angle.FromDegrees(90));
            sapper = em.SpawnAttachedTo("RMCXenoBoilerSapper", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            center = onDeck
                ? new EntityCoordinates(map.Grid, 4.5f, 0.5f)
                : new EntityCoordinates(map.MapUid, 11.7f, -12.9f);
        });
        await pair.RunTicksSync(3);

        await pair.Server.WaitAssertion(() =>
        {
            var aim = onDeck ? xform.ToCoordinates(xform.ToMapCoordinates(center.Offset(new Vector2(0.35f, 0.25f)))) : center;
            var plasma = em.GetComponent<XenoPlasmaComponent>(sapper);
            var before = plasma.Plasma;
            var trap = new XenoDeployTrapsActionEvent
            {
                Action = actions.GetActionsWithEvent<XenoDeployTrapsActionEvent>(sapper).Single(),
                Target = aim,
                Performer = sapper,
            };
            em.EventBus.RaiseLocalEvent(sapper, trap);
            Assert.That(trap.Handled, Is.True);
            var traps = em.EntityQuery<XenoDeployedTrapsComponent, TransformComponent>()
                .Where(t => t.Item1.PlacedBy == sapper).Select(t => t.Item2.Coordinates).ToArray();
            Assert.That(traps, Has.Length.EqualTo(5));
            for (var i = -2; i <= 2; i++)
            {
                var expected = center.Position + (onDeck ? Vector2.UnitY : Vector2.UnitX) * i;
                Assert.That(traps.Any(t => t.EntityId == center.EntityId && Vector2.Distance(t.Position, expected) < 0.01f), Is.True, expected.ToString());
            }

            var mine = new XenoAcidMineActionEvent
            {
                Action = actions.GetActionsWithEvent<XenoAcidMineActionEvent>(sapper).Single(),
                Target = aim,
                Performer = sapper,
            };
            em.EventBus.RaiseLocalEvent(sapper, mine);
            Assert.That(mine.Handled, Is.True);
            var blasts = em.EntityQuery<XenoAcidBlastComponent, TransformComponent>()
                .Where(t => t.Item1.Attached == sapper).Select(t => t.Item2.Coordinates).ToArray();
            Assert.That(blasts, Has.Length.EqualTo(9));
            Assert.That(blasts.Any(t => t.EntityId == center.EntityId && Vector2.Distance(t.Position, center.Position) < 0.01f));
            Assert.That((before - plasma.Plasma).Float(), Is.EqualTo(100));
        });

        await pair.RunTicksSync(4);
        await pair.Server.WaitPost(() => victim = em.SpawnAttachedTo("MobHuman", center));
        await pair.RunTicksSync(5);
        await pair.Server.WaitAssertion(() => Assert.That(em.HasComponent<XenoCaughtInTrapComponent>(victim), Is.True));
        await pair.RunSeconds(1.5f);
        await pair.Server.WaitAssertion(() =>
            Assert.That(em.GetComponent<DamageableComponent>(victim).TotalDamage.Float(), Is.Positive));

        await pair.CleanReturnAsync();
    }
}
