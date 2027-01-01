#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Numob;
using Content.IntegrationTests.Tests._WG.Remade;
using Content.Server._WG.Numob;
using Content.Server._WG.Remade.Abilities;
using Content.Server._WG.Vehicles.Npc;
using Content.Shared._WG.Vehicles.Core;
using Content.Shared._WG.Vehicles.Grid.Components;
using Content.Shared._WG.Vehicles.Hardpoint;
using Content.Shared._WG.Xenonids.Acid;
using Content.Shared.CCVar;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Damage;
using Content.Shared.Mech.Components;
using Content.Shared.Projectiles;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._WG.Vehicles;

/// <summary>Large occupied hulls must be reachable and vulnerable to creature attacks.</summary>
[TestFixture]
public sealed class CreatureHullTest
{
    /// <summary>Exercise the actual planner, steering, swing and hardpoint systems from both axes.</summary>
    [TestCase("WGRemadeSlasher", 4, 0)]
    [TestCase("WGHeartLeukocyte", 0, 4)]
    [TestCase("MobLetoferolHorror", 0, 4)]
    public async Task AttackTank(string attacker, int dx, int dy)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid tank = default;
        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(CCVars.NPCPauseWhenNoPlayersInRange, false);
            NumobTestKit.Floor(pair, map, 22, 22, gravity: true);
            tank = em.SpawnAttachedTo("VehicleTank", NumobTestKit.Tile(map, 10, 10));
            var vehicles = server.System<VehicleInteriorSystem>();
            Assert.That(vehicles.TryGetInteriorEntryCoordinates(tank, 0, out var seat));
            vehicles.TrackInteriorOccupant(tank, em.SpawnAttachedTo("MobHuman", seat));
        });
        await pair.RunSeconds(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<WGOccupiedVehicleComponent>(tank));
            em.SpawnAttachedTo(attacker, NumobTestKit.Tile(map, 10 + dx, 10 + dy));
        });
        await pair.RunSeconds(25);
        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(CCVars.NPCPauseWhenNoPlayersInRange, CCVars.NPCPauseWhenNoPlayersInRange.DefaultValue);
            var frame = em.GetComponent<HardpointIntegrityComponent>(tank);
            Assert.That(frame.Integrity, Is.LessThan(frame.MaxIntegrity));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Use the actual entry verb so the mech gains the pilot's faction and mob state.</summary>
    [TestCase("WGRemadeSlasher")]
    [TestCase("WGHeartLeukocyte")]
    public async Task AttackPilotedMech(string attacker)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid mech = default, pilot = default, mob = default;
        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(CCVars.NPCPauseWhenNoPlayersInRange, false);
            NumobTestKit.Floor(pair, map, 22, 22, gravity: true);
            mech = em.SpawnAttachedTo("MechDurand", NumobTestKit.Tile(map, 10, 10));
            pilot = em.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 9, 10));
            server.System<SharedVerbSystem>().GetLocalVerbs(mech, pilot, typeof(AlternativeVerb))
                .Single(v => v.Text == Loc.GetString("mech-verb-enter")).Act!();
        });
        await pair.RunSeconds(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<MechPilotComponent>(pilot).Mech, Is.EqualTo(mech));
            Assert.That(server.System<SharedXenoAcidSystem>().TryGetCorrodible(mech, out _));
            mob = em.SpawnAttachedTo(attacker, NumobTestKit.Tile(map, 14, 10));
            NumobTestKit.SpotAtOnce(em, mob);
        });
        // A lone Remade hides from its prey for up to 8 seconds before it goes in.
        for (var second = 0; second < 25 && em.GetComponent<DamageableComponent>(mech).TotalDamage <= 0; second++)
            await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(CCVars.NPCPauseWhenNoPlayersInRange, CCVars.NPCPauseWhenNoPlayersInRange.DefaultValue);
            Assert.That(em.GetComponent<DamageableComponent>(mech).TotalDamage.Float(), Is.Positive,
                $"{WGRemadeDirectorTest.Describe(pair, mob)}. {em.System<NumobDebugSystem>().Describe((mob, em.GetComponent<NumobComponent>(mob)))}");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Natural hits add chassis damage only to machinery, including surface and heart defenders.</summary>
    [TestCase("WGMobCarcinomaBurrower", 34)]
    [TestCase("WGGutButcher", 48)]
    [TestCase("WGHeartOsteoclast", 42)]
    [TestCase("WGHeartAvatar", 65)]
    [TestCase("WGRemadeSlasher", 6)]
    public async Task ChassisOnly(string attacker, int frameDamage)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var mob = em.SpawnAttachedTo(attacker, map.GridCoords);
            var tank = em.SpawnAttachedTo("VehicleTank", map.GridCoords);
            var mech = em.SpawnAttachedTo("MechDurand", map.GridCoords);
            var human = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            var frame = em.GetComponent<HardpointIntegrityComponent>(tank);
            var wheel = server.System<ItemSlotsSystem>().GetItemOrNull(tank, "wheel-1")!.Value;
            var tread = em.GetComponent<HardpointIntegrityComponent>(wheel);
            var hit = new MeleeHitEvent([tank, mech, human], mob, mob, new DamageSpecifier(), Vector2.UnitX);
            em.EventBus.RaiseLocalEvent(mob, hit);
            Assert.That(frame.MaxIntegrity - frame.Integrity, Is.EqualTo(frameDamage));
            Assert.That(tread.Integrity, Is.LessThan(tread.MaxIntegrity));
            Assert.That(em.GetComponent<DamageableComponent>(mech).TotalDamage.Float(), Is.Positive);
            Assert.That(em.GetComponent<DamageableComponent>(human).TotalDamage.Float(), Is.Zero);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Heart bile can pit machinery that does not take caustic damage.</summary>
    [Test]
    public async Task BileHitsArmour()
    {
        await using var pair = await PoolManager.GetServerClient();
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        await pair.Server.WaitAssertion(() =>
        {
            var bile = em.SpawnAttachedTo("WGHeartBile", map.GridCoords);
            var mech = em.SpawnAttachedTo("MechDurand", map.GridCoords);
            var impact = new ProjectileHitEvent(new DamageSpecifier(), mech);
            em.EventBus.RaiseLocalEvent(bile, ref impact);
            Assert.That(em.GetComponent<DamageableComponent>(mech).TotalDamage.Float(), Is.Positive);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Swarm pressure needs companions. Rams stop engines and vomit coats the frame.</summary>
    [Test]
    public async Task RemadeAttacks()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 22, 22, gravity: true);
            var tank = em.SpawnAttachedTo("VehicleTank", NumobTestKit.Tile(map, 10, 10));
            em.EnsureComponent<WGOccupiedVehicleComponent>(tank);
            var engine = em.GetComponent<WGVehicleEngineComponent>(tank);
            var mover = em.GetComponent<GridVehicleMoverComponent>(tank);
            var slasher = em.SpawnAttachedTo("WGRemadeSlasher", NumobTestKit.Tile(map, 12, 10));
            void Hit() => em.EventBus.RaiseLocalEvent(slasher,
                new MeleeHitEvent([tank], slasher, slasher, new DamageSpecifier(), Vector2.UnitX));
            Hit();
            Assert.That(mover.SwarmSpeedMultiplier, Is.EqualTo(1f));
            em.SpawnAttachedTo("WGRemadeSlasher", NumobTestKit.Tile(map, 8, 10));
            Hit();
            Assert.That(mover.SwarmSpeedMultiplier, Is.LessThan(1f));

            var abilities = server.System<WGAbilitySystem>();
            var puker = em.SpawnAttachedTo("WGRemadePuker", NumobTestKit.Tile(map, 10, 14));
            var spray = abilities.Find<WGVomitAbility>(puker)!;
            var ctx = new WGAbilityContext(abilities, puker, tank, true, TimeSpan.Zero);
            Assert.That(spray.TryStart(ctx), Is.EqualTo(WGAbilityResult.Running));
            Assert.That(spray.Update(ctx with { Now = TimeSpan.FromSeconds(1) }, 1f), Is.False);
            Assert.That(em.HasComponent<WGMachineAcidComponent>(tank));

            engine.Running = true;
            var brute = em.SpawnAttachedTo("WGRemadeBrute", NumobTestKit.Tile(map, 16, 10));
            var ram = abilities.Find<WGRamAbility>(brute)!;
            ctx = ctx with { Owner = brute };
            Assert.That(ram.TryStart(ctx), Is.EqualTo(WGAbilityResult.Running));
            ctx = ctx with { Now = TimeSpan.FromSeconds(2) };
            Assert.That(ram.Update(ctx, 2f));
            server.System<SharedTransformSystem>().SetCoordinates(brute, NumobTestKit.Tile(map, 10, 8));
            Assert.That(ram.Update(ctx, 0.1f), Is.False);
            Assert.That(engine.Running, Is.False);
            Assert.That(em.HasComponent<WGVehicleBoarderComponent>(em.SpawnAttachedTo("WGRemadeDividerArm", map.GridCoords)));
        });
        await pair.CleanReturnAsync();
    }
}
