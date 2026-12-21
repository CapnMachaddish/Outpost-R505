#nullable enable
using System.Linq;
using System.Numerics;
using Content.Shared._WG.RMCCore.Actions;
using Content.Shared._WG.Xenonids.Leap;
using Content.Shared._WG.Xenonids.Rest;
using Content.Shared._WG.Xenonids;
using Content.Shared._WG.Xenonids.Acid;
using Content.Shared._WG.Xenonids.Hive;
using Content.Shared._WG.Vehicles.Hardpoint;
using Content.Shared._WG.Vehicles.Base;
using Content.Shared.Movement.Components;
using Content.Shared.Mech.Components;
using Content.Shared.Verbs;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Numob;
using Robust.Shared.Localization;
using Content.Shared._WG.Xenonids.Projectile.Spit.Charge;
using Content.Shared.Damage;
using Content.Shared.Projectiles;
using Robust.Shared.Map;
using Content.Shared._WG.Xenonids.Projectile.Spit;
using Content.Shared._WG.Xenonids.Plasma;
using Content.Shared._WG.RMCCore.Armor;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Xenonids;

[TestFixture]
public sealed class XenoAcidCastesTest
{
    /// <summary>A tank's near face can intercept an otherwise valid shot. Point-blank and spent shots still fail.</summary>
    [Test]
    public async Task BarrageHitsNearFace()
    {
        await using var pair = await PoolManager.GetServerClient();
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        await pair.RunSeconds(1);
        await pair.Server.WaitAssertion(() =>
        {
            var origin = map.GridCoords;
            var shooter = em.SpawnAtPosition("RMCXenoDespoiler", origin);
            var tank = em.SpawnAtPosition("VehicleTank", origin.Offset(Vector2.UnitX * 4));
            var frame = em.GetComponent<HardpointIntegrityComponent>(tank);
            var pressure = em.GetComponent<WGDespoilerComponent>(shooter);
            void Hit(string id, float distance)
            {
                var shot = em.SpawnAtPosition(id, origin);
                em.GetComponent<ProjectileComponent>(shot).Shooter = shooter;
                em.System<SharedTransformSystem>().SetCoordinates(shot, origin.Offset(Vector2.UnitX * distance));
                var hit = new ProjectileHitEvent(new DamageSpecifier(), tank, shooter);
                em.EventBus.RaiseLocalEvent(shot, ref hit);
                em.DeleteEntity(shot);
            }

            Hit("WGBarrageSpit", 9);
            Assert.That(frame.Integrity, Is.EqualTo(frame.MaxIntegrity));
            Assert.That(pressure.Pressure, Is.Zero);
            Hit("WGBarrageSpit", 2);
            Assert.That(frame.MaxIntegrity - frame.Integrity, Is.EqualTo(24));
            var coat = em.GetComponent<WGMachineAcidComponent>(tank);
            Hit("WGCatalyzedBarrageSpit", 2);
            Assert.That(frame.MaxIntegrity - frame.Integrity, Is.EqualTo(72));
            Assert.That(pressure.Pressure, Is.EqualTo(1));
            Assert.That(em.GetComponent<WGMachineAcidComponent>(tank), Is.SameAs(coat));
            em.System<SharedTransformSystem>().SetCoordinates(tank, origin.Offset(Vector2.UnitX * 3));
            Hit("WGBarrageSpit", 1);
            Assert.That(frame.MaxIntegrity - frame.Integrity, Is.EqualTo(72));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Fire the actual volley at a broad face before the first corrosion tick.</summary>
    [TestCase(false, 96)]
    [TestCase(true, 336)]
    public async Task FireBarrageAtTank(bool catalyze, int expected)
    {
        await using var pair = await PoolManager.GetServerClient();
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid tank = default, shooter = default;
        await pair.Server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 16, 16, gravity: true);
            var destination = NumobTestKit.Tile(map, 10, 8);
            shooter = em.SpawnAttachedTo("RMCXenoDespoiler", NumobTestKit.Tile(map, 6, 8));
            tank = em.SpawnAttachedTo("VehicleTank", destination);
            var actions = em.System<SharedRMCActionsSystem>();
            if (catalyze)
            {
                var strike = new Content.Shared.Weapons.Melee.Events.MeleeHitEvent([tank], shooter, shooter,
                    new DamageSpecifier(), Vector2.UnitX);
                em.EventBus.RaiseLocalEvent(shooter, strike);
                var buff = new WGCatalyzeEvent
                {
                    Performer = shooter,
                    Action = actions.GetActionsWithEvent<WGCatalyzeEvent>(shooter).Single(),
                };
                em.EventBus.RaiseLocalEvent(shooter, buff);
                Assert.That(buff.Handled);
            }
            var volley = new WGAcidBarrageEvent
            {
                Performer = shooter,
                Target = destination,
                Action = actions.GetActionsWithEvent<WGAcidBarrageEvent>(shooter).Single(),
            };
            em.EventBus.RaiseLocalEvent(shooter, volley);
            Assert.That(volley.Handled);
        });
        await pair.RunSeconds(2);
        await pair.Server.WaitAssertion(() =>
        {
            var frame = em.GetComponent<HardpointIntegrityComponent>(tank);
            Assert.That(frame.MaxIntegrity - frame.Integrity, Is.EqualTo(expected));
            Assert.That(em.GetComponent<WGMachineAcidComponent>(tank).TicksLeft, Is.EqualTo(8));
            Assert.That(em.GetComponent<WGDespoilerComponent>(shooter).Pressure, Is.EqualTo(1));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Caustic Embrace locks the drive or halves piloted mech speed, then releases it before corrosion ends.</summary>
    [TestCase("VehicleTank")]
    [TestCase("MechDurand")]
    public async Task LandingSnare(string prototype)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid target = default;
        var speed = 0f;
        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 16, 16, gravity: true);
            target = em.SpawnAttachedTo(prototype, NumobTestKit.Tile(map, 8, 8));
            if (prototype == "MechDurand")
            {
                var pilot = em.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 7, 8));
                server.System<SharedVerbSystem>().GetLocalVerbs(target, pilot, typeof(AlternativeVerb))
                    .Single(v => v.Text == Loc.GetString("mech-verb-enter")).Act!();
            }
        });
        await pair.RunSeconds(5);
        void CheckDrive(bool snared)
        {
            if (em.TryGetComponent<RMCVehicleComponent>(target, out var vehicle))
            {
                var check = new VehicleCanRunEvent((target, vehicle));
                em.EventBus.RaiseLocalEvent(target, ref check);
                Assert.That(check.CanRun, Is.EqualTo(!snared));
            }
            else
                Assert.That(em.GetComponent<MovementSpeedModifierComponent>(target).CurrentSprintSpeed,
                    Is.EqualTo(snared ? speed / 2 : speed).Within(0.01));
        }
        await server.WaitAssertion(() =>
        {
            if (em.TryGetComponent<MechComponent>(target, out var mech))
            {
                Assert.That(mech.PilotSlot.ContainedEntity, Is.Not.Null);
                speed = em.GetComponent<MovementSpeedModifierComponent>(target).CurrentSprintSpeed;
                Assert.That(speed, Is.Positive);
            }
            CheckDrive(false);
            var xeno = em.SpawnAttachedTo("RMCXenoDespoiler", NumobTestKit.Tile(map, 9, 8));
            var landing = new XenoLeapStoppedEvent();
            em.EventBus.RaiseLocalEvent(xeno, ref landing);
            Assert.That(em.HasComponent<WGMachineAcidComponent>(target));
            Assert.That(em.HasComponent<UserAcidedComponent>(target), Is.False);
            CheckDrive(true);
        });
        await pair.RunSeconds(3);
        await server.WaitAssertion(() =>
        {
            CheckDrive(false);
            Assert.That(em.HasComponent<WGMachineAcidComponent>(target));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Acid payloads share one coating, while paratoxin and point-blank barrage do nothing to machines.</summary>
    [Test]
    public async Task AcidPayloadsRespectChassisAndBarrageRange()
    {
        await using var pair = await PoolManager.GetServerClient();
        var ent = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        await pair.Server.WaitAssertion(() =>
        {
            var shooter = ent.SpawnAtPosition("RMCXenoDespoiler", map.GridCoords);
            void Hit(string id, float range, bool coats)
            {
                var coords = map.GridCoords.Offset(new Vector2(range, 0));
                var target = ent.SpawnAtPosition("MechGygax", coords);
                var shot = ent.SpawnAtPosition(id, map.GridCoords);
                ent.System<SharedTransformSystem>().SetCoordinates(shot, coords);
                ent.GetComponent<ProjectileComponent>(shot).Shooter = shooter;
                var ev = new ProjectileHitEvent(new DamageSpecifier(), target, shooter);
                ent.EventBus.RaiseLocalEvent(shot, ref ev);
                Assert.That(ent.HasComponent<WGMachineAcidComponent>(target), Is.EqualTo(coats), id);
                Assert.That(ent.HasComponent<UserAcidedComponent>(target), Is.False);
                ent.DeleteEntity(shot);
                ent.DeleteEntity(target);
            }

            Hit("WGParatoxinSpit", 4, false);
            Hit("WGBarrageSpit", 1, false);
            // Advancing two tiles cannot retroactively invalidate a four-tile shot.
            ent.System<SharedTransformSystem>().SetCoordinates(shooter, map.GridCoords.Offset(Vector2.UnitX * 2));
            Hit("WGBarrageSpit", 4, true);
            Hit("WGBarrageSpit", 7.8f, true);
            Hit("WGBarrageSpit", 9, false);
            Hit("WGPiercingSpit", 4, true);
            Hit("WGAcidDroplet", 4, true);
            var secondary = ent.SpawnAtPosition("MechGygax", map.GridCoords.Offset(new Vector2(5, 0)));
            Hit("WGAcidBlob", 4, true);
            var stain = ent.GetComponent<Content.Shared._WG.Liquids.WGCoatingComponent>(secondary).Visible;
            Assert.That(stain.Impacts?.A.X, Is.LessThan(-0.1f));
            Assert.That(stain.Impacts?.A.Z, Is.EqualTo(0.25f));
            Assert.That(ent.GetComponent<WGDespoilerComponent>(shooter).Pressure, Is.EqualTo(1));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Charged spit during contact acid prevents a second payment and frame hit.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task TankRechecksCoatingAtCompletion(bool coatDuringAction)
    {
        await using var pair = await PoolManager.GetServerClient();
        var ent = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid tank = default, spitter = default;
        var start = 0f;
        await pair.Server.WaitAssertion(() =>
        {
            tank = ent.SpawnAtPosition("VehicleTank", map.GridCoords);
            start = ent.GetComponent<HardpointIntegrityComponent>(tank).Integrity;
            // The tank hull extends 1.2 tiles sideways. Overlap pushes the spitter and cancels the action.
            spitter = ent.SpawnAtPosition("CMXenoSpitter", map.GridCoords.Offset(Vector2.UnitX * 2));
            var plasma = ent.GetComponent<XenoPlasmaComponent>(spitter);
            ent.System<XenoPlasmaSystem>().SetPlasma((spitter, plasma), plasma.MaxPlasma);
            var action = ent.System<SharedRMCActionsSystem>().GetActionsWithEvent<XenoCorrosiveAcidEvent>(spitter).First();
            var acid = new XenoCorrosiveAcidEvent
            {
                Performer = spitter,
                Action = action,
                Target = tank,
                ApplyTimeMultiplier = 0.1f,
            };
            ent.EventBus.RaiseLocalEvent(spitter, acid);
            Assert.That(acid.Handled);
            if (coatDuringAction)
                ent.System<SharedXenoAcidSystem>().CoatSurface(tank);
        });

        // After the shortened action, before the first coating tick.
        await pair.Server.WaitRunTicks(pair.SecondsToTicks(0.75f));
        await pair.Server.WaitAssertion(() =>
        {
            var plasma = ent.GetComponent<XenoPlasmaComponent>(spitter);
            Assert.That(ent.System<XenoPlasmaSystem>().HasPlasma((spitter, plasma), plasma.MaxPlasma),
                Is.EqualTo(coatDuringAction));
            var loss = start - ent.GetComponent<HardpointIntegrityComponent>(tank).Integrity;
            Assert.That(loss, Is.EqualTo(coatDuringAction ? 0f : 40f));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Despoiler splash can coat nearby vehicles without applying biological acid.</summary>
    [Test]
    public async Task OozingWoundsCoatsNearbyTank()
    {
        await using var pair = await PoolManager.GetServerClient();
        var ent = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        await pair.Server.WaitAssertion(() =>
        {
            var despoiler = ent.SpawnAtPosition("RMCXenoDespoiler", map.GridCoords);
            var tank = ent.SpawnAtPosition("VehicleTank", map.GridCoords.Offset(Vector2.UnitX));
            var action = ent.System<SharedRMCActionsSystem>().GetActionsWithEvent<WGOozingWoundsEvent>(despoiler).Single();
            var ooze = new WGOozingWoundsEvent { Performer = despoiler, Action = action };
            ent.EventBus.RaiseLocalEvent(despoiler, ooze);
            Assert.That(ooze.Handled);
            Assert.That(ent.HasComponent<WGMachineAcidComponent>(tank));
            Assert.That(ent.HasComponent<UserAcidedComponent>(tank), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A plasma shortage during the wind-up must not trigger a landing splash.</summary>
    [Test]
    public async Task UnpaidLeapNeverStarts()
    {
        await using var pair = await PoolManager.GetServerClient();
        var ent = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid xeno = default;
        EntityUid victim = default;
        await pair.Server.WaitAssertion(() =>
        {
            xeno = ent.SpawnAtPosition("RMCXenoDespoiler", map.GridCoords);
            victim = ent.SpawnAtPosition("MobHuman", map.GridCoords.Offset(Vector2.UnitY));
            var action = ent.System<SharedRMCActionsSystem>().GetActionsWithEvent<XenoLeapActionEvent>(xeno).Single();
            var leap = new XenoLeapActionEvent
            {
                Performer = xeno,
                Action = action,
                Target = map.GridCoords.Offset(Vector2.UnitX * 4),
            };
            ent.EventBus.RaiseLocalEvent(xeno, leap);
            Assert.That(leap.Handled);
            var plasma = ent.GetComponent<XenoPlasmaComponent>(xeno);
            ent.System<XenoPlasmaSystem>().SetPlasma((xeno, plasma), 0);
        });

        await pair.RunSeconds(1);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(ent.HasComponent<XenoLeapingComponent>(xeno), Is.False);
            Assert.That(ent.HasComponent<UserAcidedComponent>(victim), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>One volley builds one pressure stack and splashes nearby enemies while sparing hive mates.</summary>
    [Test]
    public async Task BarrageRespectsHivePressureThrottleAndAcidCap()
    {
        await using var pair = await PoolManager.GetServerClient();
        var ent = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid victim = default, ally = default, bystander = default;
        await pair.RunSeconds(1);
        await pair.Server.WaitAssertion(() =>
        {
            var origin = map.GridCoords.Offset(Vector2.UnitX * 4);
            var shooter = ent.SpawnAtPosition("RMCXenoDespoiler", origin);
            victim = ent.SpawnAtPosition("MobHuman", map.GridCoords);
            ally = ent.SpawnAtPosition("CMXenoRunner", map.GridCoords);
            bystander = ent.SpawnAtPosition("MobHuman", map.GridCoords);
            var hives = ent.System<SharedXenoHiveSystem>();
            var hive = ent.Spawn("CMXenoHive", MapCoordinates.Nullspace);
            hives.SetHive(shooter, hive);
            hives.SetHive(ally, hive);
            for (var i = 0; i < 7; i++)
            {
                var shot = ent.SpawnAtPosition("WGBarrageSpit", origin);
                hives.SetSameHive(shooter, shot);
                ent.GetComponent<ProjectileComponent>(shot).Shooter = shooter;
                ent.System<SharedTransformSystem>().SetCoordinates(shot, map.GridCoords);
                var hit = new ProjectileHitEvent(new DamageSpecifier(), victim, shooter);
                ent.EventBus.RaiseLocalEvent(shot, ref hit);
                ent.DeleteEntity(shot);
            }
            Assert.That(ent.GetComponent<WGDespoilerComponent>(shooter).Pressure, Is.EqualTo(1));
        });
        await pair.Server.WaitRunTicks(5);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(ent.GetComponent<DamageableComponent>(ally).TotalDamage.Float(), Is.Zero);
            Assert.That(ent.GetComponent<DamageableComponent>(bystander).TotalDamage.Float(), Is.Positive);
            var acid = ent.GetComponent<UserAcidedComponent>(victim);
            Assert.That(acid.Combo, Is.False);
            Assert.That(acid.ExpiresAt - acid.AppliedAt, Is.EqualTo(TimeSpan.FromSeconds(24)));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AcidReserveCostsArmorAndDespoilerIsTierThree()
    {
        await using var pair = await PoolManager.GetServerClient();
        var ent = pair.Server.ResolveDependency<IEntityManager>();
        var map = await pair.CreateTestMap();
        await pair.Server.WaitAssertion(() =>
        {
            var despoiler = ent.SpawnAttachedTo("WGXenoDespoilerWild", map.GridCoords);
            Assert.That(ent.GetComponent<XenoComponent>(despoiler).Tier, Is.EqualTo(3));
            var uid = ent.SpawnAttachedTo("RMCXenoSpitterDissolver", map.GridCoords);
            var plasma = ent.GetComponent<XenoPlasmaComponent>(uid);
            ent.System<XenoPlasmaSystem>().SetPlasma((uid, plasma), plasma.MaxPlasma);
            var action = ent.System<SharedRMCActionsSystem>().GetActionsWithEvent<WGStoreAcidEvent>(uid).Single();
            ent.EnsureComponent<XenoRestingComponent>(uid);
            var resting = new WGStoreAcidEvent { Performer = uid, Action = action };
            ent.EventBus.RaiseLocalEvent(uid, resting);
            Assert.That(resting.Handled, Is.False);
            ent.RemoveComponent<XenoRestingComponent>(uid);
            var before = new CMGetArmorEvent(SlotFlags.NONE);
            ent.EventBus.RaiseLocalEvent(uid, ref before);
            for (var i = 0; i < 6; i++)
            {
                var store = new WGStoreAcidEvent { Performer = uid, Action = action };
                ent.EventBus.RaiseLocalEvent(uid, store);
                Assert.That(store.Handled, Is.EqualTo(i < 5));
            }
            var after = new CMGetArmorEvent(SlotFlags.NONE);
            ent.EventBus.RaiseLocalEvent(uid, ref after);
            Assert.That(before.XenoArmor - after.XenoArmor, Is.EqualTo(10));
        });

        await pair.CleanReturnAsync();
    }
}
