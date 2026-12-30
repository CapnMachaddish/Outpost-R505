#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Numob;
using Content.Shared._WG.Liquids;
using Content.Shared._WG.RMCCore.Actions;
using Content.Shared._WG.Vehicles.Hardpoint;
using Content.Shared._WG.Xenonids.AcidMine;
using Content.Shared._WG.Xenonids.Plasma;
using Content.Shared._WG.Xenonids.Spray;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared._WG.Xenonids.Acid;
using Content.Shared.Damage;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Mech.Components;
using Content.Shared.Mech.EntitySystems;
using Content.Shared.Projectiles;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Xenonids;

/// <summary>Charged spit and contact acid damage a chassis without dissolving it or stacking.</summary>
[TestFixture]
public sealed class XenoMachineAcidTest
{
    /// <summary>Ordinary and charged spit share one coating, even on industrial and heavy armour.</summary>
    [TestCase("MechGygax")]
    [TestCase("MechClarke")]
    [TestCase("MechDurand")]
    [TestCase("VehicleTank")]
    public async Task ChargedSpitExpires(string prototype)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid target = default;
        float start = 0;

        float Integrity() => entities.TryGetComponent<MechComponent>(target, out var mech)
            ? mech.Integrity.Float()
            : entities.GetComponent<HardpointIntegrityComponent>(target).Integrity;

        void Hit(string id)
        {
            var shot = entities.SpawnAttachedTo(id, map.GridCoords);
            var ev = new ProjectileHitEvent(new DamageSpecifier(), target);
            entities.EventBus.RaiseLocalEvent(shot, ref ev);
            entities.DeleteEntity(shot);
        }

        await server.WaitAssertion(() =>
        {
            target = entities.SpawnAttachedTo(prototype, map.GridCoords);
            start = Integrity();
            Hit("XenoSpitProjectile");
            Assert.That(entities.HasComponent<WGMachineAcidComponent>(target));
            Assert.That(entities.GetComponent<WGCoatingComponent>(target).Visible.Impacts!.A.Z, Is.EqualTo(0.25f));
            Hit("XenoChargedSpitProjectile");
            Assert.That(entities.HasComponent<WGMachineAcidComponent>(target));
        });

        await pair.RunSeconds(4);
        await server.WaitAssertion(() =>
        {
            Assert.That(Integrity(), Is.LessThan(start));
            Hit("XenoChargedSpitProjectile");
        });

        await pair.RunSeconds(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<WGMachineAcidComponent>(target), Is.False);
            Assert.That(entities.HasComponent<WGCoatingComponent>(target), Is.False);
            Assert.That(start - Integrity(), Is.EqualTo(prototype == "VehicleTank" ? 256f : 192f).Within(0.1f));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Tread resistance reduces running gear wear without protecting the frame.</summary>
    [TestCase("VehicleTankTreads", 80f)]
    [TestCase("VehicleTankReinforcedTreads", 40f)]
    public async Task TreadCorrosion(string prototype, float loss)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid tank = default, tread = default;
        await server.WaitAssertion(() =>
        {
            tank = em.SpawnAttachedTo("VehicleTank", map.GridCoords);
            var slots = server.System<ItemSlotsSystem>();
            em.DeleteEntity(slots.GetItemOrNull(tank, "wheel-1")!.Value);
            tread = em.SpawnAttachedTo(prototype, map.GridCoords);
            Assert.That(slots.TryInsert(tank, "wheel-1", tread, null));
            server.System<SharedXenoAcidSystem>().CoatSurface(tank);
        });
        await pair.RunSeconds(9);
        await server.WaitAssertion(() =>
        {
            var part = em.GetComponent<HardpointIntegrityComponent>(tread);
            Assert.That(part.MaxIntegrity - part.Integrity, Is.EqualTo(loss));
            Assert.That(em.GetComponent<HardpointIntegrityComponent>(tank).Integrity, Is.EqualTo(744f));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Repeat shots deepen one local patch. Another side starts fresh on the same damage clock.</summary>
    [Test]
    public async Task TankSpitFollowsHull()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var pos = map.GridCoords;
        EntityUid tank = default;
        WGStain stain = default;
        WGStain Hit(Vector2 offset, string id = "XenoChargedSpitProjectile")
        {
            var shot = em.SpawnAttachedTo(id, pos.Offset(offset));
            var hit = new ProjectileHitEvent(new DamageSpecifier(), tank);
            em.EventBus.RaiseLocalEvent(shot, ref hit);
            em.DeleteEntity(shot);
            return em.GetComponent<WGCoatingComponent>(tank).Visible;
        }

        await server.WaitAssertion(() =>
        {
            tank = em.SpawnAttachedTo("VehicleTank", pos);
            var viewer = em.SpawnAttachedTo("MobHuman", pos.Offset(new Vector2(3, 0)));
            server.PlayerMan.SetAttachedEntity(pair.Player!, viewer);
            var first = Hit(Vector2.UnitX);
            Assert.That(first.Finish, Is.EqualTo(WGFinish.Acid));
            Assert.That(first.Impacts!.A.X, Is.GreaterThan(0.7f));
            Assert.That(first.Impacts.A.Z, Is.EqualTo(0.25f));
            var acid = em.GetComponent<WGMachineAcidComponent>(tank);
            var next = acid.NextTick;

            server.System<SharedTransformSystem>().SetLocalRotation(tank, Angle.FromDegrees(90));
            var second = Hit(Vector2.UnitY);
            Assert.That(second.Seed, Is.EqualTo(first.Seed));
            Assert.That(second.Impacts!.A.Z, Is.EqualTo(0.5f));
            Assert.That(second.Impacts.B, Is.EqualTo(Vector3.Zero));
            for (var i = 0; i < 5; i++)
                Hit(Vector2.UnitY);
            stain = Hit(-Vector2.UnitY, "WGCorrosiveSpit");
            Assert.That(stain.Impacts!.A.Z, Is.EqualTo(1f));
            Assert.That(stain.Impacts.B.X, Is.LessThan(-0.7f));
            Assert.That(stain.Impacts.B.Z, Is.EqualTo(0.25f));
            Assert.That(stain.Impacts.C, Is.EqualTo(Vector3.Zero));
            Assert.That(em.GetComponent<WGMachineAcidComponent>(tank), Is.SameAs(acid));
            Assert.That(acid.NextTick, Is.EqualTo(next));
        });

        await pair.RunTicksSync(pair.SecondsToTicks(1));
        var client = pair.Client;
        await client.WaitAssertion(() =>
        {
            var hull = client.EntMan.GetEntity(em.GetNetEntity(tank));
            Assert.That(client.EntMan.GetComponent<WGCoatingComponent>(hull).Visible, Is.EqualTo(stain));
            client.System<Content.Client._WG.Liquids.WGCoatingVisualsSystem>().FrameUpdate(0f);
            Assert.That(client.System<Robust.Client.GameObjects.SpriteSystem>().HasPostShader(hull, "WGCoating"));
        });
        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, null));
        await pair.CleanReturnAsync();
    }

    /// <summary>An acid runner's claws coat a mech someone is driving, and the coating eats the chassis.</summary>
    [Test]
    public async Task AciderClawsCoatAPilotedMech()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid mech = default;
        var start = 0f;
        await server.WaitAssertion(() =>
        {
            mech = em.SpawnAttachedTo("MechGygax", map.GridCoords);
            var pilot = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            Assert.That(server.System<SharedMechSystem>().TryInsert(mech, pilot), "The pilot could not get in.");
            start = em.GetComponent<MechComponent>(mech).Integrity.Float();

            var runner = em.SpawnAttachedTo("RMCXenoRunnerAcider", map.GridCoords.Offset(Vector2.UnitX));
            var slash = new MeleeHitEvent([mech], runner, runner, new DamageSpecifier(), Vector2.UnitX);
            em.EventBus.RaiseLocalEvent(runner, slash);
            Assert.That(em.HasComponent<WGMachineAcidComponent>(mech), "The claws left no acid on the mech.");
        });

        float Integrity() => em.GetComponent<MechComponent>(mech).Integrity.Float();
        for (var tick = 0; tick < 300 && Integrity() >= start; tick++)
            await pair.RunTicksSync(1);
        Assert.That(Integrity(), Is.LessThan(start), "The acid never damaged the mech.");
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ContactAcidCanBeCleaned()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid mech = default;
        await server.WaitAssertion(() =>
        {
            mech = entities.SpawnAttachedTo("MechGygax", map.GridCoords);
            var user = entities.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(Vector2.UnitX));
            server.System<SharedXenoAcidSystem>().ApplyAcid("XenoAcidNormal", XenoAcidStrength.Normal,
                mech, 8, 1, TimeSpan.FromSeconds(1));
            Assert.That(entities.HasComponent<TimedCorrodingComponent>(mech), Is.False);
            Assert.That(entities.HasComponent<Content.Shared._WG.Liquids.WGCoatingComponent>(mech));
            var verbs = server.System<SharedVerbSystem>().GetLocalVerbs(mech, user, typeof(Verb));
            var text = server.ResolveDependency<ILocalizationManager>().GetString("wg-xeno-machine-acid-clean");
            verbs.Single(verb => verb.Text == text).Act!.Invoke();
            Assert.That(entities.HasComponent<WGMachineAcidComponent>(mech));
        });

        await pair.RunSeconds(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.Deleted(mech), Is.False);
            Assert.That(entities.HasComponent<WGMachineAcidComponent>(mech), Is.False);
            Assert.That(entities.HasComponent<Content.Shared._WG.Liquids.WGCoatingComponent>(mech), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Acid projectiles share the removable film. A wall melt supersedes it and resists reapplication.</summary>
    [Test]
    public async Task CorrosiveShotsHitWalls()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid wall = default;
        void Hit(string id)
        {
            var shot = em.SpawnAttachedTo(id, map.GridCoords);
            var ev = new ProjectileHitEvent(new DamageSpecifier(), wall);
            em.EventBus.RaiseLocalEvent(shot, ref ev);
            em.DeleteEntity(shot);
        }

        await server.WaitAssertion(() =>
        {
            wall = em.SpawnAttachedTo("WallPlastitaniumIndestructible", map.GridCoords);
            Hit("XenoChargedSpitProjectile");
            Assert.That(em.HasComponent<WGMachineAcidComponent>(wall), Is.False);
            em.DeleteEntity(wall);
            wall = em.SpawnAttachedTo("WallSolid", map.GridCoords);
            Hit("XenoQueenNeuroSpitProjectile");
            Assert.That(em.HasComponent<WGMachineAcidComponent>(wall), Is.False);
            foreach (var id in new[] { "XenoChargedSpitProjectile", "XenoAcidShotgunProjectile",
                         "XenoBombardAcidProjectile", "XenoAcidBallSpitProjectile",
                         "XenoSpitProjectilePraetorian", "XenoSpitProjectilePraetorianWarden", "WGCorrosiveSpit" })
            {
                Hit(id);
                Assert.That(em.HasComponent<WGMachineAcidComponent>(wall), Is.True, id);
                Assert.That(em.GetComponent<WGCoatingComponent>(wall).Visible.Finish, Is.EqualTo(WGFinish.Acid));
                em.RemoveComponent<WGMachineAcidComponent>(wall);
            }

            var runner = em.SpawnAttachedTo("RMCXenoRunnerAcider", map.GridCoords.Offset(Vector2.UnitX));
            var slash = new MeleeHitEvent([wall], runner, runner, new DamageSpecifier(), Vector2.UnitX);
            em.EventBus.RaiseLocalEvent(runner, slash);
            Assert.That(em.HasComponent<WGMachineAcidComponent>(wall));
        });

        await pair.RunSeconds(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<DamageableComponent>(wall).TotalDamage.Float(), Is.EqualTo(26f));
            server.System<SharedXenoAcidSystem>().ApplyAcid("XenoAcidNormal", XenoAcidStrength.Normal,
                wall, 1, 0, TimeSpan.FromSeconds(30));
            Hit("XenoChargedSpitProjectile");
            Assert.That(em.HasComponent<TimedCorrodingComponent>(wall));
            Assert.That(em.HasComponent<WGMachineAcidComponent>(wall), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A line coats its first obstacle even at point blank and does not pass through to the next tile.</summary>
    [TestCase("WallSolid", 1)]
    [TestCase("WallReinforced", 3)]
    [TestCase("MechGygax", 2)]
    [TestCase("VehicleTank", 3)]
    public async Task AcidLineHitsSurface(string prototype, int distance)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid target = default, behind = default;
        await server.WaitPost(() =>
        {
            for (var i = 1; i <= 6; i++)
                server.System<SharedMapSystem>().SetTile(map.Grid, new Vector2i(i, 0), map.Tile.Tile);
            var origin = new EntityCoordinates(map.Grid, 0.5f, 0.5f);
            var shooter = em.SpawnAttachedTo("CMXenoSpitter", origin);
            target = em.SpawnAttachedTo(prototype, origin.Offset(Vector2.UnitX * distance));
            behind = em.SpawnAttachedTo("WallSolid", origin.Offset(Vector2.UnitX * 6));
            server.System<XenoSprayAcidSystem>().CreateLine(shooter, origin, origin.Offset(Vector2.UnitX * 6),
                TimeSpan.FromSeconds(0.1), 6, "XenoAcidSprayWeak");
        });

        await pair.RunSeconds(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<WGMachineAcidComponent>(target));
            if (prototype is "WallSolid" or "WallReinforced")
            {
                Assert.That(em.HasComponent<WGMachineAcidComponent>(behind), Is.False);
                var damage = em.GetComponent<DamageableComponent>(target).TotalDamage.Float();
                Assert.That(damage, Is.EqualTo(prototype == "WallSolid" ? 26f : 16f));
            }
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Only acid gas reaches an adjacent wall. Splatter requires direct contact.</summary>
    [TestCase("RMCSmokeAcid", "MechGygax", true, true)]
    [TestCase("RMCSmokeAcidShroud", "VehicleTank", true, true)]
    [TestCase("XenoAcidSprayTrap", "VehicleTank", true, false)]
    [TestCase("RMCSmokeNeurotoxin", "MechGygax", false, false)]
    public async Task AcidContact(string effect, string chassis, bool coatHull, bool coatWall)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid hull = default, wall = default;
        await server.WaitPost(() =>
        {
            server.System<SharedMapSystem>().SetTile(map.Grid, new Vector2i(1, 0), map.Tile.Tile);
            var origin = new EntityCoordinates(map.Grid, 0.5f, 0.5f);
            hull = em.SpawnAttachedTo(chassis, origin.Offset(-Vector2.UnitX * 0.75f));
            wall = em.SpawnAttachedTo("WallSolid", origin.Offset(Vector2.UnitX));
            em.SpawnAttachedTo(effect, origin);
        });
        await pair.RunSeconds(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<WGMachineAcidComponent>(wall), Is.EqualTo(coatWall), "wall");
            Assert.That(em.HasComponent<WGMachineAcidComponent>(hull), Is.EqualTo(coatHull), chassis);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Overlapping bombardment gas deals one extra pulse. Leaving stops only the gas damage.</summary>
    [TestCase("VehicleTank", 48, 32)]
    [TestCase("MechDurand", 36, 24)]
    public async Task BombardExposure(string prototype, int inside, int outside)
    {
        await using var pair = await PoolManager.GetServerClient();
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid target = default;
        float Integrity() => em.TryGetComponent<MechComponent>(target, out var mech)
            ? mech.Integrity.Float()
            : em.GetComponent<HardpointIntegrityComponent>(target).Integrity;
        var start = 0f;
        await pair.Server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 22, 22, gravity: true);
            var origin = NumobTestKit.Tile(map, 5, 5);
            target = em.SpawnAttachedTo(prototype, origin);
            start = Integrity();
            em.SpawnAttachedTo("RMCSmokeAcid", origin);
            em.SpawnAttachedTo("RMCSmokeAcid", origin);
        });
        await pair.RunSeconds(2);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(start - Integrity(), Is.EqualTo(inside));
            em.System<SharedTransformSystem>().SetCoordinates(target, NumobTestKit.Tile(map, 17, 5));
        });
        await pair.RunSeconds(8);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<WGBombardExposureComponent>(target), Is.False);
            Assert.That(em.HasComponent<WGMachineAcidComponent>(target), Is.False);
            Assert.That(start - Integrity(), Is.EqualTo(inside + 7 * outside));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A mine's overlapping blast tiles share one structure hit per hull.</summary>
    [Test]
    public async Task MineHitsHull()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid tank = default;
        float start = 0;
        await server.WaitAssertion(() =>
        {
            var sapper = em.SpawnAttachedTo("RMCXenoBoilerSapper", map.GridCoords);
            var dest = map.GridCoords.Offset(Vector2.UnitX * 4);
            tank = em.SpawnAttachedTo("VehicleTank", dest);
            start = em.GetComponent<HardpointIntegrityComponent>(tank).Integrity;
            var plasma = em.GetComponent<XenoPlasmaComponent>(sapper);
            server.System<XenoPlasmaSystem>().SetPlasma((sapper, plasma), plasma.MaxPlasma);
            var mine = new XenoAcidMineActionEvent
            {
                Performer = sapper,
                Action = server.System<SharedRMCActionsSystem>().GetActionsWithEvent<XenoAcidMineActionEvent>(sapper).Single(),
                Target = dest,
            };
            em.EventBus.RaiseLocalEvent(sapper, mine);
            Assert.That(mine.Handled);
        });
        await pair.RunSeconds(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<WGMachineAcidComponent>(tank));
            Assert.That(start - em.GetComponent<HardpointIntegrityComponent>(tank).Integrity, Is.InRange(0.01f, 52f));
            Assert.That(em.HasComponent<WGAcidSnareComponent>(tank));
        });
        await pair.RunSeconds(3);
        await server.WaitAssertion(() => Assert.That(em.HasComponent<WGAcidSnareComponent>(tank), Is.False));
        await pair.CleanReturnAsync();
    }
}
