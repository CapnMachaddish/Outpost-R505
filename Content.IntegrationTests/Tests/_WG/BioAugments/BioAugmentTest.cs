#nullable enable
using System;
using System.Linq;
using System.Numerics;
using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Content.Shared.Damage;
using Content.Shared.Projectiles;
using Content.Shared.Throwing;
using Content.Shared.Stunnable;
using Content.Shared._WG.RMCCore.Tether;
using Content.Shared.Weapons.Hitscan.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared._WG.ShipShields;
using System.Collections.Generic;
using Content.Shared._Goobstation.Autosurgeon;
using Content.Shared._WG.Augments;
using Content.Shared._Onyx.Body.Systems;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Shitmed.Body.Organ;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared._WG.Wolfmed.Compat;
using Content.Shared.Body.Part;
using Content.Shared.Movement.Components;
using Content.Server.Power.Components;
using Content.Server._WG.Wolfmed.Life;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Kitchen;
using Robust.Shared.Containers;
using Content.Client.Lobby;
using Content.Server._WG.Augments;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Server._WG.Xenonids.Spoils;
using Content.Server._WG.Xenonids.Wild;
using Content.Shared._WG.RMCCore.Gibbing;
using Content.Shared._WG.Xenonids;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Body.Systems;
using Content.Shared.Preferences;
using Robust.Client.State;
using Robust.Shared.Network;
using System.Threading.Tasks;
using Content.Server._WG.BioAugments;
using Content.Shared._WG.BioAugments;
using Content.Shared._WG.MeridianTraits.Hemophage;
using Content.Shared._White.Overlays;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Overlays;
using Content.Shared._Goobstation.Flashbang;
using Content.Server.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Lathe.Prototypes;
using Content.Shared.Research.Prototypes;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.BioAugments;

/// <summary>Exercise genetic adaptations, physical payment, dormancy and saved depletion clock.</summary>
[TestFixture]
[TestOf(typeof(WGBioAugmentSystem))]
public sealed class BioAugmentTest
{
    /// <summary>Exercise the actual medipen transfer, including partially filled doses.</summary>
    private static void UseSerumPen(IEntityManager entities, EntityUid mob, FixedPoint2? dose = null)
    {
        var pen = entities.SpawnAttachedTo("WGStemCellSerumInjector", entities.GetComponent<TransformComponent>(mob).Coordinates);
        if (dose is { } amount)
            entities.GetComponent<HyposprayComponent>(pen).TransferAmount = amount;
        entities.EventBus.RaiseLocalEvent(pen, new UseInHandEvent(mob));
    }

    [Test]
    public async Task TransfusionTreatsWoundsAndBloodLossIndependently()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var bio = server.System<WGBioAugmentSystem>();
        var blood = server.System<BloodstreamSystem>();
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var caster = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            var patient = entities.SpawnAtPosition("MobHuman", map.GridCoords.Offset(Vector2.UnitX));
            bio.Restore(caster, "Bio:1200:0:0:0:WGSymbioticTransfusion=3");
            var host = entities.GetComponent<WGBioHostComponent>(caster);
            var reserve = host.Reserve;
            var actions = server.System<SharedActionsSystem>();
            var id = host.Actions["WGSymbioticTransfusion"];
            var action = entities.GetComponent<EntityTargetActionComponent>(id);
            var cast = (WGBioTransfusionEvent) action.Event!;
            var now = server.ResolveDependency<IGameTiming>().CurTime;
            bool Heal()
            {
                Assert.That(actions.ValidateEntityTarget(caster, patient, (id, action)), Is.True);
                cast.Target = patient;
                actions.PerformAction(caster, null, id, action, cast, now, false);
                return cast.Handled;
            }

            Assert.That(Heal(), Is.False);
            Assert.That(action.Cooldown, Is.Null);
            Assert.That(reserve.Fuel, Is.EqualTo(10 * WGBioReserve.Units));
            Assert.That(action.UseDelay, Is.EqualTo(TimeSpan.FromSeconds(12)));
            Assert.That(blood.TryModifyBloodLevel(patient, -45), Is.True);
            Assert.That(blood.GetBloodLevelPercentage(patient), Is.LessThan(1));
            Assert.That(Heal(), Is.True);
            Assert.That(blood.GetBloodLevelPercentage(patient), Is.EqualTo(1));
            Assert.That(action.Cooldown, Is.Not.Null);
            now = action.Cooldown!.Value.End;
            var torso = server.System<SharedBodySystem>().GetBodyChildren(patient)
                .Single(part => part.Component.PartType == BodyPartType.Torso).Id;
            server.System<WoundSystem>().CreateOrMergeWound(torso, "SlashWound", 20);
            var wounds = server.System<WoundBleedingSystem>();
            var rate = wounds.GetPartRate(torso);
            Assert.That(Heal(), Is.True);
            Assert.That(wounds.GetPartRate(torso), Is.LessThan(rate));
            Assert.That(reserve.Fuel, Is.EqualTo(4 * WGBioReserve.Units));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PulseSamplesFollowTargetsAndExpire()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid caster = default;
        EntityUid patient = default;
        await server.WaitAssertion(() =>
        {
            caster = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            patient = entities.SpawnAtPosition("MobHuman", map.GridCoords.Offset(Vector2.UnitX));
            server.System<WGBioAugmentSystem>().Restore(caster, "Bio:1200:0:0:0:WGPulseSense=1");
            var scanner = server.System<Content.Server.Medical.HealthAnalyzerSystem>();
            Assert.That(scanner.WolfmedBuildScanMessage(caster)!.BioAugments!["WGPulseSense"], Is.EqualTo(1));
            Assert.That(scanner.WolfmedBuildScanMessage(patient)!.BioAugments, Is.Null);
            server.System<MobStateSystem>().ChangeMobState(patient, MobState.Critical);
            entities.EventBus.RaiseLocalEvent(caster, new WGBioSenseEvent { Performer = caster });
            Assert.That(entities.GetComponent<WGBioStatusComponent>(caster).Pulses.Single().Critical, Is.True);
            server.System<SharedTransformSystem>().SetCoordinates(patient, map.GridCoords.Offset(new Vector2(3, 0)));
        });
        await pair.RunTicksSync(75);
        await server.WaitAssertion(() =>
        {
            var location = server.System<SharedTransformSystem>().GetMapCoordinates(patient);
            Assert.That(entities.GetComponent<WGBioStatusComponent>(caster).Pulses.Single().Location, Is.EqualTo(location));
        });
        await pair.RunTicksSync(360);
        await server.WaitAssertion(() => Assert.That(entities.GetComponent<WGBioStatusComponent>(caster).Pulses, Is.Empty));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TargetedMutations()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var bio = server.System<WGBioAugmentSystem>();
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var caster = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            var point = map.GridCoords.Offset(new Vector2(3, 0));
            var patient = entities.SpawnAtPosition("MobHuman", point);
            const string genes = "WGSpineGlands=3,WGAbductingTendril=1,WGSymbioticTransfusion=2";
            bio.Restore(caster, "Bio:1200:0:0:0:" + genes);
            var host = entities.GetComponent<WGBioHostComponent>(caster);
            var spines = entities.GetComponent<WorldTargetActionComponent>(host.Actions["WGSpineGlands"]);
            Assert.That(spines.Range, Is.EqualTo(9));
            Assert.That(spines.UseDelay, Is.EqualTo(TimeSpan.FromSeconds(0.4)));
            Assert.That(spines.Repeat, Is.True);
            var shot = new WGBioSpinesEvent { Performer = caster, Target = map.GridCoords };
            entities.EventBus.RaiseLocalEvent(caster, shot);
            Assert.That(shot.Handled, Is.False);
            shot.Target = map.GridCoords.Offset(new Vector2(0, 7));
            entities.EventBus.RaiseLocalEvent(caster, shot);
            Assert.That(shot.Handled, Is.True);
            var barbs = entities.EntityQuery<ProjectileComponent>().Where(p => p.Shooter == caster).ToArray();
            Assert.That(barbs, Has.Length.EqualTo(2));
            Assert.That(barbs.Sum(p => p.Damage.DamageDict["Piercing"].Float()) / spines.UseDelay!.Value.TotalSeconds,
                Is.EqualTo(125));

            var heal = new WGBioTransfusionEvent { Performer = caster, Target = caster };
            entities.EventBus.RaiseLocalEvent(caster, heal);
            Assert.That(heal.Handled, Is.False);
            var injury = new DamageSpecifier();
            injury.DamageDict["Blunt"] = FixedPoint2.New(12);
            server.System<DamageableSystem>().TryChangeDamage(patient, injury, ignoreResistances: true);
            var damage = entities.GetComponent<DamageableComponent>(patient);
            var before = damage.TotalDamage;
            heal.Target = patient;
            entities.EventBus.RaiseLocalEvent(caster, heal);
            Assert.That(heal.Handled, Is.True);
            Assert.That(damage.TotalDamage, Is.LessThan(before));

            var pull = new WGBioTendrilEvent { Performer = caster, Target = patient };
            entities.EventBus.RaiseLocalEvent(caster, pull);
            Assert.That(pull.Handled, Is.True);
            Assert.That(entities.HasComponent<ThrownItemComponent>(patient), Is.True);
            Assert.That(entities.HasComponent<KnockedDownComponent>(patient), Is.True);
            var tether = entities.EntityQuery<RMCTetherComponent>().Single(t => t.TetherOrigin == caster);
            Assert.That(entities.GetComponent<TransformComponent>(tether.Owner).ParentUid, Is.EqualTo(patient));
            var cues = entities.EntityQuery<MetaDataComponent, TransformComponent>()
                .Where(e => e.Item2.ParentUid == caster).Select(e => e.Item1.EntityPrototype?.ID).ToArray();
            Assert.That(cues, Does.Contain("WGBioCastSpines").And.Contain("WGBioCastTendril").And.Contain("WGBioCastTransfusion"));
            Assert.That(host.Reserve.Fuel, Is.EqualTo(7 * WGBioReserve.Units / 2));

            bio.Restore(caster, "Bio:59:0:0:0:WGSpineGlands=1");
            spines = entities.GetComponent<WorldTargetActionComponent>(host.Actions["WGSpineGlands"]);
            Assert.That(spines.Range, Is.EqualTo(5));
            shot.Handled = false;
            shot.Target = point;
            entities.EventBus.RaiseLocalEvent(caster, shot);
            Assert.That(shot.Handled, Is.False);
            bio.Restore(caster, "Bio:60:0:1:0:WGSpineGlands=1");
            entities.EventBus.RaiseLocalEvent(caster, shot);
            Assert.That(shot.Handled, Is.False);
            bio.Restore(caster, "Bio:60:0:0:0:WGSpineGlands=1");
            entities.EventBus.RaiseLocalEvent(caster, shot);
            Assert.That(shot.Handled, Is.True);
            Assert.That(host.Reserve.Fuel, Is.Zero);
            Assert.That(spines.Enabled, Is.False);
            var firstStage = entities.EntityQuery<ProjectileComponent>().Where(p => p.Shooter == caster && !barbs.Contains(p));
            Assert.That(firstStage.Sum(p => p.Damage.DamageDict["Piercing"].Float()) / spines.UseDelay!.Value.TotalSeconds,
                Is.EqualTo(100));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ShroudAndSecretions()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        var swarm = server.System<WGBioSwarmSystem>();
        EntityUid victim = default;
        EntityUid splatter = default;
        EntityUid secondSplatter = default;
        await server.WaitAssertion(() =>
        {
            var caster = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            var point = map.GridCoords.Offset(new Vector2(5, 0));
            victim = entities.SpawnAtPosition("MobHuman", point);
            server.System<WGBioAugmentSystem>().Restore(caster,
                "Bio:1200:0:0:0:WGAmberShroud=1,WGBloodBoil=2,WGCorrosiveSecretion=3");
            var shroud = new WGBioShroudEvent { Performer = caster, Target = point };
            entities.EventBus.RaiseLocalEvent(caster, shroud);
            Assert.That(swarm.Covered(victim), Is.True);
            Assert.That(swarm.Covered(caster), Is.False);
            var gun = entities.SpawnAtPosition("WeaponPistolMk58", point);
            var attempt = new AttemptShootEvent(victim, null);
            entities.EventBus.RaiseLocalEvent(gun, ref attempt);
            Assert.That(attempt.Cancelled, Is.True);
            var barb = entities.SpawnAtPosition("WGBioBarb", point);
            var impact = new ProjectileReflectAttemptEvent(barb, entities.GetComponent<ProjectileComponent>(barb), false);
            entities.EventBus.RaiseLocalEvent(victim, ref impact);
            Assert.That(impact.Cancelled, Is.True);
            var trace = new WGShipShieldHitscanTraceEvent(gun, new HitscanRaycastFiredEvent
            {
                FromCoordinates = map.GridCoords,
                ShotDirection = Vector2.UnitX,
                Gun = gun,
                HitEntities = new HashSet<EntityUid> { caster, victim },
            });
            entities.EventBus.RaiseEvent(EventSource.Local, ref trace);
            Assert.That(trace.Trace.HitEntities, Is.EquivalentTo(new[] { caster }));

            var nearby = entities.SpawnAtPosition("MobHuman", point.Offset(new Vector2(0, 1)));
            var boil = new WGBioBoilEvent { Performer = caster, Target = point };
            entities.EventBus.RaiseLocalEvent(caster, boil);
            splatter = entities.GetComponent<WGBioSecretionComponent>(victim).Splatter!.Value;
            secondSplatter = entities.GetComponent<WGBioSecretionComponent>(nearby).Splatter!.Value;
            Assert.That(entities.GetComponent<TransformComponent>(splatter).ParentUid, Is.EqualTo(victim));
            Assert.That(entities.GetComponent<TransformComponent>(secondSplatter).ParentUid, Is.EqualTo(nearby));
            Assert.That(entities.HasComponent<WGBioSecretionComponent>(caster), Is.False);
            var acid = new WGBioAcidEvent { Performer = caster, Target = point };
            entities.EventBus.RaiseLocalEvent(caster, acid);
            var host = entities.GetComponent<WGBioHostComponent>(caster);
            var action = entities.GetComponent<WorldTargetActionComponent>(host.Actions["WGBloodBoil"]);
            Assert.That(action.UseDelay, Is.EqualTo(TimeSpan.FromSeconds(25)));
            var scald = entities.GetComponent<WGBioSecretionComponent>(victim);
            Assert.That(scald.Damage * scald.Pulses, Is.EqualTo(48));
            var pool = entities.EntityQuery<WGBioSecretionComponent>().Single(e => e.Pool);
            Assert.That(pool.Damage * pool.Pulses, Is.EqualTo(64));
            Assert.That(host.Reserve.Fuel, Is.Zero);
        });
        await pair.RunTicksSync(75);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<DamageableComponent>(victim).TotalDamage, Is.GreaterThan(FixedPoint2.Zero));
            Assert.That(entities.GetComponent<WGBioSecretionComponent>(victim).Pulses, Is.InRange(1, 5));
            var slow = entities.GetComponent<SlowedDownComponent>(victim);
            Assert.That(slow.SprintSpeedModifier, Is.EqualTo(0.5f));
            Assert.That(slow.WalkSpeedModifier, Is.EqualTo(0.5f));
            var transform = server.System<SharedTransformSystem>();
            transform.SetCoordinates(victim, map.GridCoords.Offset(new Vector2(0, 4)));
            Assert.That(transform.GetMapCoordinates(splatter), Is.EqualTo(transform.GetMapCoordinates(victim)));
            Assert.That(swarm.Covered(victim), Is.False);

            var other = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            server.System<WGBioAugmentSystem>().Restore(other, "Bio:480:0:0:0:WGBloodBoil=3");
            var refresh = new WGBioBoilEvent { Performer = other, Target = map.GridCoords.Offset(new Vector2(0, 4)) };
            entities.EventBus.RaiseLocalEvent(other, refresh);
            var scald = entities.GetComponent<WGBioSecretionComponent>(victim);
            Assert.That(scald.Pulses, Is.EqualTo(6));
            Assert.That(scald.Damage, Is.EqualTo(10));
            Assert.That(scald.Splatter, Is.EqualTo(splatter));

            var weaker = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            var fresh = entities.SpawnAtPosition("MobHuman", refresh.Target);
            server.System<WGBioAugmentSystem>().Restore(weaker, "Bio:480:0:0:0:WGBloodBoil=1");
            entities.EventBus.RaiseLocalEvent(weaker, new WGBioBoilEvent { Performer = weaker, Target = refresh.Target });
            Assert.That(entities.GetComponent<WGBioSecretionComponent>(fresh).Damage, Is.EqualTo(6));
            Assert.That(scald.Damage, Is.EqualTo(10));
            Assert.That(scald.Source, Is.EqualTo(other));
        });
        await pair.RunTicksSync(420);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.EntityExists(splatter), Is.False);
            Assert.That(entities.EntityExists(secondSplatter), Is.False);
            Assert.That(entities.EntityQuery<WGBioSwarmComponent>().Any(), Is.False);
            Assert.That(entities.HasComponent<WGBioSecretionComponent>(victim), Is.False);
            Assert.That(entities.HasComponent<SlowedDownComponent>(victim), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Critical hosts pay upkeep but only heal on ticks after recovery.</summary>
    [TestCase(1, 1.5f, 0f, 0f)]
    [TestCase(2, 3f, 1.5f, 0f)]
    [TestCase(3, 4.5f, 3f, 1.5f)]
    public async Task MyceliumPausesInCritical(int stage, float woundHealing, float damageHealing, float organHealing)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var bio = server.System<WGBioAugmentSystem>();
        var mobs = server.System<MobStateSystem>();
        var body = server.System<SharedBodySystem>();
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var mob = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            bio.Restore(mob, $"Bio:1200:0:0:0:WGRegenerativeMycelium={stage}");
            var host = entities.GetComponent<WGBioHostComponent>(mob);
            var torso = body.GetBodyChildren(mob).Single(p => p.Component.PartType == BodyPartType.Torso).Id;
            var injury = new DamageSpecifier();
            injury.DamageDict["Blunt"] = FixedPoint2.New(10);
            Assert.That(server.System<WoundDamageRoutingSystem>().TryApplyPartDamage(mob, torso, injury), Is.True);
            var wound = server.System<WoundSystem>().GetWounds(torso).Single(w => w.Comp.Prototype == "BluntWound").Comp;
            var damage = entities.GetComponent<DamageableComponent>(torso);
            var liver = body.GetBodyOrgans(mob).First(o => entities.HasComponent<LiverComponent>(o.Id)).Id;
            var organ = entities.GetComponent<WolfmedOrganComponent>(liver);
            server.System<OrganHealthSystem>().ChangeHealth((liver, organ), -3);
            var severity = wound.Severity;
            var blunt = damage.Damage.DamageDict["Blunt"];
            var health = organ.Health;
            var fuel = host.Reserve.Fuel;

            mobs.ChangeMobState(mob, MobState.Critical);
            bio.Metabolize(mob, host);
            Assert.That(host.Reserve.Fuel, Is.LessThan(fuel));
            Assert.That(wound.Severity, Is.EqualTo(severity));
            Assert.That(damage.Damage.DamageDict["Blunt"], Is.EqualTo(blunt));
            Assert.That(organ.Health, Is.EqualTo(health));

            mobs.ChangeMobState(mob, MobState.Alive);
            bio.Metabolize(mob, host);
            Assert.That(wound.Severity, Is.EqualTo(severity - FixedPoint2.New(woundHealing)));
            Assert.That(damage.Damage.DamageDict["Blunt"], Is.EqualTo(blunt - FixedPoint2.New(damageHealing)));
            Assert.That(organ.Health, Is.EqualTo(health + FixedPoint2.New(organHealing)));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A paused map such as cryo storage must not bill the missed upkeep when the host returns.</summary>
    [Test]
    public async Task PausedHostDoesNotCatchUpUpkeep()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var bio = server.System<WGBioAugmentSystem>();
        var maps = server.System<SharedMapSystem>();
        var timing = server.ResolveDependency<IGameTiming>();
        var map = await pair.CreateTestMap();
        EntityUid mob = default;
        var fuel = 0;
        await server.WaitPost(() =>
        {
            mob = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            bio.Restore(mob, "Bio:1200:0:0:0:WGChitinousDermis=1");
            fuel = entities.GetComponent<WGBioHostComponent>(mob).Reserve.Fuel;
            maps.SetPaused(map.MapId, true);
        });

        // Three upkeep intervals pass while paused.
        await server.WaitRunTicks((int) Math.Ceiling(90 / timing.TickPeriod.TotalSeconds));
        await server.WaitPost(() => maps.SetPaused(map.MapId, false));
        await server.WaitRunTicks(10);

        await server.WaitAssertion(() =>
        {
            var host = entities.GetComponent<WGBioHostComponent>(mob);
            Assert.That(host.Reserve.Fuel, Is.EqualTo(fuel));
            Assert.That(host.NextTick, Is.GreaterThan(timing.CurTime));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MetabolismAndFieldRefills()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var bio = server.System<WGBioAugmentSystem>();
        var proto = server.ResolveDependency<IPrototypeManager>();
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var mob = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            const string eyes = "WGNictitatingMembrane";
            var state = new WGBioReserve { Fuel = WGBioReserve.Capacity };
            var hourly = 0;
            foreach (var implant in proto.EnumeratePrototypes<WGBioAugmentPrototype>())
            {
                Assert.That(implant.Costs, Has.Length.EqualTo(3));
                Assert.That(implant.Upkeep, Has.Length.EqualTo(3));
                hourly += implant.Upkeep[0];
                state.Stages[implant.ID] = 1;
            }

            var movement = entities.GetComponent<MovementSpeedModifierComponent>(mob);
            var baseline = movement.CurrentSprintSpeed;
            bio.Restore(mob, state.Pack());
            var host = entities.GetComponent<WGBioHostComponent>(mob);
            Assert.That(bio.CaptureDna(mob), Is.EqualTo(state.PackDna()));
            Assert.That(entities.GetComponent<WGBioStatusComponent>(mob).State, Is.EqualTo(state.Pack()));
            bio.Metabolize(mob, host);
            Assert.That(host.Reserve.Fuel, Is.EqualTo(WGBioReserve.Capacity - hourly * WGBioReserve.TickUnits));

            state.Stages["WGHyperplasticMusculature"] = 3;
            state.Stages[eyes] = 2;
            bio.Restore(mob, state.Pack());
            Assert.That(entities.HasComponent<NightVisionComponent>(mob), Is.True);
            Assert.That(movement.CurrentSprintSpeed, Is.EqualTo(baseline * 1.15f).Within(0.001f));
            state.Stages[eyes] = 3;
            bio.Restore(mob, state.Pack());
            Assert.That(entities.HasComponent<ThermalVisionComponent>(mob), Is.True);
            state.Fuel = 0;
            bio.Restore(mob, state.Pack());
            Assert.That(host.Reserve.Fuel, Is.Zero);
            var crate = entities.SpawnAttachedTo("WGCrateBioSuppressant", map.GridCoords);
            var doses = entities.EntityQuery<WGBioSuppressantComponent>().ToArray();
            Assert.That(doses, Has.Length.EqualTo(5));
            var now = server.ResolveDependency<IGameTiming>().CurTime;
            host.NextTick = now + TimeSpan.FromSeconds(1);
            var use = new UseInHandEvent(mob);
            entities.EventBus.RaiseLocalEvent(doses[0].Owner, use);
            Assert.That(host.NextTick + TimeSpan.FromSeconds(30 * (host.Reserve.DormantTicks - 1)),
                Is.EqualTo(now + TimeSpan.FromMinutes(15)));
            Assert.That(use.Handled, Is.True);
            Assert.That(entities.IsQueuedForDeletion(doses[0].Owner), Is.True);
            var repeat = new UseInHandEvent(mob);
            entities.EventBus.RaiseLocalEvent(doses[1].Owner, repeat);
            Assert.That(repeat.Handled, Is.False);
            Assert.That(entities.IsQueuedForDeletion(doses[1].Owner), Is.False);
            Assert.That(entities.HasComponent<ThermalVisionComponent>(mob), Is.False);
            Assert.That(movement.CurrentSprintSpeed, Is.EqualTo(baseline).Within(0.001f));
            for (var i = 0; i < 30; i++)
                bio.Metabolize(mob, host);
            Assert.That(host.Reserve.EmptyTicks, Is.Zero);
            for (var i = 0; i < 4; i++)
                bio.Metabolize(mob, host);
            var saved = WGBioReserve.Read(entities.GetComponent<WGBioStatusComponent>(mob).State, proto);
            Assert.That(saved.EmptyTicks, Is.EqualTo(4));
            Assert.That(saved.Strength(eyes), Is.Zero);
            var supply = entities.SpawnAttachedTo("WGCrateStemCellSerum", map.GridCoords);
            var pens = entities.EntityQuery<WGSerumMedipenComponent>().ToArray();
            Assert.That(pens, Has.Length.EqualTo(3));
            foreach (var pen in pens)
                entities.EventBus.RaiseLocalEvent(pen.Owner, new UseInHandEvent(mob));
            entities.DeleteEntity(supply);
            Assert.That(host.Reserve.Fuel, Is.EqualTo(WGBioReserve.Capacity));
            Assert.That(host.Reserve.EmptyTicks, Is.Zero);
            entities.DeleteEntity(crate);
            entities.DeleteEntity(mob);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ActiveMutationsRespectFuelSuppressionAndStage()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var bio = server.System<WGBioAugmentSystem>();
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var mob = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var speed = entities.GetComponent<MovementSpeedModifierComponent>(mob);
            var baseline = speed.CurrentSprintSpeed;
            const string genes = "WGAdrenalGlands=3,WGCoagulantGlands=2,WGPulseSense=1";
            bio.Restore(mob, "Bio:1200:0:0:0:" + genes);
            var host = entities.GetComponent<WGBioHostComponent>(mob);
            var surge = entities.GetComponent<InstantActionComponent>(host.Actions["WGAdrenalGlands"]);
            Assert.That(surge.Event, Is.TypeOf<WGBioSurgeEvent>());
            Assert.That(surge.UseDelay, Is.EqualTo(TimeSpan.FromSeconds(45)));
            Assert.That(entities.GetComponent<InstantActionComponent>(host.Actions["WGCoagulantGlands"]).Event, Is.TypeOf<WGBioClotEvent>());
            Assert.That(entities.GetComponent<InstantActionComponent>(host.Actions["WGPulseSense"]).Event, Is.TypeOf<WGBioSenseEvent>());

            var rush = new WGBioSurgeEvent { Performer = mob };
            entities.EventBus.RaiseLocalEvent(mob, rush);
            Assert.That(rush.Handled, Is.True);
            var visual = host.SurgeVisual!.Value;
            Assert.That(entities.GetComponent<TransformComponent>(visual).ParentUid, Is.EqualTo(mob));
            Assert.That(speed.CurrentSprintSpeed, Is.EqualTo(baseline * 1.3f).Within(0.001f));
            host.SurgeUntil = TimeSpan.FromTicks(1);
            bio.Update(0f);
            Assert.That(speed.CurrentSprintSpeed, Is.EqualTo(baseline).Within(0.001f));

            var clot = new WGBioClotEvent { Performer = mob };
            entities.EventBus.RaiseLocalEvent(mob, clot);
            Assert.That(clot.Handled, Is.False);
            var torso = server.System<SharedBodySystem>().GetBodyChildren(mob)
                .Single(part => part.Component.PartType == BodyPartType.Torso).Id;
            server.System<WoundSystem>().CreateOrMergeWound(torso, "SlashWound", 20);
            var wounds = server.System<WoundBleedingSystem>();
            var rate = wounds.GetPartRate(torso);
            Assert.That(rate, Is.GreaterThan(0));
            entities.EventBus.RaiseLocalEvent(mob, clot);
            Assert.That(clot.Handled, Is.True);
            Assert.That(wounds.GetPartRate(torso), Is.LessThan(rate));

            entities.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(4, 0)));
            entities.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(8, 0)));
            var dead = entities.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(1, 0)));
            server.System<MobStateSystem>().ChangeMobState(dead, MobState.Dead);
            var (count, nearest) = bio.FindPulses(mob, 6);
            Assert.That(count, Is.EqualTo(1));
            Assert.That(nearest.Length(), Is.EqualTo(4).Within(0.01f));
            Assert.That(bio.FindPulses(mob, 10).Count, Is.EqualTo(2));
            var scan = new WGBioSenseEvent { Performer = mob };
            entities.EventBus.RaiseLocalEvent(mob, scan);
            Assert.That(scan.Handled, Is.True);
            var status = entities.GetComponent<WGBioStatusComponent>(mob);
            Assert.That(status.Pulses, Has.Length.EqualTo(1));
            Assert.That(WGBioAugmentSystem.MutationRemark(host.Reserve), Is.EqualTo("wg-bio-remark-moderate"));

            entities.EventBus.RaiseLocalEvent(mob, new WGBioSurgeEvent { Performer = mob });
            var pen = entities.SpawnAttachedTo("WGBioSuppressant", map.GridCoords);
            entities.EventBus.RaiseLocalEvent(pen, new UseInHandEvent(mob));
            Assert.That(status.Pulses, Is.Empty);
            Assert.That(host.SurgeVisual, Is.Null);
            Assert.That(entities.IsQueuedForDeletion(visual), Is.True);
            Assert.That(surge.Enabled, Is.False);
            Assert.That(speed.CurrentSprintSpeed, Is.EqualTo(baseline).Within(0.001f));
            bio.Restore(mob, "Bio:0:0:0:0:" + genes);
            Assert.That(surge.Enabled, Is.False);
            var blocked = new WGBioSenseEvent { Performer = mob };
            entities.EventBus.RaiseLocalEvent(mob, blocked);
            Assert.That(blocked.Handled, Is.False);
            UseSerumPen(entities, mob, FixedPoint2.New(1));
            Assert.That(surge.Enabled, Is.True);
            entities.EventBus.RaiseLocalEvent(mob, new WGBioSurgeEvent { Performer = mob });
            Assert.That(server.System<BloodstreamSystem>().TryModifyBloodLevel(mob, -10), Is.True);
            Assert.That(surge.Enabled, Is.False);
            Assert.That(speed.CurrentSprintSpeed, Is.EqualTo(baseline).Within(0.001f));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StoredSerumIsIndependentOfBloodChemistry()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var bio = server.System<WGBioAugmentSystem>();
        var chemistry = server.System<SharedSolutionContainerSystem>();
        var blood = server.System<BloodstreamSystem>();
        var proto = server.ResolveDependency<IPrototypeManager>();
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var mob = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            bio.Restore(mob, "Bio:1200:0:0:0:WGChitinousDermis=1");
            var host = entities.GetComponent<WGBioHostComponent>(mob);
            var state = host.Reserve;
            Assert.That(chemistry.TryGetSolution(mob, "chemicals", out var stream, out var solution), Is.True);
            const string serum = "WGStemCellSerum";
            Assert.That(solution!.GetTotalPrototypeQuantity(serum), Is.EqualTo(FixedPoint2.Zero));
            Assert.That(state.Fuel, Is.EqualTo(10 * WGBioReserve.Units));
            Assert.That(blood.TryModifyBloodLevel(mob, -10), Is.True);
            Assert.That(state.Fuel, Is.EqualTo(9 * WGBioReserve.Units));
            Assert.That(blood.TryModifyBloodLevel(mob, 10), Is.True);
            Assert.That(state.Fuel, Is.EqualTo(9 * WGBioReserve.Units));

            // Draw blood and sample the medicine solution as a syringe does, then purge the rest.
            Assert.That(chemistry.TryGetSolution(mob, "bloodstream", out var bloodVolume, out _), Is.True);
            chemistry.TryAddReagent(stream!.Value, "Water", 9);
            var draw = chemistry.SplitSolution(bloodVolume!.Value, 5);
            var sample = chemistry.SplitSolution(stream.Value, 1);
            Assert.That(draw.GetTotalPrototypeQuantity(serum), Is.EqualTo(FixedPoint2.Zero));
            Assert.That(sample.GetTotalPrototypeQuantity(serum), Is.EqualTo(FixedPoint2.Zero));
            chemistry.RemoveAllSolution(stream.Value);
            Assert.That(state.Fuel, Is.EqualTo(9 * WGBioReserve.Units));

            Assert.That(blood.TryAddToChemicals(mob, new Solution(serum, FixedPoint2.New(2.37f))), Is.True);
            Assert.That(solution.GetTotalPrototypeQuantity(serum), Is.EqualTo(FixedPoint2.Zero));
            Assert.That(state.Fuel, Is.EqualTo(9 * WGBioReserve.Units), "Loose serum cannot refuel the host.");
            UseSerumPen(entities, mob, FixedPoint2.New(2.37f));
            Assert.That(state.Fuel, Is.EqualTo(1137 * WGBioReserve.Hundredth));
            for (var i = 0; i < 120; i++)
                bio.Metabolize(mob, host);
            Assert.That(state.Fuel, Is.EqualTo(637 * WGBioReserve.Hundredth));
            Assert.That(WGBioReserve.Read(entities.GetComponent<WGBioStatusComponent>(mob).State, proto).Fuel, Is.EqualTo(state.Fuel));
            Assert.That(entities.GetComponent<WGBioStatusComponent>(mob).State, Is.EqualTo(state.Pack()));

            for (var i = 0; i < 3; i++)
                UseSerumPen(entities, mob);
            Assert.That(state.Fuel, Is.EqualTo(WGBioReserve.Capacity));
            chemistry.TryAddReagent(stream.Value, serum, FixedPoint2.Epsilon,
                data: new List<ReagentData> { new DnaData { DNA = "donor" } });
            Assert.That(solution.GetTotalPrototypeQuantity(serum), Is.EqualTo(FixedPoint2.Zero));
            Assert.That(state.Fuel, Is.EqualTo(WGBioReserve.Capacity));
            Assert.That(entities.HasComponent<WGBioExposureComponent>(mob), Is.False);
            var other = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            Assert.That(blood.TryAddToChemicals(other, new Solution("WGBlackGoo", 2)), Is.True);
            Assert.That(entities.HasComponent<WGBioExposureComponent>(other), Is.True);
            Assert.That(bio.CaptureDna(other), Is.Empty);
            Assert.That(chemistry.TryGetSolution(other, "chemicals", out var otherStream, out _), Is.True);
            var flash = new FlashDurationMultiplierEvent();
            entities.EventBus.RaiseLocalEvent(other, flash);
            Assert.That(flash.Multiplier, Is.EqualTo(1.5f));
            entities.GetComponent<WGBioExposureComponent>(other).NextTick = TimeSpan.Zero;
            bio.Update(0f);
            Assert.That(otherStream!.Value.Comp.Solution.GetTotalPrototypeQuantity("WGBlackGoo"), Is.EqualTo(FixedPoint2.Zero));
            Assert.That(entities.HasComponent<WGBioExposureComponent>(other), Is.False);
            entities.DeleteEntity(other);
            entities.DeleteEntity(mob);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BleedingCostsActualVolumeEvenDuringSuppression()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var bio = server.System<WGBioAugmentSystem>();
        var blood = server.System<BloodstreamSystem>();
        var solutions = server.System<SharedSolutionContainerSystem>();
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var mob = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            bio.Restore(mob, "Bio:1200:0:30:0:WGChitinousDermis=1");
            var state = entities.GetComponent<WGBioHostComponent>(mob).Reserve;
            Assert.That(blood.TryAddToChemicals(mob, new Solution("Water", 10)), Is.True);
            for (var i = 0; i < 10; i++)
                Assert.That(blood.TryModifyBloodLevel(mob, -FixedPoint2.Epsilon), Is.True);
            Assert.That(state.Fuel, Is.EqualTo(999 * WGBioReserve.Hundredth));
            Assert.That(blood.TryModifyBloodLevel(mob, -10), Is.True);
            Assert.That(state.Fuel, Is.EqualTo(899 * WGBioReserve.Hundredth));
            Assert.That(state.DormantTicks, Is.EqualTo(30));
            Assert.That(entities.GetComponent<WGBioStatusComponent>(mob).State, Is.EqualTo(state.Pack()));

            Assert.That(solutions.TryGetSolution(mob, "bloodstream", out var stream, out var contents), Is.True);
            solutions.SplitSolution(stream!.Value, contents!.Volume - 5);
            Assert.That(blood.TryModifyBloodLevel(mob, -50), Is.True);
            Assert.That(state.Fuel, Is.EqualTo(849 * WGBioReserve.Hundredth));
            Assert.That(blood.TryModifyBloodLevel(mob, -50), Is.True);
            Assert.That(state.Fuel, Is.EqualTo(849 * WGBioReserve.Hundredth));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OfflineCryoSavesOnlyDnaBeforeTheBodyExpires()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var db = server.ResolveDependency<IServerDbManager>();
        var user = new NetUserId(Guid.NewGuid());
        var map = await pair.CreateTestMap();
        const string current = "Bio:345:0:0:0:WGSecondaryHeart=2";
        await db.InitPrefsAsync(user, HumanoidCharacterProfile.DefaultWithSpecies("Human")
            .WithBioAugments("Bio:1200:0:0:0:WGSecondaryHeart=2", 19), default);
        Task? save = null;
        await server.WaitPost(() =>
        {
            var mob = server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.System<WGBioAugmentSystem>().Restore(mob, current);
            var played = new WGAugmentSystem.PlayedCharacter(0, EntityUid.Invalid, mob, new(), new());
            save = server.System<WGAugmentSystem>().SaveBody(user, played, mob);
            server.EntMan.DeleteEntity(mob);
        });
        await PoolManager.WaitUntil(server, () => save!.IsCompleted, 300);
        await save!;
        var stored = (HumanoidCharacterProfile) (await db.GetPlayerPreferencesAsync(user, default))!.Characters[0];
        Assert.That(stored.BioAugments, Is.EqualTo("Bio:DNA:WGSecondaryHeart=2"));
        Assert.That(stored.BankedGoo, Is.EqualTo(19));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PaidInstallationAndCreatorSave()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var bio = server.System<WGBioAugmentSystem>();
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var map = await pair.CreateTestMap();
        var client = pair.Client;
        var states = client.ResolveDependency<IStateManager>();
        await pair.RunTicksSync(1);
        await PoolManager.WaitUntil(client, () => states.CurrentState is LobbyState, 600);
        var user = client.ResolveDependency<IClientNetManager>().ServerChannel!.UserId;
        var initial = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBankBalance(30000);
        const int slot = 0;
        HumanoidCharacterProfile Stored() => (HumanoidCharacterProfile) prefs.GetPreferences(user).Characters[slot];

        async Task Persist(Func<Task?> operation)
        {
            Task? task = null;
            await server.WaitPost(() => task = operation());
            Assert.That(task, Is.Not.Null);
            await PoolManager.WaitUntil(server, () => task!.IsCompleted, 300);
            Assert.That(task!.IsCompletedSuccessfully, Is.True);
            // Process each preference refresh before submitting another creator save.
            await pair.RunTicksSync(3);
        }

        await Persist(() => prefs.SetProfile(user, slot, initial.WithBioAugments("", 150)));
        const string heart = "WGSecondaryHeart";
        var arm = new Dictionary<WGAugmentPlace, WGAugmentChoice>
        {
            [WGAugmentSlot.LeftArm] = new("WGAugmentCyberLeftArm", "WGAugmentStyleCyborg"),
        };
        await Persist(() => prefs.SetProfile(user, slot, Stored().WithAugments(arm), false));
        Assert.That(Stored().Augments.Count, Is.EqualTo(1));
        await Persist(() => prefs.SetProfile(user, slot, Stored().WithBioOrder(new() { [heart] = 1 }), false));
        Assert.That(Stored().BioAugments, Is.Empty);
        Assert.That(Stored().BankedGoo, Is.EqualTo(150));
        Assert.That(Stored().BankBalance, Is.EqualTo(30000));
        Assert.That(Stored().Augments.Count, Is.EqualTo(1));
        await Persist(() => prefs.SetProfile(user, slot, Stored().WithAugments(new Dictionary<WGAugmentPlace, WGAugmentChoice>()), false));
        await Persist(() => prefs.SetProfile(user, slot,
            Stored().WithName("Alex Morgan").WithBioOrder(new() { [heart] = 3 }), false));
        Assert.That(Stored().Name, Is.EqualTo("Alex Morgan"));
        Assert.That(Stored().BioOrder, Is.Empty);
        Assert.That(Stored().BioAugments, Is.Empty, "All three stages cost more than the current balance.");
        Assert.That(Stored().BankedGoo, Is.EqualTo(150));
        Assert.That(Stored().BankBalance, Is.EqualTo(30000));
        var install = Stored().WithBioOrder(new() { [heart] = 1 });
        await Persist(() => prefs.SetProfile(user, slot, install, authoritative: false));
        await Persist(() => prefs.SetProfile(user, slot, Stored().WithAugments(arm), false));
        Assert.That(Stored().Augments, Is.Empty);
        Assert.That(Stored().BankBalance, Is.EqualTo(5000));
        Assert.That(Stored().BankedGoo, Is.EqualTo(120));
        Assert.That(Stored().BioAugments, Is.EqualTo("Bio:DNA:WGSecondaryHeart=1"));
        await Persist(() => prefs.SetProfile(user, slot, install, authoritative: false));
        Assert.That(Stored().BankedGoo, Is.EqualTo(120), "A stale order must not charge twice.");
        await Persist(() => prefs.SetProfile(user, slot, Stored().WithBioOrder(new() { ["WGChitinousDermis"] = 1 }), false));
        Assert.That(Stored().BankedGoo, Is.EqualTo(120), "The character cannot afford another installation.");

        await Persist(() => prefs.SetProfile(user, slot, Stored().WithBioOrder(new() { [heart] = 3 }), false));
        Assert.That(Stored().BankedGoo, Is.EqualTo(120), "An unaffordable upgrade must not spend any goo.");
        await Persist(() => prefs.SetProfile(user, slot, Stored().WithBioAugments(Stored().BioAugments, 225)));
        await Persist(() => prefs.SetProfile(user, slot, Stored().WithBioOrder(new() { [heart] = 3 }), false));
        Assert.That(Stored().BankedGoo, Is.Zero);
        Assert.That(Stored().BioOrder, Is.Empty);

        EntityUid mob = default;
        var hardware = server.System<WGAugmentSystem>();
        await server.WaitAssertion(() =>
        {
            mob = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, mob);
            var before = new ModifyPainGainEvent(1f);
            entities.EventBus.RaiseLocalEvent(mob, ref before);
            hardware.OnSpawned(mob, user, Stored(), new WGAugmentSpawnSlot(slot, EntityUid.Invalid));
            var pain = new ModifyPainGainEvent(1f);
            entities.EventBus.RaiseLocalEvent(mob, ref pain);
            Assert.That(pain.Multiplier, Is.EqualTo(before.Multiplier * 0.76f).Within(0.001f));
            bio.Metabolize(mob, entities.GetComponent<WGBioHostComponent>(mob));
        });
        var played = new WGAugmentSystem.PlayedCharacter(slot, EntityUid.Invalid, mob, new(), new());
        await server.WaitAssertion(() => Assert.That(hardware.SaveBody(user, played, mob), Is.Null,
            "Upkeep alone must not trigger a profile write."));
        var stored = Stored().BioAugments;
        Assert.That(stored, Is.EqualTo("Bio:DNA:WGSecondaryHeart=3"));
        await Persist(() => prefs.SetProfile(user, slot, initial.WithBioAugments("Bio:18000:0:0:0:WGSecondaryHeart=3", 99999),
            authoritative: false));
        Assert.That(Stored().BioAugments, Is.EqualTo(stored));
        Assert.That(Stored().BankedGoo, Is.Zero);
        Task<bool>? rejected = null;
        await server.WaitAssertion(() =>
        {
            var solutions = server.System<SharedSolutionContainerSystem>();
            var atm = entities.SpawnAttachedTo("ComputerBankATM", map.GridCoords);
            entities.GetComponent<ApcPowerReceiverComponent>(atm).Powered = true;
            var beaker = entities.SpawnAttachedTo("BluespaceBeaker", map.GridCoords);
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(mob, beaker), Is.True);
            Assert.That(solutions.TryGetDrainableSolution(beaker, out var container, out var liquid), Is.True);
            solutions.TryAddReagent(container!.Value, "WGBlackGoo", FixedPoint2.New(2.5f));
            solutions.TryAddReagent(container.Value, "Water", 1);
            void Deposit() => entities.EventBus.RaiseLocalEvent(beaker,
                new BeforeRangedInteractEvent(mob, beaker, atm, map.GridCoords, true));
            Deposit();
            Assert.That(Stored().BankedGoo, Is.Zero, "Mixed solutions must stay in the beaker.");
            Assert.That(liquid!.Volume, Is.EqualTo(FixedPoint2.New(3.5f)));
            solutions.RemoveReagent(container.Value, "Water", 1);
            var account = hardware.FindBioAccount(mob)!;
            var stale = account with { Profile = account.Profile.WithName("Outdated") };
            rejected = bio.DepositChemical(container.Value, WGBankedChemical.BlackGoo, 2, mob, atm, stale);
            Assert.That(rejected.IsCompletedSuccessfully, Is.True);
            Assert.That(Stored().BankedGoo, Is.Zero);
            Assert.That(liquid.Volume, Is.EqualTo(FixedPoint2.New(2.5f)), "A rejected write must return the entire deposit.");
            Deposit();
            Deposit();
            Assert.That(liquid.Volume, Is.EqualTo(FixedPoint2.New(0.5f)));
            Assert.That(Stored().BankedGoo, Is.EqualTo(2));
            Assert.That(solutions.TryAddReagent(container.Value, "WGBlackGoo", 850), Is.True);
            Deposit();
            Assert.That(Stored().BankedGoo, Is.EqualTo(852));
            Assert.That(solutions.TryAddReagent(container.Value, "WGBlackGoo", 160), Is.True);
            Deposit();
            Assert.That(Stored().BankedGoo, Is.EqualTo(1000));
            Assert.That(liquid.Volume, Is.EqualTo(FixedPoint2.New(12.5f)));
            Deposit();
            Assert.That(Stored().BankedGoo, Is.EqualTo(1000));
            Assert.That(liquid.Volume, Is.EqualTo(FixedPoint2.New(12.5f)), "A full bank must leave the beaker untouched.");
        });
        Assert.That(await rejected!, Is.False);
        await Persist(() => prefs.SetProfile(user, slot, Stored().WithBioOrder(new() { [heart] = 0 }), false));
        Assert.That(Stored().BioAugments, Is.EqualTo(stored), "A deployed character cannot change DNA.");
        await Persist(() => hardware.Forfeit(user, played, "wg-augments-forfeit"));
        await server.WaitAssertion(() =>
        {
            Assert.That(Stored().BioAugments, Is.Empty);
            Assert.That(Stored().BankedGoo, Is.EqualTo(1000));
            server.PlayerMan.SetAttachedEntity(pair.Player!, null);
            entities.DeleteEntity(mob);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GeneticsSurviveOrganLossAndRejectCyberware()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var bio = server.System<WGBioAugmentSystem>();
        var db = server.ResolveDependency<IServerDbManager>();
        var map = await pair.CreateTestMap();
        var user = new NetUserId(Guid.NewGuid());
        const string saved = "Bio:345:0:15:8:WGChitinousDermis=2,WGNictitatingMembrane=3";
        await db.InitPrefsAsync(user, HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBioAugments(saved, 425), default);
        var loaded = (HumanoidCharacterProfile) (await db.GetPlayerPreferencesAsync(user, default))!.Characters[0];
        Assert.That(loaded.BioAugments, Is.EqualTo(saved));
        Assert.That(loaded.BankedGoo, Is.EqualTo(425));
        await server.WaitAssertion(() =>
        {
            var mob = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            bio.Restore(mob, loaded.BioAugments, newRound: true);
            var fresh = entities.GetComponent<WGBioHostComponent>(mob).Reserve;
            Assert.That(fresh.Fuel, Is.EqualTo(WGBioReserve.Capacity));
            Assert.That(fresh.DormantTicks, Is.Zero);
            Assert.That(fresh.HeartCooldown, Is.Zero);
            bio.Restore(mob, loaded.BioAugments);
            Assert.That(entities.GetComponent<WGBioStatusComponent>(mob).State, Is.EqualTo(saved));
            var body = server.System<SharedBodySystem>();
            var eyes = body.GetBodyOrgans(mob).Single(o => o.Component.SlotId == "eyes");
            body.RemoveOrgan(eyes.Id);
            Assert.That(entities.GetComponent<WGBioStatusComponent>(mob).State, Is.EqualTo(saved));
            var host = entities.GetComponent<WGBioHostComponent>(mob);
            host.Reserve.DormantTicks = 0;
            bio.Metabolize(mob, host);
            Assert.That(host.Reserve.Fuel, Is.EqualTo((345 - 15 - 40) * WGBioReserve.TickUnits));
            Assert.That(entities.HasComponent<ThermalVisionComponent>(mob), Is.True);
            var head = body.GetBodyChildrenOfType(mob, BodyPartType.Head).Single().Id;
            var cyberEyes = entities.SpawnAttachedTo("BasicCyberneticEyes", map.GridCoords);
            Assert.That(body.InsertOrgan(head, cyberEyes, "eyes"), Is.False);
            Assert.That(body.InsertOrgan(head, eyes.Id, "eyes"), Is.True);
            var device = entities.SpawnAttachedTo("WGAutosurgeonPainEditor", map.GridCoords);
            var surgeon = entities.GetComponent<AutoSurgeonComponent>(device);
            var surgery = server.System<AutoSurgeonSystem>();
            Assert.That(surgery.WgRefusesHost((device, surgeon), mob, mob), Is.True);
            Assert.That(surgery.WgApplyUpgrade(mob, surgeon), Is.False);
            surgeon.NewPartProto = "BasicCyberneticEyes";
            surgeon.TargetOrgan = "eyes";
            surgeon.TargetBodyPart = BodyPartType.Head;
            var completion = new AutoSurgeonDoAfterEvent();
            completion.DoAfter = new Content.Shared.DoAfter.DoAfter(0, new DoAfterArgs(entities, device, TimeSpan.FromSeconds(1),
                completion, device, mob, device), TimeSpan.Zero);
            entities.EventBus.RaiseLocalEvent(device, completion);
            Assert.That(surgeon.Used, Is.False);
            Assert.That(body.GetBodyOrgans(mob).Single(o => o.Component.SlotId == "eyes").Id, Is.EqualTo(eyes.Id));
            entities.DeleteEntity(device);
            entities.DeleteEntity(cyberEyes);
            entities.DeleteEntity(mob);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AmputationPreservesGenesAndRejectsAnUpgradedGraft()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var bio = server.System<WGBioAugmentSystem>();
        var body = server.System<SharedBodySystem>();
        var detach = server.System<WolfmedBodySystem>();
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var mob = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var donor = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            const string dna = "Bio:DNA:WGHyperplasticMusculature=3";
            bio.Restore(mob, dna);
            EntityUid Left(EntityUid uid, BodyPartType type) =>
                body.GetBodyChildrenOfType(uid, type, symmetry: BodyPartSymmetry.Left).Single().Id;
            var arm = Left(mob, BodyPartType.Arm);
            var (torso, slot) = body.GetParentPartAndSlotOrNull(arm)!.Value;
            Assert.That(detach.TryDetachPart(arm), Is.True);
            Assert.That(bio.CaptureDna(mob), Is.EqualTo(dna));
            Assert.That(bio.CaptureDna(arm), Is.Empty);
            Assert.That(entities.GetComponent<WGBioStatusComponent>(mob).Muscle, Is.EqualTo(3));

            var graft = Left(donor, BodyPartType.Arm);
            var hand = Left(donor, BodyPartType.Hand);
            var handSlot = body.GetParentPartAndSlotOrNull(hand)!.Value.Slot;
            Assert.That(detach.TryDetachPart(hand), Is.True);
            // Amputation drops the hand separately. Assemble the graft after detaching it.
            Assert.That(detach.TryDetachPart(graft), Is.True);
            var cyberHand = entities.SpawnAttachedTo("DexLeftHand", map.GridCoords);
            Assert.That(body.AttachPart(graft, handSlot, cyberHand), Is.True);
            Assert.That(body.GetBodyPartChildren(graft).Any(part => part.Id == cyberHand), Is.True);
            Assert.That(body.AttachPart(torso, slot, graft), Is.False);
            Assert.That(body.AttachPart(torso, slot, arm), Is.True);
            Assert.That(bio.CaptureDna(mob), Is.EqualTo(dna));
            entities.DeleteEntity(graft);
            entities.DeleteEntity(hand);
            entities.DeleteEntity(donor);
            entities.DeleteEntity(mob);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MedicalAssemblerSerumInjectorDeliversOneFullDose()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            ProtoId<LatheRecipePackPrototype> pack = "MedicalAssemblerStatic";
            ProtoId<LatheRecipePrototype> id = "WGStemCellSerumInjector";
            const string serum = "WGStemCellSerum";
            var proto = server.ResolveDependency<IPrototypeManager>();
            Assert.That(proto.Index(pack).Recipes.Contains(id), Is.True);
            var recipe = proto.Index(id);
            Assert.That(recipe.Entities["BlankMediPen"], Is.EqualTo(1));
            Assert.That(recipe.Reagents[serum], Is.EqualTo(FixedPoint2.New(50)));
            Assert.That(recipe.Result, Is.EqualTo(new EntProtoId("WGStemCellSerumInjector")));

            var pen = entities.SpawnAttachedTo(recipe.Result, map.GridCoords);
            var solutions = server.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(pen, "pen", out _, out var contents), Is.True);
            Assert.That(contents!.GetTotalPrototypeQuantity(serum), Is.EqualTo(FixedPoint2.New(50)));
            var mob = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.System<WGBioAugmentSystem>().Restore(mob, "Bio:0:2:0:0:WGChitinousDermis=1");
            var reserve = entities.GetComponent<WGBioHostComponent>(mob).Reserve;
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(mob, pen), Is.True);
            entities.EventBus.RaiseLocalEvent(pen, new UseInHandEvent(mob));
            Assert.That(contents.Volume, Is.EqualTo(FixedPoint2.Zero));
            Assert.That(reserve.Fuel, Is.EqualTo(50 * WGBioReserve.Units));
            entities.EventBus.RaiseLocalEvent(pen, new UseInHandEvent(mob));
            Assert.That(reserve.Fuel, Is.EqualTo(50 * WGBioReserve.Units), "An empty pen must not refill again.");
            Assert.That(reserve.EmptyTicks, Is.Zero);
            Assert.That(entities.GetComponent<WGBioStatusComponent>(mob).State, Is.EqualTo(reserve.Pack()));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SerumRequiresHeatAndDoesNotConsumeCentrifugedBloodProducts()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            const string serum = "WGStemCellSerum";
            var solutions = server.System<SharedSolutionContainerSystem>();
            var beaker = entities.SpawnAttachedTo("Beaker", map.GridCoords);
            Assert.That(solutions.TryGetSolution(beaker, "beaker", out var batch, out var liquid), Is.True);
            var centrifuge = entities.SpawnAttachedTo("MachineCentrifuge", map.GridCoords);
            Assert.That(solutions.TryAddReagent(batch!.Value, "Blood", 20), Is.True);
            solutions.UpdateChemicals(batch.Value, mixerComponent: entities.GetComponent<ReactionMixerComponent>(centrifuge));
            Assert.That(liquid!.GetTotalPrototypeQuantity("Iron"), Is.EqualTo(FixedPoint2.New(0.5f)));
            Assert.That(liquid.GetTotalPrototypeQuantity(serum), Is.EqualTo(FixedPoint2.Zero));

            solutions.RemoveAllSolution(batch.Value);
            foreach (var ingredient in new[] { "Protein", "Sugar", "Iron" })
                Assert.That(solutions.TryAddReagent(batch.Value, ingredient, 5), Is.True);
            solutions.SetTemperature(batch.Value, 349.9f);
            Assert.That(liquid.GetTotalPrototypeQuantity(serum), Is.EqualTo(FixedPoint2.Zero));
            solutions.SetTemperature(batch.Value, 350f);
            Assert.That(liquid.GetTotalPrototypeQuantity(serum), Is.EqualTo(FixedPoint2.New(15)));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OnlyTheSerumMedipenRefillsTheHost()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        WGBioReserve state = default!;
        Solution liquid = default!;
        EntityUid mob = default;
        await server.WaitAssertion(() =>
        {
            var solutions = server.System<SharedSolutionContainerSystem>();
            var beaker = entities.SpawnAttachedTo("WGStemCellSerumBeaker", map.GridCoords);
            Assert.That(solutions.TryGetSolution(beaker, "beaker", out var batch, out var contents), Is.True);
            liquid = contents!;
            solutions.SplitSolution(batch!.Value, 45);
            mob = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.System<WGBioAugmentSystem>().Restore(mob, "Bio:0:3:0:0:WGChitinousDermis=1");
            state = entities.GetComponent<WGBioHostComponent>(mob).Reserve;
            var blood = server.System<BloodstreamSystem>();
            Assert.That(blood.TryAddToChemicals(mob, new Solution("WGBlackGoo", 5)), Is.True);
            Assert.That(state.Fuel, Is.Zero);

            var hypo = entities.SpawnAttachedTo("Hypospray", map.GridCoords);
            Assert.That(solutions.TryGetSolution(hypo, "hypospray", out var tank, out var dose), Is.True);
            Assert.That(solutions.TryAddReagent(tank!.Value, "WGStemCellSerum", 5), Is.True);
            entities.EventBus.RaiseLocalEvent(hypo, new UseInHandEvent(mob));
            Assert.That(dose!.Volume, Is.EqualTo(FixedPoint2.Zero));
            Assert.That(state.Fuel, Is.Zero);

            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(mob, beaker), Is.True);
            entities.EventBus.RaiseLocalEvent(beaker, new UseInHandEvent(mob));
        });
        await PoolManager.WaitUntil(server, () => liquid.Volume == 0, 180);
        await server.WaitAssertion(() =>
        {
            Assert.That(liquid.Volume, Is.EqualTo(FixedPoint2.Zero));
            Assert.That(state.Fuel, Is.Zero);
            Assert.That(state.EmptyTicks, Is.EqualTo(3));
            entities.EnsureComponent<WGHemophageComponent>(mob);
            var medic = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var pen = entities.SpawnAttachedTo("WGStemCellSerumInjector", map.GridCoords);
            var inject = new AfterInteractEvent(medic, pen, mob, map.GridCoords, true);
            entities.EventBus.RaiseLocalEvent(pen, inject);
            Assert.That(state.Fuel, Is.EqualTo(50 * WGBioReserve.Units));
            Assert.That(state.EmptyTicks, Is.Zero);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RoyalJellyExtendsBlackGooOutsideTheBody()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var solutions = server.System<SharedSolutionContainerSystem>();
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            const string goo = "WGBlackGoo";
            const string jelly = "WGXenoRoyalJelly";
            var jar = entities.SpawnAttachedTo("WGXenoRoyalJellyJar", map.GridCoords);
            var vial = entities.SpawnAttachedTo("BaseChemistryEmptyVial", map.GridCoords);
            Assert.That(solutions.TryGetDrainableSolution(jar, out var source, out var contents), Is.True);
            Assert.That(contents!.GetTotalPrototypeQuantity(jelly), Is.EqualTo(FixedPoint2.New(10)));
            Assert.That(solutions.TryGetDrainableSolution(vial, out var batch, out var liquid), Is.True);
            Assert.That(solutions.TryAddReagent(batch!.Value, goo, 15), Is.True);
            Assert.That(solutions.TryAddSolution(batch.Value, solutions.SplitSolution(source!.Value, 10)), Is.True);
            Assert.That(liquid!.GetTotalPrototypeQuantity(goo), Is.EqualTo(FixedPoint2.New(25)));
            Assert.That(liquid.Volume, Is.EqualTo(FixedPoint2.New(25)));
            Assert.That(liquid.GetPurity(goo), Is.GreaterThanOrEqualTo(Solution.StandardPurityThreshold));

            solutions.RemoveAllSolution(batch.Value);
            Assert.That(solutions.TryAddReagent(batch.Value, jelly, 10), Is.True);
            Assert.That(liquid.GetTotalPrototypeQuantity(goo), Is.EqualTo(FixedPoint2.Zero));
            Assert.That(solutions.TryAddReagent(batch.Value, goo, FixedPoint2.New(0.5f)), Is.True);
            Assert.That(liquid.GetTotalPrototypeQuantity(goo), Is.EqualTo(FixedPoint2.New(10.5f)));
            Assert.That(liquid.GetTotalPrototypeQuantity(jelly), Is.EqualTo(FixedPoint2.Zero));

            var mob = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.System<WGBioAugmentSystem>().Restore(mob, "Bio:1200:0:0:0:WGChitinousDermis=1");
            Assert.That(server.System<BloodstreamSystem>().TryAddToChemicals(mob, new Solution(jelly, 5)), Is.True);
            Assert.That(solutions.TryGetSolution(mob, "chemicals", out _, out var blood), Is.True);
            Assert.That(blood!.GetTotalPrototypeQuantity(goo), Is.EqualTo(FixedPoint2.Zero));
            Assert.That(entities.GetComponent<WGBioHostComponent>(mob).Reserve.Fuel, Is.EqualTo(10 * WGBioReserve.Units));
            Assert.That(blood.GetTotalPrototypeQuantity(jelly), Is.EqualTo(FixedPoint2.New(5)));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GrindXenonidSpecimens()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var containers = server.System<SharedContainerSystem>();
        var solutions = server.System<SharedSolutionContainerSystem>();
        var map = await pair.CreateTestMap();
        var cavern = await pair.CreateTestMap();
        var batches = new List<(EntityUid Grinder, EntityUid Specimen, EntityUid Output, float Yield)>();
        await server.WaitAssertion(() =>
        {
            var mob = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var xeno = entities.SpawnAttachedTo("CMXenoWarrior", map.GridCoords);
            entities.RemoveComponent<RMCGibOnDeathComponent>(xeno);
            server.System<MobStateSystem>().ChangeMobState(xeno, MobState.Dead);
            var spoils = entities.GetComponent<WGXenoSpoilsComponent>(xeno);
            var system = server.System<WGXenoSpoilsSystem>();
            Assert.That(system.Dissect((xeno, spoils)), Is.Not.Null);
            Assert.That(system.Dissect((xeno, spoils)), Is.Null);

            void Grind(EntityUid specimen, string vessel, float expected)
            {
                var grinder = entities.SpawnAttachedTo("KitchenReagentGrinder", map.GridCoords);
                var output = entities.SpawnAttachedTo(vessel, map.GridCoords);
                var slot = containers.GetContainer(grinder, SharedReagentGrinder.BeakerSlotId);
                Assert.That(containers.Insert(output, slot), Is.True);
                var insert = new InteractUsingEvent(mob, specimen, grinder, map.GridCoords);
                entities.EventBus.RaiseLocalEvent(grinder, insert);
                Assert.That(insert.Handled, Is.True);
                entities.GetComponent<ApcPowerReceiverComponent>(grinder).Powered = true;
                var start = new ReagentGrinderStartMessage(GrinderProgram.Grind);
                entities.EventBus.RaiseLocalEvent(grinder, start);
                batches.Add((grinder, specimen, output, expected));
            }

            var blood = entities.EntityQuery<WGXenoSampleComponent>().Single().Owner;
            Grind(blood, "BaseChemistryEmptyVial", 15);
            entities.EnsureComponent<WGWildHiveRangeComponent>(cavern.MapUid);
            var early = entities.SpawnAttachedTo("CMXenoWarrior", cavern.GridCoords);
            entities.RemoveComponent<RMCGibOnDeathComponent>(early);
            var states = server.System<MobStateSystem>();
            states.ChangeMobState(early, MobState.Dead);
            var revived = entities.SpawnAttachedTo("CMXenoWarrior", cavern.GridCoords);
            entities.RemoveComponent<RMCGibOnDeathComponent>(revived);
            states.ChangeMobState(revived, MobState.Dead);
            states.ChangeMobState(revived, MobState.Alive);
            server.CfgMan.SetCVar(WGXenoCVars.HiveMaturationSeconds, 0);
            server.System<SharedTransformSystem>().SetCoordinates(early, map.GridCoords);
            var heart = system.Dissect((early, entities.GetComponent<WGXenoSpoilsComponent>(early)));
            Assert.That(heart, Is.Not.Null);
            Grind(heart!.Value, "Beaker", 3.5f);
            Grind(entities.EntityQuery<WGXenoSampleComponent>().Single(c => c.Owner != blood).Owner, "Beaker", 1.5f);
            states.ChangeMobState(revived, MobState.Dead);
            var mature = system.Dissect((revived, entities.GetComponent<WGXenoSpoilsComponent>(revived)));
            Assert.That(mature, Is.Not.Null);
            Grind(mature!.Value, "Beaker", 35);
            Grind(entities.SpawnAttachedTo("WGXenoPlasmaSample", map.GridCoords), "Beaker", 40);
            Grind(entities.SpawnAttachedTo("WGXenoHeartSpecimenT1", map.GridCoords), "BaseChemistryEmptyVial", 15);
            Grind(entities.SpawnAttachedTo("WGXenoHeartSpecimenT2", map.GridCoords), "Beaker", 35);
            Grind(entities.SpawnAttachedTo("WGXenoHeartSpecimenT3", map.GridCoords), "LargeBeaker", 75);
            Grind(entities.SpawnAttachedTo("WGXenoHeartSpecimenTQ", map.GridCoords), "BluespaceBeaker", 200);
            Grind(entities.SpawnAttachedTo("WGXenoHeartBloodQueen", map.GridCoords), "BluespaceBeaker", 350);
            Grind(entities.SpawnAttachedTo("WGXenoHeartSpecimenT3", map.GridCoords), "Beaker", 0);
        });
        await pair.RunTicksSync(320);
        await server.WaitAssertion(() =>
        {
            foreach (var (grinder, specimen, output, expected) in batches)
            {
                Assert.That(solutions.TryGetDrainableSolution(output, out _, out var liquid), Is.True);
                Assert.That(liquid!.GetTotalPrototypeQuantity("WGBlackGoo"), Is.EqualTo(FixedPoint2.New(expected)));
                Assert.That(entities.Deleted(specimen), Is.EqualTo(expected > 0));
                entities.DeleteEntity(grinder);
            }
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RejectionAfterDepletion()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var bio = server.System<WGBioAugmentSystem>();
        var life = server.System<WolfmedLifeSystem>();
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var mob = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            bio.Restore(mob, "Bio:0:9:0:0:WGChitinousDermis=1");
            var host = entities.GetComponent<WGBioHostComponent>(mob);
            bio.Metabolize(mob, host);
            Assert.That(entities.GetComponent<WGBioStatusComponent>(mob).Weak, Is.True);
            host.Reserve.EmptyTicks = 29;
            bio.Metabolize(mob, host);
            Assert.That(life.InArrest(mob), Is.True);
            UseSerumPen(entities, mob);
            Assert.That(entities.GetComponent<WGBioStatusComponent>(mob).Weak, Is.False);
            Assert.That(life.InArrest(mob), Is.True, "Refilling should not reverse existing cardiac arrest.");
            entities.DeleteEntity(mob);
        });
        await pair.CleanReturnAsync();
    }
}
