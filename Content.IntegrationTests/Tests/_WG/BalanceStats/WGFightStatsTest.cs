#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._DV.Execution;
using Content.Server._WG.BalanceStats;
using Content.Server._WG.Wolfmed.Consciousness;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Database;
using Content.Server.Explosion.EntitySystems;
using Content.Server.GameTicking;
using Content.Server.Projectiles;
using Content.Shared._Mono.PersonalShield;
using Content.Shared._WG.BalanceStats;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Projectiles;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Hitscan.Events;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.BalanceStats;

/// <summary>Fights are counted under the right weapon, target and armor, credited to the right weapon, and stored without names.</summary>
[TestFixture]
[TestOf(typeof(WGFightStatsSystem))]
public sealed class WGFightStatsTest
{
    private const string Dummy = "WGFightStatsDummy";
    private const string Beam = "WGFightStatsBeam";
    private const string Bomb = "WGFightStatsBomb";
    private const string Knife = "CombatKnife";
    private const string Pistol = "WeaponPistolMk58";
    private const string Bullet = "Bullet9x19mmFMJ";
    private const string Hardsuit = "ClothingOuterHardsuitBasic";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGFightStatsDummy
  components:
  - type: Damageable
    damageContainer: Biological
  - type: MobState
  - type: MobThresholds
    thresholds:
      0: Alive
      100: Critical
      200: Dead

- type: entity
  id: WGFightStatsBeam
  components:
  - type: HitscanBasicDamage
    damage:
      types:
        Heat: 10

- type: entity
  id: WGFightStatsBomb
";

    private static WGFightStatsSystem Fresh(TestPair pair)
    {
        // Off and on again drops what earlier tests on the pair left.
        var cfg = pair.Server.ResolveDependency<IConfigurationManager>();
        cfg.SetCVar(WGBalanceStatsCVars.Stats, false);
        cfg.SetCVar(WGBalanceStatsCVars.Stats, true);
        return pair.Server.System<WGFightStatsSystem>();
    }

    private static DamageSpecifier Blunt(int amount)
    {
        return new DamageSpecifier { DamageDict = new Dictionary<string, FixedPoint2> { ["Blunt"] = amount } };
    }

    /// <summary>A person with a mind, as a player's character is, in a hardsuit.</summary>
    private static EntityUid SuitedPlayer(IEntityManager entities, EntityCoordinates at)
    {
        var body = entities.SpawnAttachedTo("MobHuman", at);
        var minds = entities.System<SharedMindSystem>();
        minds.TransferTo(minds.CreateMind(null), body);
        var suit = entities.SpawnAttachedTo(Hardsuit, at);
        Assert.That(entities.System<InventorySystem>().TryEquip(body, suit, "outerClothing", silent: true, force: true));
        return body;
    }

    private static EntityUid Armed(IEntityManager entities, EntityCoordinates at, string weapon, out EntityUid held)
    {
        var body = entities.SpawnAttachedTo("MobHuman", at);
        held = entities.SpawnAttachedTo(weapon, at);
        Assert.That(entities.System<SharedHandsSystem>().TryPickup(body, held, checkActionBlocker: false, animate: false));
        return body;
    }

    /// <summary>A place on the test grid's first or second tile, with floor under both.</summary>
    private static EntityCoordinates At(IEntityManager entities, TestMapData map, int x)
    {
        entities.System<SharedMapSystem>().SetTile(map.Grid, new Vector2i(x, 0), map.Tile.Tile);
        return new EntityCoordinates(map.Grid, x + 0.5f, 0.5f);
    }

    private static void AssertSuitedPlayer(WGFightKey key)
    {
        Assert.Multiple(() =>
        {
            Assert.That(key.Target, Is.EqualTo(WGFightTarget.Player));
            Assert.That(key.Outer, Is.EqualTo(Hardsuit));
            Assert.That(key.Hardsuit, Is.True);
            Assert.That(key.Side, Is.EqualTo(WGFightSide.Npc));
            Assert.That(key.Species, Is.EqualTo("Human"));
        });
    }

    [Test]
    public async Task MeleeCountsTheBlade()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await WolfmedGameTest.CreateTestMap(pair);
        EntityUid attacker = default, knife = default, victim = default;

        await server.WaitPost(() =>
        {
            attacker = Armed(entities, At(entities, map, 0), Knife, out knife);
            victim = SuitedPlayer(entities, At(entities, map, 1));
            entities.System<SharedCombatModeSystem>().SetInCombatMode(attacker, true);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var stats = Fresh(pair);
            var melee = entities.GetComponent<MeleeWeaponComponent>(knife);
            melee.NextAttack = server.ResolveDependency<IGameTiming>().CurTime;
            Assert.That(entities.System<SharedMeleeWeaponSystem>().AttemptLightAttack(attacker, knife, melee, victim), "No swing was made.");

            var row = stats.Tallies().Single();
            Assert.That((row.Key.Weapon, row.Key.Ammo, row.Key.Kind), Is.EqualTo((Knife, "", WGFightKind.Melee)));
            AssertSuitedPlayer(row.Key);
            Assert.That(row.Hits, Is.EqualTo(1));
            Assert.That(row.Damage, Is.EqualTo(entities.GetComponent<DamageableComponent>(victim).TotalDamage.Double()).Within(0.5),
                "The damage should be what was left of it after the suit.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GunCountsTheGunAndItsRound()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await WolfmedGameTest.CreateTestMap(pair);

        await server.WaitAssertion(() =>
        {
            var stats = Fresh(pair);
            var attacker = Armed(entities, map.GridCoords, Pistol, out var gun);
            var victim = SuitedPlayer(entities, map.GridCoords);

            // Two bullets in one tick are one use, as a shotgun's pellets are.
            for (var i = 0; i < 2; i++)
            {
                var shot = entities.SpawnAttachedTo(Bullet, map.GridCoords);
                var projectile = entities.GetComponent<ProjectileComponent>(shot);
                projectile.Shooter = attacker;
                projectile.Weapon = gun;
                entities.System<ProjectileSystem>().ProjectileCollide((shot, projectile, entities.GetComponent<PhysicsComponent>(shot)), victim);
            }

            var row = stats.Tallies().Single();
            Assert.That((row.Key.Weapon, row.Key.Ammo, row.Key.Kind), Is.EqualTo((Pistol, Bullet, WGFightKind.Gun)));
            AssertSuitedPlayer(row.Key);
            Assert.That(row.Hits, Is.EqualTo(1));
            Assert.That(row.Damage, Is.GreaterThan(0));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HitscanCountsTheGunAndItsHolder()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await WolfmedGameTest.CreateTestMap(pair);

        await server.WaitAssertion(() =>
        {
            var stats = Fresh(pair);
            Armed(entities, map.GridCoords, Pistol, out var gun);
            var victim = SuitedPlayer(entities, map.GridCoords);
            var beam = entities.SpawnAttachedTo(Beam, map.GridCoords);
            var fired = new HitscanRaycastFiredEvent
            {
                FromCoordinates = map.GridCoords,
                HitEntities = new HashSet<EntityUid> { victim },
                Gun = gun,
                DistanceTried = 5f,
            };
            entities.EventBus.RaiseLocalEvent(beam, ref fired);

            var row = stats.Tallies().Single();
            Assert.That((row.Key.Weapon, row.Key.Ammo, row.Key.Kind), Is.EqualTo((Pistol, Beam, WGFightKind.Hitscan)));
            AssertSuitedPlayer(row.Key);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ThrownItemCountsAsThrown()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await WolfmedGameTest.CreateTestMap(pair);

        await server.WaitAssertion(() =>
        {
            var stats = Fresh(pair);
            var attacker = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var victim = SuitedPlayer(entities, map.GridCoords);
            var knife = entities.SpawnAttachedTo(Knife, map.GridCoords);
            var thrown = entities.EnsureComponent<ThrownItemComponent>(knife);
            thrown.Thrower = attacker;
            entities.EventBus.RaiseLocalEvent(knife, new ThrowDoHitEvent(knife, victim, thrown));

            var row = stats.Tallies().Single();
            Assert.That((row.Key.Weapon, row.Key.Kind), Is.EqualTo((Knife, WGFightKind.Thrown)));
            AssertSuitedPlayer(row.Key);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A blast is credited to the bomb and whoever set it off, though the bomb is gone by then.</summary>
    [Test]
    public async Task ExplosionCountsTheBomb()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await WolfmedGameTest.CreateTestMap(pair);
        var before = 0d;
        WGFightStatsSystem stats = default!;
        EntityUid victim = default;

        await server.WaitPost(() =>
        {
            stats = Fresh(pair);
            // Far from the blast.
            var attacker = entities.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(60f, 0f)));
            victim = SuitedPlayer(entities, map.GridCoords);
            before = entities.GetComponent<DamageableComponent>(victim).TotalDamage.Double();
            var bomb = entities.SpawnAttachedTo(Bomb, map.GridCoords);
            entities.System<ExplosionSystem>().QueueExplosion(bomb, "Default", 60f, 5f, 20f, user: attacker);
            entities.DeleteEntity(bomb);
        });
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            var row = stats.Tallies().Single();
            Assert.That((row.Key.Weapon, row.Key.Kind), Is.EqualTo((Bomb, WGFightKind.Explosion)));
            AssertSuitedPlayer(row.Key);
            Assert.That(row.Hits, Is.EqualTo(1));
            Assert.That(row.Damage, Is.GreaterThan(0));
            Assert.That(entities.GetComponent<DamageableComponent>(victim).TotalDamage.Double(), Is.GreaterThan(before));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The weapon with the most damage in the last 30 seconds gets the credit, not the last hit and not an old one.</summary>
    [TestCase(false, Knife)]
    [TestCase(true, "Spear")]
    public async Task MostDamageInTheLastHalfMinutePutsThemDown(bool wait, string expected)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await WolfmedGameTest.CreateTestMap(pair);
        var timing = server.ResolveDependency<IGameTiming>();
        WGFightStatsSystem stats = default!;
        EntityUid first = default, knife = default, second = default, spear = default, crowbar = default, dummy = default;

        void Hit(EntityUid who, EntityUid with, int amount)
        {
            entities.System<DamageableSystem>().TryChangeDamage(dummy, Blunt(amount), true, origin: who, tool: with);
        }

        await server.WaitPost(() =>
        {
            stats = Fresh(pair);
            first = Armed(entities, map.GridCoords, Knife, out knife);
            second = Armed(entities, map.GridCoords, "Spear", out spear);
            crowbar = entities.SpawnAttachedTo("Crowbar", map.GridCoords);
            dummy = entities.SpawnAttachedTo(Dummy, map.GridCoords);
            Hit(first, knife, 60);
        });

        await pair.RunTicksSync(wait ? (int) (timing.TickRate * 32) : 5);
        await server.WaitPost(() =>
        {
            Hit(second, spear, 25);
            Hit(second, crowbar, 15);
            Assert.That(entities.GetComponent<MobStateComponent>(dummy).CurrentState, Is.EqualTo(MobState.Critical));
        });
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            var rows = stats.Tallies();
            Assert.That(rows, Has.Count.EqualTo(3));
            Assert.That(rows.All(r => r.Key.Target == WGFightTarget.Mob));
            Assert.That(rows.Single(r => r.Downs > 0).Key.Weapon, Is.EqualTo(expected));
            Assert.That(rows.Sum(r => r.Downs), Is.EqualTo(1));
            Assert.That(rows.Sum(r => r.Kills), Is.Zero);

            // Finishing them is a kill, and the hit that does it counts, but they were already down.
            Hit(second, crowbar, 110);
            Hit(second, crowbar, 10);
        });
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            var rows = stats.Tallies();
            var finisher = rows.Single(r => r.Key.Weapon == "Crowbar");
            Assert.That(finisher.Kills, Is.EqualTo(1));
            Assert.That(finisher.Damage, Is.GreaterThanOrEqualTo(125));
            Assert.That(rows.Sum(r => r.Downs), Is.EqualTo(1));
        });

        // A corpse is nobody to fight.
        var after = 0d;
        await server.WaitPost(() =>
        {
            after = stats.Tallies().Sum(r => r.Damage);
            Hit(first, knife, 10);
        });
        await server.WaitAssertion(() => Assert.That(stats.Tallies().Sum(r => r.Damage), Is.EqualTo(after)));

        await pair.CleanReturnAsync();
    }

    /// <summary>Under Wolfmed going Downed is being put down, and passing out after that isn't a second time.</summary>
    [Test]
    public async Task DownedCountsOnceAndAnExecutionNotAtAll()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await WolfmedGameTest.CreateTestMap(pair);
        WGFightStatsSystem stats = default!;
        EntityUid attacker = default, knife = default, fighter = default, victim = default;

        await server.WaitPost(() =>
        {
            attacker = Armed(entities, map.GridCoords, Knife, out knife);
            fighter = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            victim = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
        });
        await pair.RunTicksSync(5);

        await server.WaitPost(() =>
        {
            stats = Fresh(pair);
            var damage = entities.System<DamageableSystem>();
            damage.TryChangeDamage(fighter, Blunt(5), origin: attacker, tool: knife);
            entities.System<WolfmedConsciousnessSystem>().SetExternalPressure(fighter, "wg-fight-stats-test", 0.71f);
        });
        await pair.RunTicksSync(2);
        await server.WaitPost(() =>
            entities.System<WolfmedConsciousnessSystem>().SetExternalPressure(fighter, "wg-fight-stats-test", 1.5f));
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<MobStateComponent>(fighter).CurrentState, Is.EqualTo(MobState.Critical));
            var row = stats.Tallies().Single();
            Assert.That((row.Key.Weapon, row.Key.Target, row.Downs, row.Kills), Is.EqualTo((Knife, WGFightTarget.Npc, 1, 0)));

            entities.System<DamageableSystem>().TryChangeDamage(victim, Blunt(5), origin: attacker, tool: knife);
            Assert.That(entities.System<WolfmedDyingActionsSystem>().EndDeliberately(victim));
        });
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<MobStateComponent>(victim).CurrentState, Is.EqualTo(MobState.Dead));
            var row = stats.Tallies().Single();
            Assert.That((row.Hits, row.Downs, row.Kills), Is.EqualTo((2, 1, 0)), "An execution is no win for the weapon.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A death belongs to the weapon that put them down, minutes later and whatever finishes them.</summary>
    [Test]
    public async Task DeathMinutesAfterTheFallCounts()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await WolfmedGameTest.CreateTestMap(pair);
        WGFightStatsSystem stats = default!;
        EntityUid attacker = default, knife = default, dummy = default, person = default;

        await server.WaitPost(() =>
        {
            attacker = Armed(entities, map.GridCoords, Knife, out knife);
            person = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            dummy = entities.SpawnAttachedTo(Dummy, map.GridCoords);
        });
        await pair.RunTicksSync(5);

        await server.WaitPost(() =>
        {
            stats = Fresh(pair);
            var damage = entities.System<DamageableSystem>();
            damage.TryChangeDamage(dummy, Blunt(110), true, origin: attacker, tool: knife);
            damage.TryChangeDamage(person, Blunt(5), origin: attacker, tool: knife);
            entities.System<WolfmedConsciousnessSystem>().SetExternalPressure(person, "wg-fight-stats-test", 0.71f);
        });
        await server.WaitRunTicks(pair.SecondsToTicks(240));

        await server.WaitAssertion(() =>
        {
            Assert.That(stats.Tallies().Select(r => (r.Downs, r.Kills)), Is.EqualTo(new[] { (1, 0), (1, 0) }));
            entities.System<DamageableSystem>().TryChangeDamage(dummy, Blunt(100), true);
            Assert.That(entities.System<WolfmedLifeSystem>().Kill(person));
        });
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            var rows = stats.Tallies();
            Assert.That(rows.Select(r => r.Key.Target), Is.EquivalentTo(new[] { WGFightTarget.Mob, WGFightTarget.Npc }));
            Assert.That(rows.Select(r => (r.Downs, r.Kills)), Is.EqualTo(new[] { (1, 1), (1, 1) }));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GettingUpEndsTheClaim()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await WolfmedGameTest.CreateTestMap(pair);
        WGFightStatsSystem stats = default!;
        EntityUid dummy = default;

        await server.WaitPost(() =>
        {
            stats = Fresh(pair);
            var attacker = Armed(entities, map.GridCoords, Knife, out var knife);
            dummy = entities.SpawnAttachedTo(Dummy, map.GridCoords);
            entities.System<DamageableSystem>().TryChangeDamage(dummy, Blunt(110), true, origin: attacker, tool: knife);
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            entities.System<DamageableSystem>().TryChangeDamage(dummy, Blunt(-60), true);
            Assert.That(entities.GetComponent<MobStateComponent>(dummy).CurrentState, Is.EqualTo(MobState.Alive));
        });
        await server.WaitRunTicks(pair.SecondsToTicks(32));

        await server.WaitAssertion(() =>
        {
            entities.System<DamageableSystem>().TryChangeDamage(dummy, Blunt(200), true);
            Assert.That(entities.GetComponent<MobStateComponent>(dummy).CurrentState, Is.EqualTo(MobState.Dead));
        });
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            var row = stats.Tallies().Single();
            Assert.That((row.Downs, row.Kills), Is.EqualTo((1, 0)));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A finishing blow by another weapon takes the kill only if it did more than the one that put them down.</summary>
    [TestCase(110, 0, Knife)]
    [TestCase(60, 50, "Crowbar")]
    public async Task FinishingBlowHasToOutdoTheFall(int cut, int other, string expected)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await WolfmedGameTest.CreateTestMap(pair);
        WGFightStatsSystem stats = default!;
        EntityUid finisher = default, crowbar = default, dummy = default;

        await server.WaitPost(() =>
        {
            stats = Fresh(pair);
            var attacker = Armed(entities, map.GridCoords, Knife, out var knife);
            finisher = Armed(entities, map.GridCoords, "Crowbar", out crowbar);
            dummy = entities.SpawnAttachedTo(Dummy, map.GridCoords);
            var damage = entities.System<DamageableSystem>();
            damage.TryChangeDamage(dummy, Blunt(cut), true, origin: attacker, tool: knife);
            if (other > 0)
                damage.TryChangeDamage(dummy, Blunt(other), true);
        });
        // Long enough that only the fall ties the first weapon to the death.
        await server.WaitRunTicks(pair.SecondsToTicks(32));

        await server.WaitAssertion(() =>
        {
            entities.System<DamageableSystem>().TryChangeDamage(dummy, Blunt(100), true, origin: finisher, tool: crowbar);
            Assert.That(entities.GetComponent<MobStateComponent>(dummy).CurrentState, Is.EqualTo(MobState.Dead));
        });
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            var rows = stats.Tallies();
            Assert.That(rows.Single(r => r.Downs > 0).Key.Weapon, Is.EqualTo(Knife));
            Assert.That(rows.Single(r => r.Kills > 0).Key.Weapon, Is.EqualTo(expected));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A gun execution of a target without wounds leaves the weapon that put it down without the kill.</summary>
    [Test]
    public async Task GunExecutionIsNobodysKill()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await WolfmedGameTest.CreateTestMap(pair);
        WGFightStatsSystem stats = default!;
        EntityUid executioner = default, gun = default, dummy = default;

        await server.WaitPost(() =>
        {
            stats = Fresh(pair);
            executioner = Armed(entities, map.GridCoords, Pistol, out gun);
            // A pistol spawns with its bolt open and only clicks.
            if (entities.TryGetComponent(gun, out ChamberMagazineAmmoProviderComponent? chamber))
                entities.System<SharedGunSystem>().SetBoltClosed(gun, chamber, true);

            var attacker = Armed(entities, map.GridCoords, Knife, out var knife);
            dummy = entities.SpawnAttachedTo(Dummy, map.GridCoords);
            entities.System<DamageableSystem>().TryChangeDamage(dummy, Blunt(150), true, origin: attacker, tool: knife);
        });
        // A gun just taken in hand can't fire for a moment.
        await pair.RunSeconds(3);

        await server.WaitAssertion(() =>
            Assert.That(entities.System<ExecutionSystem>().StartConfirmedExecution((gun, entities.GetComponent<GunComponent>(gun)), dummy, executioner)));
        await pair.RunSeconds(8);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<MobStateComponent>(dummy).CurrentState, Is.EqualTo(MobState.Dead), "The execution didn't kill.");
            var row = stats.Tallies().Single();
            Assert.That((row.Key.Weapon, row.Downs, row.Kills), Is.EqualTo((Knife, 1, 0)));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CreatureBitesUnderItsOwnNameAndNobodyHurtsThemselves()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await WolfmedGameTest.CreateTestMap(pair);

        await server.WaitAssertion(() =>
        {
            var stats = Fresh(pair);
            var carp = entities.SpawnAttachedTo("MobCarp", At(entities, map, 0));
            var victim = SuitedPlayer(entities, At(entities, map, 1));
            entities.System<SharedCombatModeSystem>().SetInCombatMode(carp, true);
            var bite = entities.GetComponent<MeleeWeaponComponent>(carp);
            bite.NextAttack = server.ResolveDependency<IGameTiming>().CurTime;
            Assert.That(entities.System<SharedMeleeWeaponSystem>().AttemptLightAttack(carp, carp, bite, victim), "The carp didn't bite.");

            var knife = entities.SpawnAttachedTo(Knife, map.GridCoords);
            entities.System<DamageableSystem>().TryChangeDamage(victim, Blunt(5), origin: victim, tool: knife);

            var row = stats.Tallies().Single();
            Assert.That((row.Key.Weapon, row.Key.Kind, row.Key.Side, row.Key.Species), Is.EqualTo(("MobCarp", WGFightKind.Natural, WGFightSide.Npc, "")));
            Assert.That((row.Key.Target, row.Key.Outer), Is.EqualTo((WGFightTarget.Player, Hardsuit)));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A field that can't hold a whole shot deals the rest anew. That is still one hit, counted once.</summary>
    [Test]
    public async Task ShotThroughAnEmptyingShieldCountsOnce()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await WolfmedGameTest.CreateTestMap(pair);
        EntityUid attacker = default, victim = default, emitter = default;

        await server.WaitAssertion(() =>
        {
            attacker = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            victim = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            emitter = entities.SpawnAttachedTo("WGEnergyShieldCivilian", map.GridCoords);
            Assert.That(entities.System<InventorySystem>().TryEquip(victim, emitter, "neck", silent: true, force: true));
            Assert.That(entities.System<ItemToggleSystem>().TryActivate(emitter, victim, predicted: false));
        });
        await pair.RunTicksSync(300);

        await server.WaitAssertion(() =>
        {
            var stats = Fresh(pair);
            entities.GetComponent<PersonalShieldComponent>(emitter).Runtime.Charge = 5f;
            var before = entities.GetComponent<DamageableComponent>(victim).TotalDamage;
            var bullet = entities.SpawnAttachedTo(Bullet, map.GridCoords);
            entities.System<DamageableSystem>().TryChangeDamage(victim,
                new DamageSpecifier { DamageDict = new Dictionary<string, FixedPoint2> { ["Piercing"] = 20 } },
                origin: attacker, tool: bullet);

            var row = stats.Tallies().Single();
            var landed = entities.GetComponent<DamageableComponent>(victim).TotalDamage - before;
            Assert.That(row.Hits, Is.EqualTo(1));
            Assert.That(row.Damage, Is.EqualTo(landed.Double()).Within(0.5));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WrittenAtRoundEndAndReadAgain()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { DummyTicker = false, Connected = true, Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await WolfmedGameTest.CreateTestMap(pair);
        var ticker = server.System<GameTicker>();
        var db = server.ResolveDependency<IServerDbManager>();
        WGFightStatsSystem stats = default!;
        var round = 0;
        Task flush = Task.CompletedTask;

        await server.WaitPost(() =>
        {
            stats = Fresh(pair);
            round = ticker.RoundId;
            var attacker = Armed(entities, map.GridCoords, Knife, out var knife);
            var dummy = entities.SpawnAttachedTo(Dummy, map.GridCoords);
            entities.System<DamageableSystem>().TryChangeDamage(dummy, Blunt(40), true, origin: attacker, tool: knife);
            flush = stats.FlushAsync();
        });
        await flush;
        Assert.That((await db.GetBalanceFightsAsync(round)).Single().Damage, Is.EqualTo(40).Within(0.01));

        await server.WaitPost(() =>
        {
            var attacker = Armed(entities, map.GridCoords, Knife, out var knife);
            var dummy = entities.SpawnAttachedTo(Dummy, map.GridCoords);
            entities.System<DamageableSystem>().TryChangeDamage(dummy, Blunt(120), true, origin: attacker, tool: knife);
            ticker.EndRound();

            // The round is over, so this one is left out.
            entities.System<DamageableSystem>().TryChangeDamage(dummy, Blunt(5), true, origin: attacker, tool: knife);
            flush = stats.FlushAsync();
        });
        await flush;

        var row = (await db.GetBalanceFightsAsync(round)).Single();
        Assert.Multiple(() =>
        {
            Assert.That(row.RoundId, Is.EqualTo(round));
            Assert.That((row.Weapon, row.Kind, row.TargetKind, row.AttackerKind, row.AttackerSpecies), Is.EqualTo((Knife, "melee", "mob", "npc", "Human")));
            Assert.That((row.Hits, row.Downs, row.Kills), Is.EqualTo((2, 1, 0)));
            Assert.That(row.Damage, Is.EqualTo(160).Within(0.01), "The second write replaces the first.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SwitchedOffWritesNothing()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { DummyTicker = false, Connected = true, Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await WolfmedGameTest.CreateTestMap(pair);
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var db = server.ResolveDependency<IServerDbManager>();
        var round = 0;
        Task flush = Task.CompletedTask;

        await server.WaitPost(() =>
        {
            var stats = Fresh(pair);
            cfg.SetCVar(WGBalanceStatsCVars.Stats, false);
            round = server.System<GameTicker>().RoundId;
            var attacker = Armed(entities, map.GridCoords, Knife, out var knife);
            var dummy = entities.SpawnAttachedTo(Dummy, map.GridCoords);
            entities.System<DamageableSystem>().TryChangeDamage(dummy, Blunt(120), true, origin: attacker, tool: knife);
            server.System<GameTicker>().EndRound();
            Assert.That(stats.Tallies(), Is.Empty);
            flush = stats.FlushAsync();
        });
        await flush;
        Assert.That(await db.GetBalanceFightsAsync(round), Is.Empty);

        await server.WaitPost(() => cfg.SetCVar(WGBalanceStatsCVars.Stats, true));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OldRowsAreDeleted()
    {
        const int old = 987_001;
        const int recent = 987_002;
        await using var pair = await PoolManager.GetServerClient();
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        var today = DateTime.UtcNow.Date;
        var tallies = new List<WGFightTally> { new(Key("Human"), 1, 10, 0, 0) };
        await db.SaveBalanceFightsAsync(old, today.AddDays(-91), tallies, new HashSet<string>());
        await db.SaveBalanceFightsAsync(recent, today.AddDays(-89), tallies, new HashSet<string>());

        await db.PruneBalanceFightsAsync(today.AddDays(-90));
        Assert.That(await db.GetBalanceFightsAsync(old), Is.Empty);
        Assert.That(await db.GetBalanceFightsAsync(recent), Has.Count.EqualTo(1));

        await db.PruneBalanceFightsAsync(today.AddDays(1));
        await pair.CleanReturnAsync();
    }

    /// <summary>Species only one or two players fought as are folded together, so a row can't point at them. NPCs keep theirs.</summary>
    [Test]
    public void RareSpeciesAreFoldedTogether()
    {
        var tallies = new List<WGFightTally>
        {
            new(Key("Human"), 3, 30, 1, 0),
            new(Key("Thaven"), 2, 20, 1, 1),
            new(Key("Skrell"), 1, 5, 0, 0),
            new(Key("Skrell") with { Side = WGFightSide.Npc }, 4, 40, 0, 0),
        };

        var rows = WGFightRows.Build(1, DateTime.UtcNow.Date, tallies, new HashSet<string> { "Thaven", "Skrell" });
        Assert.That(rows.Select(r => (r.AttackerKind, r.AttackerSpecies, r.Hits, r.Downs, r.Kills)), Is.EquivalentTo(new[]
        {
            ("player", "Human", 3, 1, 0),
            ("player", WGFightRows.Rare, 3, 1, 1),
            ("npc", "Skrell", 4, 0, 0),
        }));
    }

    private static WGFightKey Key(string species)
    {
        return new WGFightKey(Knife, string.Empty, WGFightKind.Melee, WGFightTarget.Npc, string.Empty, false, WGFightSide.Player, species, false);
    }
}
