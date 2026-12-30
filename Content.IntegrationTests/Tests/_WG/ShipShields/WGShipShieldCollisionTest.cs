using Content.Server._WG.ShipShields;
using Robust.Shared.Timing;
using System.Numerics;
using Content.Server._Crescent.ShipShields;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared.CCVar;
using Content.Shared._Crescent.ShipShields;
using Content.Shared._WG.ShipShields;
using Content.Shared.Physics;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._WG.ShipShields;

/// <summary>Checks hull collision energy spends shield capacity without adding a physical barrier.</summary>
[TestFixture]
public sealed class WGShipShieldCollisionTest
{
    [TestCase(0f)]
    [TestCase(0.5f)]
    [TestCase(1f)]
    public async Task CollisionConsumesCapacityRegardlessOfLegacyResistance(float resistance)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var map = await pair.CreateTestMap();
        await pair.Server.WaitAssertion(() =>
        {
            var entities = pair.Server.EntMan;
            var system = entities.System<ShipShieldsSystem>();
            var emitterUid = entities.SpawnAttachedTo("ShieldGeneratorSmall", map.GridCoords);
            var emitter = entities.GetComponent<ShipShieldEmitterComponent>(emitterUid);
            entities.GetComponent<ApcPowerReceiverComponent>(emitterUid).Powered = true;
            emitter.CollisionResistanceMultiplier = resistance;
            system.Update(1.5f);
            Assert.That(emitter.Shield, Is.Not.Null);
            var shield = emitter.Shield!.Value;
            var transform = entities.System<SharedTransformSystem>();
            var point = transform.GetWorldPosition(map.Grid.Owner);
            var before = system.GetWolfgateShipHeat(map.Grid.Owner).Heat;
            var body = entities.GetComponent<PhysicsComponent>(map.Grid.Owner);
            entities.System<SharedPhysicsSystem>().SetLinearVelocity(map.Grid.Owner, new Vector2(5f, -2f));
            var velocity = body.LinearVelocity;
            Assert.That(system.AbsorbWolfgateCollision(map.Grid.Owner, point, 100f, 1f), Is.Zero);
            Assert.That(system.GetWolfgateShipHeat(map.Grid.Owner).Heat - before, Is.EqualTo(100f).Within(0.01f));
            Assert.That(body.LinearVelocity, Is.EqualTo(velocity), "Damage absorption must leave physical collision movement unchanged.");
            Assert.That(entities.GetComponent<WGShipShieldVisualsComponent>(shield).Health, Is.LessThan(1f));
            Assert.That(entities.GetComponent<WGShipShieldImpactAudioComponent>(map.Grid.Owner).NextImpactSound,
                Is.GreaterThan(pair.Server.ResolveDependency<IGameTiming>().CurTime), "An absorbed hull collision must use the impact feedback path.");
            foreach (var fixture in entities.GetComponent<FixturesComponent>(shield).Fixtures.Values)
            {
                Assert.That(fixture.CollisionLayer & (int) CollisionGroup.MapGrid, Is.Zero);
                Assert.That(fixture.CollisionMask & (int) CollisionGroup.MapGrid, Is.Zero,
                    "The visual field must not physically stop approaching grids.");
            }
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Only the speed along the impact normal counts, and each hull pays for its own share.</summary>
    [TestCase(7f, 0f, 0f, 0f)]
    [TestCase(8f, 0f, 0f, 0.5f)]
    [TestCase(0f, 40f, -8f, 0f)]
    [TestCase(4f, 0f, -4f, 0.5f)]
    [TestCase(14f, 0f, 6f, 0.5f)]
    public async Task RammerTakesHalfTheImpact(float speed, float sideways, float otherSpeed, float spill)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var map = await pair.CreateTestMap();
        await pair.Server.WaitAssertion(() =>
        {
            var entities = pair.Server.EntMan;
            var grid = map.Grid.Owner;
            var shields = entities.System<ShipShieldsSystem>();
            var uid = entities.SpawnAttachedTo("ShieldGeneratorSmall", map.GridCoords);
            entities.GetComponent<ApcPowerReceiverComponent>(uid).Powered = true;
            shields.Update(1.5f);
            var point = entities.System<SharedTransformSystem>().GetWorldPosition(grid);
            var config = pair.Server.CfgMan;
            var scale = config.GetCVar(CCVars.ImpactDamageMultiplier) * (1f + config.GetCVar(CCVars.ImpactStructuralDamage));
            const float energy = 1000000f;
            var left = entities.System<ShuttleSystem>().AbsorbWolfgateHullCollision(grid, point, energy,
                new Vector2(speed, sideways), new Vector2(otherSpeed, 0f), Vector2.UnitX, speed - otherSpeed);
            Assert.That(left, Is.EqualTo(energy * spill));
            Assert.That(shields.GetWolfgateShipHardHeat(grid), Is.EqualTo((energy - left) * scale).Within(0.01f));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Concentrating a field helps against directed attacks but gives no extra collision capacity.</summary>
    [TestCase("ShieldGeneratorSmall", false, 100f)]
    [TestCase("ShieldGeneratorSmall", true, 50f)]
    [TestCase("WGShieldGeneratorDeflector", false, 25f)]
    [TestCase("WGShieldGeneratorDeflector", true, 25f)]
    public async Task FocusedHullAbsorption(string prototype, bool ramming, float absorbed)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var map = await pair.CreateTestMap();
        await pair.Server.WaitAssertion(() =>
        {
            var entities = pair.Server.EntMan;
            var grid = map.Grid.Owner;
            var shields = entities.System<ShipShieldsSystem>();
            var uid = entities.SpawnAttachedTo(prototype, map.GridCoords);
            entities.GetComponent<ApcPowerReceiverComponent>(uid).Powered = true;
            shields.Update(1.5f);
            var arc = WGShipShieldShuntMath.MinimumArc;
            Assert.That(shields.SetWolfgateShieldShunt(grid, 0f, 1f, arc), Is.True);
            var center = entities.GetComponent<WGShipShieldShuntComponent>(grid).Center;
            var point = Vector2.Transform(center + Vector2.UnitX, entities.System<SharedTransformSystem>().GetWorldMatrix(grid));
            Assert.That(shields.AbsorbWolfgateCollision(grid, point, 100f, 1f, ramming), Is.EqualTo(100f - absorbed));
            Assert.That(shields.GetWolfgateShipHardHeat(grid), Is.EqualTo(absorbed).Within(0.01f));

            Assert.That(shields.AbsorbWolfgateFieldHit(grid, point, 100f, 1f), Is.Zero);
            var expected = absorbed + 100f / WGShipShieldShuntMath.PeakStrength(1f, arc);
            Assert.That(shields.GetWolfgateShipHardHeat(grid), Is.EqualTo(expected).Within(0.01f));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CapacityExhaustionSpillsEnergyAndImmediatelyCollapses()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var map = await pair.CreateTestMap();
        await pair.Server.WaitAssertion(() =>
        {
            var entities = pair.Server.EntMan;
            var system = entities.System<ShipShieldsSystem>();
            var emitterUid = entities.SpawnAttachedTo("ShieldGeneratorSmall", map.GridCoords);
            var emitter = entities.GetComponent<ShipShieldEmitterComponent>(emitterUid);
            entities.GetComponent<ApcPowerReceiverComponent>(emitterUid).Powered = true;
            emitter.CollisionResistanceMultiplier = 0f;
            system.Update(1.5f);
            Assert.That(emitter.Shield, Is.Not.Null);
            var capacity = WGShipShieldEffects.EffectiveCapacity(emitter.DamageLimit, emitter.MaxDraw, emitter.PowerModifier, emitter.DamageExp);
            emitter.Damage = capacity - 20f;
            var point = entities.System<SharedTransformSystem>().GetWorldPosition(map.Grid.Owner);
            // The generator's last 20 points are the ship's last 20 over its share, at 2 damage per unit of energy.
            Assert.That(system.AbsorbWolfgateCollision(map.Grid.Owner, point, 100f, 2f),
                Is.EqualTo(100f - 10f / system.WolfgateGeneratorShare(emitterUid, emitter)).Within(0.01f));
            Assert.That(emitter.Damage, Is.EqualTo(capacity).Within(0.001f));
            Assert.That(emitter.Recharging, Is.True);
            Assert.That(emitter.OverloadAccumulator, Is.EqualTo(system.WolfgateOverloadWait(emitterUid, emitter)).Within(0.001f),
                "A ship generator emptied by a ram waits out its overload.");
            Assert.That(emitter.Shield, Is.Null);
            Assert.That(system.AbsorbWolfgateCollision(map.Grid.Owner, point, 100f, 2f), Is.EqualTo(100f));
            Assert.That(emitter.Damage, Is.EqualTo(capacity).Within(0.001f));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RotatedShuntOnlyAbsorbsProtectedSideAndOfflineFieldsDoNothing()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var map = await pair.CreateTestMap();
        await pair.Server.WaitAssertion(() =>
        {
            var entities = pair.Server.EntMan;
            var system = entities.System<ShipShieldsSystem>();
            var transform = entities.System<SharedTransformSystem>();
            transform.SetWorldRotation(map.Grid.Owner, Angle.FromDegrees(73));
            transform.SetWorldPosition(map.Grid.Owner, new Vector2(20f, -15f));
            var emitterUid = entities.SpawnAttachedTo("ShieldGeneratorSmall", map.GridCoords);
            var emitter = entities.GetComponent<ShipShieldEmitterComponent>(emitterUid);
            entities.GetComponent<ApcPowerReceiverComponent>(emitterUid).Powered = true;
            emitter.CollisionResistanceMultiplier = 0f;
            system.Update(1.5f);
            Assert.That(emitter.Shield, Is.Not.Null);
            var shield = emitter.Shield!.Value;
            Assert.That(system.SetWolfgateShieldShunt(map.Grid.Owner, 0f, 1f, MathF.PI / 2f), Is.True);
            var allocation = entities.GetComponent<WGShipShieldShuntComponent>(map.Grid.Owner);
            var protectedPoint = Vector2.Transform(allocation.Center + new Vector2(2f, 0f), transform.GetWorldMatrix(map.Grid.Owner));
            var openPoint = Vector2.Transform(allocation.Center - new Vector2(2f, 0f), transform.GetWorldMatrix(map.Grid.Owner));
            var before = emitter.Damage;
            Assert.That(system.AbsorbWolfgateCollision(map.Grid.Owner, openPoint, 100f, 1f), Is.EqualTo(100f));
            Assert.That(emitter.Damage, Is.EqualTo(before));
            Assert.That(system.AbsorbWolfgateCollision(map.Grid.Owner, protectedPoint, 100f, 1f), Is.Zero);
            Assert.That(emitter.Damage, Is.GreaterThan(before));
            Assert.That(system.SetWolfgateShieldShunt(map.Grid.Owner, 0f, 0.5f, MathF.PI / 2f), Is.True);
            var heat = system.GetWolfgateShipHardHeat(map.Grid.Owner);
            Assert.That(system.AbsorbWolfgateCollision(map.Grid.Owner, openPoint, 100f, 1f), Is.Zero);
            Assert.That(system.GetWolfgateShipHardHeat(map.Grid.Owner) - heat, Is.EqualTo(200f).Within(0.01f));
            var after = emitter.Damage;
            var physics = entities.System<SharedPhysicsSystem>();
            physics.SetCanCollide(shield, false);
            Assert.That(system.AbsorbWolfgateCollision(map.Grid.Owner, protectedPoint, 100f, 1f), Is.EqualTo(100f));
            physics.SetCanCollide(shield, true);
            emitter.OverloadAccumulator = 1f;
            Assert.That(system.AbsorbWolfgateCollision(map.Grid.Owner, protectedPoint, 100f, 1f), Is.EqualTo(100f));
            emitter.OverloadAccumulator = 0f;
            entities.QueueDeleteEntity(shield);
            Assert.That(system.AbsorbWolfgateCollision(map.Grid.Owner, protectedPoint, 100f, 1f), Is.EqualTo(100f));
            Assert.That(emitter.Damage, Is.EqualTo(after));
        });
        await pair.CleanReturnAsync();
    }
}
