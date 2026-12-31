using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Shared._Goobstation.Weapons.Multihit;
using Content.Shared._Mono.Claws.Components;
using Content.Server.NPC.Systems;
using Content.Shared._WG.MeleeCombat;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Gravity;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Inventory;
using Content.Shared.MouseRotator;
using Content.Shared.Movement.Components;
using Content.Shared.Standing;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Components;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.MeleeCombat;

/// <summary>Checks guard, parry, windups, modes, feints, dodges, deflections and clashes resolve as tuned.</summary>
[TestFixture]
public sealed class WGMeleeCombatTest
{
    private const string Knife = "CombatKnife";

    /// <summary>Two humans a tile apart, facing each other, in combat mode. The attacker stands south.</summary>
    private sealed class Rig
    {
        public required IEntityManager Entities;
        public required IGameTiming Timing;
        public required WGMeleeCombatSystem Combat;
        public required MapCoordinates Coords;
        public EntityUid Attacker;
        public EntityUid Defender;
        public EntityUid AttackerKnife;

        public WGMeleeCombatantComponent Att => Entities.GetComponent<WGMeleeCombatantComponent>(Attacker);
        public WGMeleeCombatantComponent Def => Entities.GetComponent<WGMeleeCombatantComponent>(Defender);
        public MeleeWeaponComponent KnifeMelee => Entities.GetComponent<MeleeWeaponComponent>(AttackerKnife);
        public float Stamina(EntityUid uid) => Entities.GetComponent<StaminaComponent>(uid).StaminaDamage;
        public FixedPoint2 Total(EntityUid uid) => Entities.GetComponent<DamageableComponent>(uid).TotalDamage;
        public TimeSpan Now => Timing.CurTime;
    }

    private static async Task<Rig> Setup(TestPair pair, bool defenderArmed = false, string defender = "MobHuman")
    {
        var server = pair.Server;
        var entities = server.ResolveDependency<IEntityManager>();
        Rig rig = null!;

        await server.WaitAssertion(() =>
        {
            entities.System<SharedMapSystem>().CreateMap(out var mapId);
            rig = new Rig
            {
                Entities = entities,
                Timing = server.ResolveDependency<IGameTiming>(),
                Combat = entities.System<WGMeleeCombatSystem>(),
                Coords = new MapCoordinates(0, 0, mapId),
            };

            var transform = entities.System<SharedTransformSystem>();
            var hands = entities.System<SharedHandsSystem>();
            var combatMode = entities.System<SharedCombatModeSystem>();

            rig.Defender = entities.Spawn(defender, rig.Coords);
            rig.Attacker = entities.Spawn("MobHuman", new MapCoordinates(0, -1, mapId));
            // Rotation 0 faces south: the defender faces the attacker, who turns north to face back.
            transform.SetWorldRotation(rig.Defender, Angle.Zero);
            transform.SetWorldRotation(rig.Attacker, new Angle(Math.PI));

            rig.AttackerKnife = entities.Spawn(Knife, rig.Coords);
            Assert.That(hands.TryPickup(rig.Attacker, rig.AttackerKnife, checkActionBlocker: false, animate: false));
            if (defenderArmed)
            {
                var knife = entities.Spawn(Knife, rig.Coords);
                Assert.That(hands.TryPickup(rig.Defender, knife, checkActionBlocker: false, animate: false));
            }

            combatMode.SetInCombatMode(rig.Attacker, true);
            combatMode.SetInCombatMode(rig.Defender, true);
        });

        await server.WaitRunTicks(5);
        return rig;
    }

    [Test]
    public async Task ParryOpensOnlyInsideTheWindow()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair);

        await pair.Server.WaitAssertion(() =>
        {
            var combat = rig.Combat;
            Assert.That(combat.TryRaiseGuard((rig.Defender, rig.Def)), "A fighter in combat mode raises guard.");
            Assert.That(rig.Def.ParryWindowEnd, Is.GreaterThan(rig.Now), "A fresh guard opens a parry window.");

            rig.Entities.System<StaminaSystem>().TakeStaminaDamage(rig.Defender, 30f);
            var parrierStamina = rig.Stamina(rig.Defender);
            var attackerStamina = rig.Stamina(rig.Attacker);
            Assert.That(combat.TryDefend(rig.Attacker, rig.Defender, rig.AttackerKnife, rig.KnifeMelee, false), "A light blow in the window is parried.");
            Assert.That(combat.IsExposed(rig.Attacker), "A parried attacker is exposed.");
            Assert.That(combat.IsAttackLocked(rig.Attacker), "A parried attacker can't attack for a moment.");
            Assert.That(rig.Stamina(rig.Attacker), Is.GreaterThan(attackerStamina), "A parry winds the attacker.");
            Assert.That(rig.Def.RiposteUntil, Is.GreaterThan(rig.Now), "A parry earns a riposte.");
            Assert.That(rig.Def.AutoDefendUntil, Is.GreaterThan(rig.Now), "A parry opens a brief 1vX auto-defend window.");
            Assert.That(rig.Def.ParryWindowEnd, Is.EqualTo(rig.Now), "A parry spends its window.");
            Assert.That(rig.Stamina(rig.Defender), Is.EqualTo(parrierStamina - 8f).Within(0.01f), "A parry gives back the raise and a little more.");
            Assert.That(rig.Def.ParryReadyAt, Is.GreaterThan(rig.Now), "The next parry needs a moment.");

            // The window's end is exclusive: a blow at that instant is only guarded.
            rig.Entities.RemoveComponent<WGMeleeStatusComponent>(rig.Attacker);
            var defenderStamina = rig.Stamina(rig.Defender);
            Assert.That(combat.TryDefend(rig.Attacker, rig.Defender, rig.AttackerKnife, rig.KnifeMelee, false), "The guard still stops the blow.");
            Assert.That(combat.IsExposed(rig.Attacker), Is.False, "A guarded blow isn't a parry.");
            Assert.That(rig.Stamina(rig.Defender), Is.GreaterThan(defenderStamina), "Guarding costs the defender stamina.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EveryRoundstartSpeciesFightsWithTheRevamp()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var factory = server.ResolveDependency<IComponentFactory>();

        await server.WaitAssertion(() =>
        {
            foreach (var species in server.ProtoMan.EnumeratePrototypes<SpeciesPrototype>())
            {
                if (!species.RoundStart)
                    continue;

                var body = server.ProtoMan.Index(species.Prototype);
                Assert.That(body.TryComp<WGMeleeCombatantComponent>(out _, factory), $"{species.ID} ({body.ID}) has no melee combatant.");
                Assert.That(body.TryComp<StaminaComponent>(out _, factory), $"{species.ID} ({body.ID}) has no stamina to spend.");
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A new stamina threshold has the tired speed looked at on the next update, as spent stamina does.</summary>
    [Test]
    public async Task AChangedStaminaThresholdIsNoticed()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair);
        await pair.Server.WaitRunTicks(5);
        await pair.Server.WaitAssertion(() =>
        {
            var combatant = rig.Entities.GetComponent<WGMeleeCombatantComponent>(rig.Defender);
            combatant.StaminaChanged = false;
            rig.Entities.System<StaminaSystem>().SetModifier(rig.Defender, 1.5f,
                comp: rig.Entities.EnsureComponent<StaminaModifierComponent>(rig.Defender));
            Assert.That(combatant.StaminaChanged);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AWindedFighterSlows()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair);
        var stamina = rig.Entities.System<StaminaSystem>();
        float Sprint() => rig.Entities.GetComponent<MovementSpeedModifierComponent>(rig.Defender).CurrentSprintSpeed;
        float fresh = 0f;

        await pair.Server.WaitAssertion(() =>
        {
            fresh = Sprint();
            stamina.TakeStaminaDamage(rig.Defender, 25f, visual: false, immediate: false);
        });
        await pair.Server.WaitRunTicks(2);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(Sprint(), Is.EqualTo(fresh).Within(0.001f), "Under 30% of the bar spent, a fighter keeps full speed.");
            stamina.TakeStaminaDamage(rig.Defender, 40f, visual: false, immediate: false);
        });
        await pair.Server.WaitRunTicks(2);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(Sprint(), Is.EqualTo(fresh * 0.85f).Within(0.01f), "65% spent, a fighter is halfway slowed.");
            stamina.TakeStaminaDamage(rig.Defender, 34f, visual: false, immediate: false);
        });
        await pair.Server.WaitRunTicks(2);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(Sprint(), Is.EqualTo(fresh * 0.7f).Within(0.01f), "On the edge of collapse, a fighter is slowest.");
            stamina.TakeStaminaDamage(rig.Defender, -99f, visual: false);
        });
        await pair.Server.WaitRunTicks(2);
        await pair.Server.WaitAssertion(() =>
            Assert.That(Sprint(), Is.EqualTo(fresh).Within(0.001f), "A rested fighter is back to full speed."));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ItemsAdjustTheirHoldersNumbers()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair);

        await pair.Server.WaitAssertion(() =>
        {
            var combat = rig.Combat;
            var baseCost = combat.Stat(rig.Attacker, rig.AttackerKnife, WGMeleeStat.LightStaminaCost);
            var baseArc = combat.Stat(rig.Attacker, rig.AttackerKnife, WGMeleeStat.GuardArc);

            var knife = rig.Entities.AddComponent<WGMeleeStatModifiersComponent>(rig.AttackerKnife);
            knife.Multiply[WGMeleeStat.LightStaminaCost] = 2f;
            knife.Add[WGMeleeStat.LightStaminaCost] = 1f;
            Assert.That(combat.Stat(rig.Attacker, rig.AttackerKnife, WGMeleeStat.LightStaminaCost), Is.EqualTo(baseCost * 2f + 1f).Within(0.001f),
                "The swung weapon multiplies, then adds.");

            var buckler = rig.Entities.Spawn(Knife, rig.Coords);
            Assert.That(rig.Entities.System<SharedHandsSystem>().TryPickupAnyHand(rig.Attacker, buckler, checkActionBlocker: false, animate: false));
            var offhand = rig.Entities.AddComponent<WGMeleeStatModifiersComponent>(buckler);
            offhand.Add[WGMeleeStat.GuardArc] = 30f;
            Assert.That(combat.Stat(rig.Attacker, rig.AttackerKnife, WGMeleeStat.GuardArc), Is.EqualTo(baseArc),
                "An off-hand item counts only when it says so.");
            offhand.Offhand = true;
            Assert.That(combat.Stat(rig.Attacker, rig.AttackerKnife, WGMeleeStat.GuardArc), Is.EqualTo(baseArc + 30f).Within(0.001f),
                "An off-hand item adds to its holder's numbers.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OniHoldOutAndHitATenthHarder()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair, defender: "MobOni");

        await pair.Server.WaitAssertion(() =>
        {
            var combat = rig.Combat;
            var human = combat.Stat(rig.Attacker, rig.AttackerKnife, WGMeleeStat.BreathRegen);
            Assert.That(combat.Stat(rig.Defender, null, WGMeleeStat.BreathRegen), Is.EqualTo(human * 0.5f).Within(0.001f),
                "An oni breathes at half rate.");
            Assert.That(combat.Stat(rig.Defender, rig.Defender, WGMeleeStat.BreathRegen), Is.EqualTo(human * 0.5f).Within(0.001f),
                "Fighting unarmed doesn't apply the body's numbers twice.");
            Assert.That(rig.Entities.GetComponent<StaminaComponent>(rig.Defender).CritThreshold,
                Is.GreaterThan(rig.Entities.GetComponent<StaminaComponent>(rig.Attacker).CritThreshold), "An oni has the deeper pool.");

            var melee = rig.Entities.System<SharedMeleeWeaponSystem>();
            float Damage(EntityUid weapon) => melee.GetDamage(weapon, rig.Defender).GetTotal().Float();
            var armed = Damage(rig.AttackerKnife);
            var unarmed = Damage(rig.Defender);
            rig.Entities.RemoveComponent<BonusMeleeDamageComponent>(rig.Defender);
            Assert.That(armed, Is.EqualTo(Damage(rig.AttackerKnife) * 1.1f).Within(0.05f), "An oni hits a tenth harder with a weapon.");
            Assert.That(unarmed, Is.EqualTo(Damage(rig.Defender) * 1.1f).Within(0.05f), "An oni hits a tenth harder with its fists.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AFlooredFighterGuardsButCantSwing()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(rig.Entities.System<StandingStateSystem>().Down(rig.Defender, dropHeldItems: false));
            Assert.That(rig.Combat.CanFight(rig.Defender), Is.False, "A floored fighter can't swing or dodge.");
            Assert.That(rig.Combat.TryRaiseGuard((rig.Defender, rig.Def)), "A floored fighter can still guard.");
        });

        await pair.RunTicksSync(5);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(rig.Def.Guarding, "The guard holds on the floor.");
            Assert.That(rig.Combat.TryDefend(rig.Attacker, rig.Defender, rig.AttackerKnife, rig.KnifeMelee, false), Is.True,
                "A floored guard stops the blow.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GuardBreaksWhenStaminaRunsOut()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair);

        await pair.Server.WaitAssertion(() =>
        {
            var combat = rig.Combat;
            Assert.That(combat.TryRaiseGuard((rig.Defender, rig.Def)));
            rig.Def.ParryWindowEnd = rig.Now;
            rig.Entities.System<StaminaSystem>().TakeStaminaDamage(rig.Defender, 95f);

            Assert.That(combat.TryDefend(rig.Attacker, rig.Defender, rig.AttackerKnife, rig.KnifeMelee, false), Is.False, "A guard without the stamina for the blow gives way.");
            Assert.That(rig.Def.Guarding, Is.False, "A broken guard drops.");
            Assert.That(combat.IsExposed(rig.Defender), "A broken guard leaves the defender exposed.");
            Assert.That(combat.TryRaiseGuard((rig.Defender, rig.Def)), Is.False, "An exposed fighter can't guard.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GuardStopsALightSwingAndHeavyNeedsAWindup()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair);
        var melee = rig.Entities.System<SharedMeleeWeaponSystem>();

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(rig.Combat.TryRaiseGuard((rig.Defender, rig.Def)));
            rig.Def.ParryWindowEnd = rig.Now;

            var damage = rig.Total(rig.Defender);
            var stamina = rig.Stamina(rig.Defender);
            rig.KnifeMelee.NextAttack = rig.Now;
            Assert.That(melee.AttemptLightAttack(rig.Attacker, rig.AttackerKnife, rig.KnifeMelee, rig.Defender), "The swing is made.");
            Assert.That(rig.Total(rig.Defender), Is.EqualTo(damage), "The guard stops the blade.");
            Assert.That(rig.Stamina(rig.Defender), Is.GreaterThan(stamina), "The guard pays in stamina.");

            var coords = rig.Entities.GetComponent<TransformComponent>(rig.Defender).Coordinates;
            var heavy = new HeavyAttackEvent(rig.Entities.GetNetEntity(rig.AttackerKnife),
                new List<NetEntity> { rig.Entities.GetNetEntity(rig.Defender) }, rig.Entities.GetNetCoordinates(coords));
            Assert.That(rig.Combat.CanSwing(rig.Attacker, rig.AttackerKnife, heavy, true), Is.False,
                "A player's heavy blow needs a windup first.");
            Assert.That(rig.Combat.CanSwing(rig.Attacker, rig.AttackerKnife, heavy, false),
                "A heavy blow made by code swings at once.");
            Assert.That(rig.Combat.TryStartWindup(rig.Attacker, rig.AttackerKnife), Is.False,
                "No windup while the swing's cooldown runs.");
            rig.KnifeMelee.NextAttack = rig.Now;
            Assert.That(rig.Combat.TryStartWindup(rig.Attacker, rig.AttackerKnife));
            rig.Att.WindupEnd = rig.Now;
            Assert.That(rig.Combat.CanSwing(rig.Attacker, rig.AttackerKnife, heavy, true), "A finished windup releases the blow.");
            Assert.That(rig.Att.WindupWeapon, Is.Null);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ExposedBodiesTakeMoreDamage()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair);
        var melee = rig.Entities.System<SharedMeleeWeaponSystem>();

        await pair.Server.WaitAssertion(() =>
        {
            var start = rig.Total(rig.Defender);
            rig.KnifeMelee.NextAttack = rig.Now;
            Assert.That(melee.AttemptLightAttack(rig.Attacker, rig.AttackerKnife, rig.KnifeMelee, rig.Defender));
            var plain = (rig.Total(rig.Defender) - start).Float();
            Assert.That(plain, Is.GreaterThan(0f), "An unguarded blow lands.");

            rig.Combat.Expose(rig.Defender, null, TimeSpan.FromSeconds(5));
            start = rig.Total(rig.Defender);
            rig.KnifeMelee.NextAttack = rig.Now;
            Assert.That(melee.AttemptLightAttack(rig.Attacker, rig.AttackerKnife, rig.KnifeMelee, rig.Defender));
            var exposed = (rig.Total(rig.Defender) - start).Float();
            Assert.That(exposed, Is.GreaterThan(plain * 1.1f), "An exposed body takes more.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ABlowBreaksAWindup()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair, defenderArmed: true);

        await pair.Server.WaitAssertion(() =>
        {
            var combat = rig.Combat;
            var defenderKnife = combat.HeldWeapon(rig.Defender);
            var stamina = rig.Stamina(rig.Defender);
            // Drawing a weapon starts its swing cooldown; skip it.
            rig.Entities.GetComponent<MeleeWeaponComponent>(defenderKnife).NextAttack = rig.Now;
            Assert.That(combat.TryStartWindup(rig.Defender, defenderKnife), "A fighter winds up.");
            Assert.That(rig.Def.WindupWeapon, Is.EqualTo(defenderKnife));
            Assert.That(rig.Stamina(rig.Defender), Is.EqualTo(stamina + 10f).Within(0.01f), "The windup pays its stamina up front.");

            Assert.That(combat.TryDefend(rig.Attacker, rig.Defender, rig.AttackerKnife, rig.KnifeMelee, false), Is.False, "A blow on a windup lands.");
            Assert.That(rig.Def.WindupWeapon, Is.Null, "The blow breaks the windup.");
            Assert.That(rig.Stamina(rig.Defender), Is.EqualTo(stamina + 20f).Within(0.01f), "A broken windup winds its fighter.");

            // Past the commit point a jab still lands but no longer stops the heavy.
            rig.Entities.GetComponent<MeleeWeaponComponent>(defenderKnife).NextAttack = rig.Now;
            Assert.That(combat.TryStartWindup(rig.Defender, defenderKnife));
            var duration = rig.Def.WindupEnd - rig.Def.WindupStart;
            rig.Def.WindupStart = rig.Now - duration * 0.8;
            rig.Def.WindupEnd = rig.Def.WindupStart + duration;
            Assert.That(combat.TryDefend(rig.Attacker, rig.Defender, rig.AttackerKnife, rig.KnifeMelee, false), Is.False, "A blow on a late windup lands.");
            Assert.That(rig.Def.WindupWeapon, Is.EqualTo(defenderKnife), "A committed heavy keeps coming.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ModesConvertDamageAndBiasWounds()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair);
        var melee = rig.Entities.System<SharedMeleeWeaponSystem>();

        await pair.Server.WaitAssertion(() =>
        {
            var slash = melee.GetDamage(rig.AttackerKnife, rig.Attacker, rig.KnifeMelee);
            Assert.That(rig.Combat.CurrentMode(rig.Attacker, rig.AttackerKnife).ID, Is.EqualTo("WGMeleeModeSlash"), "A blade starts on Slash.");
            var examine = rig.Entities.System<ExamineSystemShared>();
            var text = examine.GetExamineText(rig.AttackerKnife, rig.Attacker).ToString();
            Assert.That(text, Does.Contain("Attack mode: Slash").And.Contain("Other modes: Stab."), "Examine names the mode and the others; a knife can't sunder.");
            Assert.That(examine.GetExamineText(rig.Defender, rig.Attacker).ToString(), Does.Not.Contain("Attack mode"), "Bodies don't list fist modes.");

            rig.Combat.CycleMode(rig.Attacker);
            Assert.That(rig.Combat.CurrentMode(rig.Attacker, rig.AttackerKnife).ID, Is.EqualTo("WGMeleeModeStab"));
            rig.KnifeMelee.NextAttack = rig.Now;
            Assert.That(rig.Combat.TryStartWindup(rig.Attacker, rig.AttackerKnife));
            rig.Combat.CycleMode(rig.Attacker);
            Assert.That(rig.Combat.CurrentMode(rig.Attacker, rig.AttackerKnife).ID, Is.EqualTo("WGMeleeModeStab"), "A heavy keeps the mode it was wound up in.");
            rig.Combat.EndWindup((rig.Attacker, rig.Att));
            Assert.That(examine.GetExamineText(rig.AttackerKnife, rig.Attacker).ToString(), Does.Contain("Attack mode: Stab").And.Contain("Other modes: Slash."));
            var axe = rig.Entities.Spawn("FireAxe", rig.Coords);
            Assert.That(rig.Combat.GetModes(rig.Attacker, axe), Does.Contain(new ProtoId<WGMeleeModePrototype>("WGMeleeModeSunder")), "A big blade can sunder.");
            Assert.That(rig.Combat.GetModes(rig.Attacker, rig.Attacker), Does.Not.Contain(new ProtoId<WGMeleeModePrototype>("WGMeleeModeSunder")), "Fists can't.");
            var stab = melee.GetDamage(rig.AttackerKnife, rig.Attacker, rig.KnifeMelee);
            Assert.That(stab.DamageDict.GetValueOrDefault("Piercing", FixedPoint2.Zero), Is.GreaterThan(slash.DamageDict.GetValueOrDefault("Piercing", FixedPoint2.Zero)), "Stab turns the edge into a point.");
            Assert.That(stab.DamageDict.GetValueOrDefault("Slash", FixedPoint2.Zero), Is.LessThan(slash.DamageDict.GetValueOrDefault("Slash", FixedPoint2.Zero)));
            Assert.That(stab.GetTotal().Float(), Is.EqualTo(slash.GetTotal().Float() * 0.95f / 1.08f).Within(slash.GetTotal().Float() * 0.02f),
                "Stab keeps the total, less its multiplier, and Slash cuts a little harder.");

            // A stab marks the blow on the target, so Wolfmed's arterial rule opens more easily this tick.
            var damage = new DamageSpecifier();
            damage.DamageDict["Piercing"] = FixedPoint2.New(5);
            rig.Entities.System<DamageableSystem>().TryChangeDamage(rig.Defender, damage, origin: rig.Attacker, tool: rig.AttackerKnife);

            var attempt = new WolfmedWoundRuleAttemptEvent(rig.Defender, "WGWolfmedArterialBleedWound", FixedPoint2.New(5))
            {
                Rule = "WGWolfmedRuleArterialBleedPiercing",
                Cause = WolfmedWoundCause.Melee,
            };
            rig.Entities.EventBus.RaiseLocalEvent(rig.Defender, ref attempt);
            Assert.That(attempt.MinDamageMultiplier, Is.EqualTo(0.8f).Within(0.001f), "Stab lowers the arterial threshold.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GrownClawsCutAndStab()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair);
        var melee = rig.Entities.System<SharedMeleeWeaponSystem>();

        await pair.Server.WaitAssertion(() =>
        {
            var lizard = rig.Entities.Spawn("MobReptilian", rig.Coords);
            var claws = rig.Entities.GetComponent<ClawsComponent>(lizard);
            var fists = rig.Entities.GetComponent<MeleeWeaponComponent>(lizard);
            Assert.That(rig.Combat.GetModes(lizard, lizard), Has.Count.EqualTo(1), "Short claws only punch.");

            claws.ClawStage = "ReptilianMediumClaws";
            Assert.That(rig.Combat.GetModes(lizard, lizard), Is.EqualTo(new ProtoId<WGMeleeModePrototype>[] { "WGMeleeModeSlash", "WGMeleeModeStab" }),
                "Medium claws cut and stab.");

            var slash = melee.GetDamage(lizard, lizard, fists);
            rig.Combat.CycleMode(lizard);
            Assert.That(rig.Combat.CurrentMode(lizard, lizard).ID, Is.EqualTo("WGMeleeModeStab"));
            var stab = melee.GetDamage(lizard, lizard, fists);
            Assert.That(stab.DamageDict.GetValueOrDefault("Piercing", FixedPoint2.Zero), Is.GreaterThan(slash.DamageDict.GetValueOrDefault("Piercing", FixedPoint2.Zero) + 5),
                "Stab turns the claws' edge into a point.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FeintCatchesAnEarlyGuard()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair);

        await pair.Server.WaitAssertion(() =>
        {
            var combat = rig.Combat;
            rig.KnifeMelee.NextAttack = rig.Now;
            Assert.That(combat.TryStartWindup(rig.Attacker, rig.AttackerKnife));
            Assert.That(combat.TryRaiseGuard((rig.Defender, rig.Def)), "The defender guards against the windup.");

            combat.GuardKey(rig.Attacker, true);
            Assert.That(rig.Att.WindupWeapon, Is.Null, "The feint breaks off the windup.");
            Assert.That(combat.IsVulnerable(rig.Defender), "The early guard is caught.");
            Assert.That(rig.Stamina(rig.Attacker), Is.EqualTo(10f + 4f - 8f).Within(0.01f), "A feint that catches someone refunds most of the windup.");
            Assert.That(combat.IsAttackLocked(rig.Defender), "The caught defender can't attack for a moment.");
            Assert.That(rig.Def.ParryWindowEnd, Is.EqualTo(rig.Now), "The caught guard loses its parry.");
            Assert.That(combat.TryDefend(rig.Attacker, rig.Defender, rig.AttackerKnife, rig.KnifeMelee, false), "A vulnerable guard still stops a blow.");
            Assert.That(combat.IsExposed(rig.Attacker), Is.False, "...but can't parry it.");

            // A parry tap against the windup, already let go, is caught too.
            rig.Entities.RemoveComponent<WGMeleeStatusComponent>(rig.Defender);
            combat.LowerGuard(rig.Defender);
            rig.Def.ParryReadyAt = rig.Now;
            rig.Att.NextFeint = rig.Now;
            rig.KnifeMelee.NextAttack = rig.Now;
            Assert.That(combat.TryStartWindup(rig.Attacker, rig.AttackerKnife));
            rig.Att.WindupStart = rig.Now - TimeSpan.FromSeconds(0.2);
            Assert.That(combat.TryRaiseGuard((rig.Defender, rig.Def)));
            combat.LowerGuard(rig.Defender);
            combat.GuardKey(rig.Attacker, true);
            Assert.That(combat.IsVulnerable(rig.Defender), "A guard dropped a moment ago is caught.");

            // A dodge spent against the windup is caught too, cutting its evade window short.
            rig.Entities.RemoveComponent<WGMeleeStatusComponent>(rig.Defender);
            rig.Att.NextFeint = rig.Now;
            rig.KnifeMelee.NextAttack = rig.Now;
            Assert.That(combat.TryStartWindup(rig.Attacker, rig.AttackerKnife));
            rig.Att.WindupStart = rig.Now - TimeSpan.FromSeconds(0.2);
            rig.Entities.GetComponent<InputMoverComponent>(rig.Defender).WishDir = new System.Numerics.Vector2(1f, 0f);
            Assert.That(combat.TryDodge(rig.Defender));
            combat.GuardKey(rig.Attacker, true);
            Assert.That(combat.IsVulnerable(rig.Defender), "A dodge spent against the windup is caught.");
            Assert.That(rig.Def.EvadeUntil, Is.LessThanOrEqualTo(rig.Now), "Being feint-caught ends the dodge evade window.");

            // A guard dropped long ago isn't.
            rig.Entities.RemoveComponent<WGMeleeStatusComponent>(rig.Defender);
            rig.Def.DodgeStartedAt = TimeSpan.Zero;
            rig.Att.NextFeint = rig.Now;
            rig.KnifeMelee.NextAttack = rig.Now;
            Assert.That(combat.TryStartWindup(rig.Attacker, rig.AttackerKnife));
            rig.Att.WindupStart = rig.Now - TimeSpan.FromSeconds(0.2);
            rig.Def.GuardRaisedAt = rig.Now;
            rig.Def.GuardLoweredAt = rig.Now - TimeSpan.FromSeconds(1);
            combat.GuardKey(rig.Attacker, true);
            Assert.That(combat.IsVulnerable(rig.Defender), Is.False, "A guard long down isn't caught.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HeavyIntoAFreshGuardIsDeflected()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair);

        await pair.Server.WaitAssertion(() =>
        {
            var combat = rig.Combat;
            rig.Att.Releasing = true;
            Assert.That(combat.TryRaiseGuard((rig.Defender, rig.Def)));
            var stamina = rig.Stamina(rig.Defender);
            Assert.That(combat.TryDefend(rig.Attacker, rig.Defender, rig.AttackerKnife, rig.KnifeMelee, true), "A heavy into a fresh guard is stopped.");
            // The deflection hands back what raising the guard cost.
            var deflectCost = rig.Stamina(rig.Defender) - stamina + 3f;
            Assert.That(combat.IsAttackLocked(rig.Attacker), "The deflected attacker staggers.");
            Assert.That(combat.IsExposed(rig.Attacker) || combat.IsExposed(rig.Defender), Is.False, "Nobody is disarmed or thrown open.");
            Assert.That(rig.Def.Guarding, "The guard holds.");
            Assert.That(rig.Def.ParryWindowEnd, Is.EqualTo(rig.Now), "A deflection spends the window.");

            // The same heavy into a held guard pays 1.5x the guard price, three times the deflection's 0.5x.
            stamina = rig.Stamina(rig.Defender);
            Assert.That(combat.TryDefend(rig.Attacker, rig.Defender, rig.AttackerKnife, rig.KnifeMelee, true), "A held guard stops it too.");
            Assert.That(deflectCost, Is.GreaterThan(3f), "The blow costs more than the raise.");
            Assert.That(rig.Stamina(rig.Defender) - stamina, Is.EqualTo(deflectCost * 3f).Within(0.05f),
                "A held guard pays 1.5x for a heavy, a deflection 0.5x.");
            Assert.That(rig.Def.RiposteUntil, Is.GreaterThan(rig.Now), "A deflection earns a riposte.");
            Assert.That(rig.Def.ParryReadyAt, Is.LessThanOrEqualTo(rig.Now + TimeSpan.FromSeconds(0.41)),
                "A deflection leaves the short parry recovery, not the full cooldown.");

            // A deflection that costs more than is left still holds, and the fighter stays on its feet.
            Assert.That(deflectCost, Is.GreaterThan(10f), "The deflection must cost more than a parry needs left.");
            combat.LowerGuard(rig.Defender);
            rig.Def.ParryReadyAt = rig.Now;
            var staminaComp = rig.Entities.GetComponent<StaminaComponent>(rig.Defender);
            var left = (10f + deflectCost) / 2f;
            rig.Entities.System<StaminaSystem>().TakeStaminaDamage(rig.Defender,
                staminaComp.CritThreshold - (left + 3f) - staminaComp.StaminaDamage);
            Assert.That(combat.TryRaiseGuard((rig.Defender, rig.Def)));
            Assert.That(rig.Def.ParryWindowEnd, Is.GreaterThan(rig.Now), "There is just enough left to parry.");
            Assert.That(combat.TryDefend(rig.Attacker, rig.Defender, rig.AttackerKnife, rig.KnifeMelee, true),
                "A timed deflection holds even when it costs more than is left.");
            Assert.That(rig.Def.Guarding, "The guard doesn't break.");
            Assert.That(combat.IsExposed(rig.Defender), Is.False);
            Assert.That(staminaComp.Critical, Is.False, "The deflection only winds the defender.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ADeflectionLeavesTheCleaveGoing()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair);
        var melee = rig.Entities.System<SharedMeleeWeaponSystem>();

        await pair.Server.WaitAssertion(() =>
        {
            var bystander = rig.Entities.Spawn("MobHuman", new MapCoordinates(0.4f, -0.3f, rig.Coords.MapId));
            Assert.That(rig.Combat.TryRaiseGuard((rig.Defender, rig.Def)));
            var health = rig.Total(bystander);
            rig.KnifeMelee.NextAttack = rig.Now;
            // The bystander is checked first and has no guard; the deflection after it still stops its share.
            var coords = rig.Entities.GetComponent<TransformComponent>(rig.Defender).Coordinates;
            Assert.That(melee.AttemptHeavyAttack(rig.Attacker, rig.AttackerKnife, rig.KnifeMelee,
                new List<EntityUid> { rig.Defender, bystander }, coords));
            Assert.That(rig.Combat.IsAttackLocked(rig.Attacker), "The heavy was deflected.");
            Assert.That(rig.Total(bystander), Is.GreaterThan(health), "A deflection turns aside the blow for the defender, while the cleave still hits bystanders.");

            // During the defender's brief 1vX auto-defend window, a blow from the bystander is turned aside automatically.
            Assert.That(rig.Combat.TryDefend(bystander, rig.Defender, bystander, rig.Entities.GetComponent<MeleeWeaponComponent>(bystander), false),
                "A third fighter's blow during the post-deflect auto-defend window is turned aside.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SunderBreaksThroughAFreshGuard()
    {
        await using var pair = await PoolManager.GetServerClient();
        // Armed, so the guard isn't paying the bare-handed double.
        var rig = await Setup(pair, defenderArmed: true);

        await pair.Server.WaitAssertion(() =>
        {
            var combat = rig.Combat;
            var modes = rig.Entities.EnsureComponent<WGMeleeModesComponent>(rig.AttackerKnife);
            modes.Modes = new List<ProtoId<WGMeleeModePrototype>> { "WGMeleeModeSunder" };
            Assert.That(combat.CurrentMode(rig.Attacker, rig.AttackerKnife).ID, Is.EqualTo("WGMeleeModeSunder"));
            // Sunder's damage/stamina trade-off applies only to heavy blows, not light swings.
            var melee = rig.Entities.System<SharedMeleeWeaponSystem>();
            var lightDmg = melee.GetDamage(rig.AttackerKnife, rig.Attacker, rig.KnifeMelee).GetTotal().Float();
            Assert.That(lightDmg, Is.EqualTo(rig.KnifeMelee.Damage.GetTotal().Float()).Within(0.01f),
                "Sunder doesn't penalize light attack damage.");
            rig.Att.Releasing = true;

            Assert.That(combat.TryRaiseGuard((rig.Defender, rig.Def)));
            Assert.That(rig.Def.ParryWindowEnd, Is.GreaterThan(rig.Now));
            Assert.That(combat.TryDefend(rig.Attacker, rig.Defender, rig.AttackerKnife, rig.KnifeMelee, true), "A rested guard still stops it.");
            Assert.That(combat.IsAttackLocked(rig.Attacker), Is.False, "A Sunder heavy isn't deflected.");
            Assert.That(rig.Def.RiposteUntil, Is.LessThanOrEqualTo(rig.Now), "...so it earns no riposte.");

            // Without the stamina for a held guard's price, a fresh guard breaks under it.
            combat.LowerGuard(rig.Defender);
            rig.Def.ParryReadyAt = rig.Now;
            var stamina = rig.Entities.GetComponent<StaminaComponent>(rig.Defender);
            rig.Entities.System<StaminaSystem>().TakeStaminaDamage(rig.Defender, stamina.CritThreshold - 23f - stamina.StaminaDamage);
            Assert.That(combat.TryRaiseGuard((rig.Defender, rig.Def)));
            Assert.That(rig.Def.ParryWindowEnd, Is.GreaterThan(rig.Now), "There is enough left to parry.");
            Assert.That(combat.TryDefend(rig.Attacker, rig.Defender, rig.AttackerKnife, rig.KnifeMelee, true), Is.False, "The Sunder breaks the guard.");
            Assert.That(combat.IsExposed(rig.Defender));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AGunGuardsLikeBareHands()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair);

        await pair.Server.WaitAssertion(() =>
        {
            var combat = rig.Combat;
            var hands = rig.Entities.System<SharedHandsSystem>();
            var gun = rig.Entities.Spawn("WeaponPistolMk58", rig.Coords);
            rig.Entities.EnsureComponent<MeleeWeaponComponent>(gun);
            Assert.That(hands.TryPickup(rig.Defender, gun, checkActionBlocker: false, animate: false));
            Assert.That(combat.HeldWeapon(rig.Defender), Is.EqualTo(gun), "The gun's stock is the defender's weapon.");

            Assert.That(combat.TryRaiseGuard((rig.Defender, rig.Def)), "A gunner can raise a guard.");
            Assert.That(rig.Def.ParryWindowEnd, Is.LessThanOrEqualTo(rig.Now), "...but a gun opens no parry window.");
            var stamina = rig.Stamina(rig.Defender);
            Assert.That(combat.TryDefend(rig.Attacker, rig.Defender, rig.AttackerKnife, rig.KnifeMelee, false), "The stock blocks the blow.");
            Assert.That(combat.IsExposed(rig.Attacker), Is.False, "Nothing is parried.");
            var withGun = rig.Stamina(rig.Defender) - stamina;

            Assert.That(hands.TryDrop(rig.Defender, gun, checkActionBlocker: false));
            stamina = rig.Stamina(rig.Defender);
            Assert.That(combat.TryDefend(rig.Attacker, rig.Defender, rig.AttackerKnife, rig.KnifeMelee, false));
            Assert.That(withGun, Is.EqualTo(rig.Stamina(rig.Defender) - stamina).Within(0.01f), "A gun guards at the bare-handed cost.");

            // Landing a melee hit on a gunner briefly staggers their shooting.
            combat.LowerGuard(rig.Defender);
            Assert.That(hands.TryPickup(rig.Defender, gun, checkActionBlocker: false, animate: false));
            rig.KnifeMelee.NextAttack = rig.Now;
            Assert.That(rig.Entities.System<SharedMeleeWeaponSystem>()
                .AttemptLightAttack(rig.Attacker, rig.AttackerKnife, rig.KnifeMelee, rig.Defender));
            var gunComp = rig.Entities.GetComponent<Content.Shared.Weapons.Ranged.Components.GunComponent>(gun);
            var shot = new Content.Shared.Weapons.Ranged.Events.ShotAttemptedEvent
            {
                User = rig.Defender,
                Used = (gun, gunComp),
            };
            rig.Entities.EventBus.RaiseLocalEvent(rig.Defender, ref shot);
            Assert.That(shot.Cancelled, "A landed melee hit briefly staggers a gunner's shooting.");

            // Crowding a two-handed long gun in melee slows its fire rate and widens its spread.
            Assert.That(hands.TryDrop(rig.Defender, gun, checkActionBlocker: false));
            var rifle = rig.Entities.Spawn("WeaponRifleAk", rig.Coords);
            Assert.That(hands.TryPickup(rig.Defender, rifle, checkActionBlocker: false, animate: false));
            var rateEv = new Content.Shared.Weapons.Ranged.Events.QueryFireRateMultiplierEvent(1f);
            rig.Entities.EventBus.RaiseLocalEvent(rifle, ref rateEv);
            Assert.That(rateEv.ReloadTimeMul, Is.GreaterThan(1f), "Crowding a two-handed rifle slows its fire rate.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Hits that deal under the threshold don't hold a gunner's fire; one over it does.</summary>
    [Test]
    public async Task OnlyAHitThatHurtsStaggersAGunner()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair);
        var melee = rig.Entities.System<SharedMeleeWeaponSystem>();

        await pair.Server.WaitAssertion(() =>
        {
            var gun = rig.Entities.Spawn("WeaponPistolMk58", rig.Coords);
            rig.Entities.EnsureComponent<MeleeWeaponComponent>(gun);
            Assert.That(rig.Entities.System<SharedHandsSystem>()
                .TryPickup(rig.Defender, gun, checkActionBlocker: false, animate: false));
            Assert.That(rig.Combat.Stat(rig.Attacker, rig.AttackerKnife, WGMeleeStat.GunFlinchMinDamage), Is.EqualTo(3f));

            bool HitFor(int blunt)
            {
                rig.KnifeMelee.Damage = new DamageSpecifier { DamageDict = { ["Blunt"] = blunt } };
                rig.KnifeMelee.NextAttack = rig.Now;
                var before = rig.Total(rig.Defender);
                Assert.That(melee.AttemptLightAttack(rig.Attacker, rig.AttackerKnife, rig.KnifeMelee, rig.Defender));
                Assert.That(rig.Total(rig.Defender), Is.GreaterThan(before), $"The {blunt}-damage hit didn't land.");
                return rig.Entities.TryGetComponent(rig.Defender, out WGMeleeStatusComponent status) &&
                       status.ShootStaggerUntil > rig.Now;
            }

            for (var i = 0; i < 4; i++)
                Assert.That(HitFor(1), Is.False, "A feeble hit staggered a gunner.");

            Assert.That(HitFor(12), Is.True, "A solid hit didn't stagger a gunner.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HeaviesThatMeetClash()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair, defenderArmed: true);

        await pair.Server.WaitAssertion(() =>
        {
            var combat = rig.Combat;
            var defenderKnife = combat.HeldWeapon(rig.Defender);
            var defenderMelee = rig.Entities.GetComponent<MeleeWeaponComponent>(defenderKnife);

            void WindUpLate()
            {
                defenderMelee.NextAttack = rig.Now;
                Assert.That(combat.TryStartWindup(rig.Defender, defenderKnife));
                var duration = rig.Def.WindupEnd - rig.Def.WindupStart;
                rig.Def.WindupStart = rig.Now - duration * 0.55;
                rig.Def.WindupEnd = rig.Def.WindupStart + duration;
            }

            // A heavy on a windup just past its commit point clashes. Equal blades, nearly equal stamina: a draw, both
            // reel. The released heavy's bonus mustn't tip it.
            rig.Att.Releasing = true;
            WindUpLate();
            Assert.That(combat.TryDefend(rig.Attacker, rig.Defender, rig.AttackerKnife, rig.KnifeMelee, true), "A heavy into a committed windup clashes.");
            Assert.That(combat.IsAttackLocked(rig.Attacker) && combat.IsAttackLocked(rig.Defender), "A drawn clash locks both.");
            Assert.That(combat.IsExposed(rig.Defender), Is.False, "Neither side is disarmed in a draw.");
            Assert.That(rig.Def.WindupWeapon, Is.Null, "The clash breaks the windup.");

            // A winded defender loses the clash and the blade.
            rig.Entities.RemoveComponent<WGMeleeStatusComponent>(rig.Defender);
            rig.Entities.System<StaminaSystem>().TakeStaminaDamage(rig.Defender, 45f);
            WindUpLate();
            Assert.That(combat.TryDefend(rig.Attacker, rig.Defender, rig.AttackerKnife, rig.KnifeMelee, true));
            Assert.That(combat.HeldWeapon(rig.Defender), Is.Not.EqualTo(defenderKnife), "The loser's blade is knocked away.");
            Assert.That(combat.IsExposed(rig.Defender), "The disarmed loser is exposed.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HeavyAnsweredInTimeClashes()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair, defenderArmed: true);

        await pair.Server.WaitAssertion(() =>
        {
            var combat = rig.Combat;
            var defenderKnife = combat.HeldWeapon(rig.Defender);
            var defenderMelee = rig.Entities.GetComponent<MeleeWeaponComponent>(defenderKnife);
            rig.Att.Releasing = true;

            // A heavy started at the last instant is broken by the one it answers.
            defenderMelee.NextAttack = rig.Now;
            Assert.That(combat.TryStartWindup(rig.Defender, defenderKnife));
            Assert.That(combat.TryDefend(rig.Attacker, rig.Defender, rig.AttackerKnife, rig.KnifeMelee, true), Is.False,
                "A heavy on a fresh windup lands.");
            Assert.That(rig.Def.WindupWeapon, Is.Null, "It breaks the windup.");

            // One started in answer meets it, well short of its own commit point.
            defenderMelee.NextAttack = rig.Now;
            Assert.That(combat.TryStartWindup(rig.Defender, defenderKnife));
            rig.Def.WindupStart = rig.Now - TimeSpan.FromSeconds(0.25);
            rig.Def.WindupEnd = rig.Def.WindupStart + TimeSpan.FromSeconds(1);
            Assert.That(combat.Committed(rig.Defender, rig.Def, defenderKnife), Is.False);
            Assert.That(combat.TryDefend(rig.Attacker, rig.Defender, rig.AttackerKnife, rig.KnifeMelee, true),
                "A heavy into an answering windup clashes.");
            Assert.That(rig.Def.WindupWeapon, Is.Null, "The clash breaks the windup.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RiposteAndExposedDontStack()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair);
        var melee = rig.Entities.System<SharedMeleeWeaponSystem>();

        await pair.Server.WaitAssertion(() =>
        {
            var plain = melee.GetDamage(rig.AttackerKnife, rig.Attacker, rig.KnifeMelee).GetTotal().Float();
            rig.Att.RiposteUntil = rig.Now + TimeSpan.FromSeconds(1);
            var riposte = melee.GetDamage(rig.AttackerKnife, rig.Attacker, rig.KnifeMelee).GetTotal().Float();
            Assert.That(riposte, Is.EqualTo(plain * 1.3f).Within(0.05f), "A light riposte hits harder.");
            rig.Att.Releasing = true;
            var heavy = melee.GetDamage(rig.AttackerKnife, rig.Attacker, rig.KnifeMelee).GetTotal().Float();
            Assert.That(heavy, Is.EqualTo(plain * 1.75f).Within(0.05f), "A heavy keeps its own bonus, not the riposte's.");
            rig.Att.Releasing = false;

            // On an exposed body the riposte's bonus takes the place of the exposed one.
            rig.Combat.Expose(rig.Defender, null, TimeSpan.FromSeconds(5));
            var start = rig.Total(rig.Defender);
            rig.KnifeMelee.NextAttack = rig.Now;
            Assert.That(melee.AttemptLightAttack(rig.Attacker, rig.AttackerKnife, rig.KnifeMelee, rig.Defender));
            var landed = (rig.Total(rig.Defender) - start).Float();
            Assert.That(landed, Is.LessThan(plain * 1.5f), "A riposte on an exposed body doesn't stack both bonuses.");
            Assert.That(landed, Is.GreaterThan(plain * 1.1f), "...but still hits harder.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AWindupHoldsItsAim()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair);

        await pair.Server.WaitAssertion(() =>
        {
            var rotator = rig.Entities.GetComponent<MouseRotatorComponent>(rig.Attacker);
            rig.KnifeMelee.NextAttack = rig.Now;
            Assert.That(rig.Combat.TryStartWindup(rig.Attacker, rig.AttackerKnife));
            Assert.That(rotator.RotationSpeed, Is.EqualTo(240d).Within(0.01d), "A windup slows turning.");
            Assert.That(rig.Combat.Committed(rig.Attacker, rig.Att, rig.AttackerKnife), Is.False, "Before commit the windup can be feinted.");

            var duration = rig.Att.WindupEnd - rig.Att.WindupStart;
            rig.Att.WindupStart = rig.Now - duration * 0.8;
            rig.Att.WindupEnd = rig.Att.WindupStart + duration;
        });

        await pair.Server.WaitRunTicks(1);
        await pair.Server.WaitAssertion(() =>
        {
            var rotator = rig.Entities.GetComponent<MouseRotatorComponent>(rig.Attacker);
            Assert.That(rotator.RotationSpeed, Is.EqualTo(90d).Within(0.01d), "Past the commit point the body turns only slowly.");
            Assert.That(rig.Att.CommitCued, "Committing plays its cue once.");
            Assert.That(rig.Combat.Committed(rig.Attacker, rig.Att, rig.AttackerKnife), "Past the commit point the windup is locked.");

            rig.Att.NextFeint = rig.Now;
            rig.Combat.GuardKey(rig.Attacker, true);
            Assert.That(rig.Att.WindupWeapon, Is.EqualTo(rig.AttackerKnife), "Past commit the windup can't be feinted.");

            // The attacker faces north at the defender; a blow sent south isn't the one the wedge showed.
            var behind = rig.Entities.GetComponent<TransformComponent>(rig.Attacker).Coordinates.Offset(new System.Numerics.Vector2(0, -1));
            var heavy = new HeavyAttackEvent(rig.Entities.GetNetEntity(rig.AttackerKnife), new List<NetEntity>(),
                rig.Entities.GetNetCoordinates(behind));
            rig.Att.WindupEnd = rig.Now;
            Assert.That(rig.Combat.CanSwing(rig.Attacker, rig.AttackerKnife, heavy, true), Is.False, "A heavy aimed behind is refused.");

            var ahead = rig.Entities.GetComponent<TransformComponent>(rig.Defender).Coordinates;
            heavy = new HeavyAttackEvent(rig.Entities.GetNetEntity(rig.AttackerKnife), new List<NetEntity>(),
                rig.Entities.GetNetCoordinates(ahead));
            Assert.That(rig.Combat.CanSwing(rig.Attacker, rig.AttackerKnife, heavy, true), "A heavy aimed ahead releases.");
            Assert.That(rotator.RotationSpeed, Is.EqualTo((double) float.MaxValue), "Turning is free again after the windup.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AReelingBodyCantDodge()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair);

        await pair.Server.WaitAssertion(() =>
        {
            var combat = rig.Combat;
            // The test map has no gravity; stand the attacker on its feet and have it move.
            rig.Entities.GetComponent<GravityAffectedComponent>(rig.Attacker).Weightless = false;
            var mover = rig.Entities.GetComponent<InputMoverComponent>(rig.Attacker);

            void Ready()
            {
                rig.Att.NextDodge = rig.Now;
                mover.WishDir = new System.Numerics.Vector2(1f, 0f);
            }

            Ready();
            Assert.That(combat.TryDodge(rig.Attacker), "A fighter on its feet dodges.");

            Ready();
            Assert.That(combat.TryRaiseGuard((rig.Defender, rig.Def)));
            Assert.That(combat.TryDefend(rig.Attacker, rig.Defender, rig.AttackerKnife, rig.KnifeMelee, false), "The parry lands.");
            Assert.That(combat.TryDodge(rig.Attacker), Is.False, "A parried attacker can't dodge the riposte.");
            rig.Entities.RemoveComponent<WGMeleeStatusComponent>(rig.Attacker);

            // A heavy can be dodged out of before commit, not after.
            rig.KnifeMelee.NextAttack = rig.Now;
            Assert.That(combat.TryStartWindup(rig.Attacker, rig.AttackerKnife));
            var duration = rig.Att.WindupEnd - rig.Att.WindupStart;
            rig.Att.WindupStart = rig.Now - duration * 0.8;
            rig.Att.WindupEnd = rig.Att.WindupStart + duration;
            Ready();
            Assert.That(combat.TryDodge(rig.Attacker), Is.False, "Past commit the heavy is coming.");
            rig.Att.WindupStart = rig.Now - duration * 0.5;
            rig.Att.WindupEnd = rig.Att.WindupStart + duration;
            Assert.That(combat.TryDodge(rig.Attacker), "Before commit a dodge breaks off the windup.");
            Assert.That(rig.Att.WindupWeapon, Is.Null);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AWindupEndsWhenItsWeaponLeavesTheHand()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair);

        await pair.Server.WaitAssertion(() =>
        {
            rig.KnifeMelee.NextAttack = rig.Now;
            Assert.That(rig.Combat.TryStartWindup(rig.Attacker, rig.AttackerKnife));
            Assert.That(rig.Entities.System<SharedHandsSystem>().TryDrop(rig.Attacker, rig.AttackerKnife, checkActionBlocker: false));
        });

        await pair.Server.WaitRunTicks(1);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(rig.Att.WindupWeapon, Is.Null, "Dropping the weapon ends its windup at once.");
            Assert.That(rig.Entities.GetComponent<MouseRotatorComponent>(rig.Attacker).RotationSpeed,
                Is.EqualTo((double) float.MaxValue), "Turning is free again.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AnUnwieldedTwoHanderDoesntWindUp()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair);

        await pair.Server.WaitAssertion(() =>
        {
            var hands = rig.Entities.System<SharedHandsSystem>();
            Assert.That(hands.TryDrop(rig.Attacker, rig.AttackerKnife, checkActionBlocker: false));
            var hammer = rig.Entities.Spawn("Mjollnir", rig.Coords);
            Assert.That(hands.TryPickup(rig.Attacker, hammer, checkActionBlocker: false, animate: false));
            rig.Entities.GetComponent<MeleeWeaponComponent>(hammer).NextAttack = rig.Now;
            var stamina = rig.Stamina(rig.Attacker);

            Assert.That(rig.Combat.TryStartWindup(rig.Attacker, hammer), Is.False,
                "A two-hander in one hand would refuse the blow, so it isn't wound up.");
            Assert.That(rig.Stamina(rig.Attacker), Is.EqualTo(stamina), "A refused windup costs no stamina.");

            Assert.That(rig.Entities.System<SharedWieldableSystem>().TryWield(hammer,
                rig.Entities.GetComponent<WieldableComponent>(hammer), rig.Attacker));
            Assert.That(rig.Combat.TryStartWindup(rig.Attacker, hammer), "Wielded, it winds up.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SlippingABlowGivesStaminaBack()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair);

        await pair.Server.WaitAssertion(() =>
        {
            var combat = rig.Combat;
            // Even without gravity, a fighter can perform an in-place evasive slip to open its evade window.
            rig.Entities.GetComponent<InputMoverComponent>(rig.Defender).WishDir = new System.Numerics.Vector2(1f, 0f);
            Assert.That(combat.TryDodge(rig.Defender), "A weightless body performs an in-place evasive slip.");
            Assert.That(rig.Def.EvadeUntil, Is.GreaterThan(rig.Now), "The zero-G slip opens an evasion window.");
            rig.Entities.System<StaminaSystem>().TakeStaminaDamage(rig.Defender, 30f);
            var stamina = rig.Stamina(rig.Defender);
            Assert.That(combat.TryDefend(rig.Attacker, rig.Defender, rig.AttackerKnife, rig.KnifeMelee, false), "The dodge slips the blow.");
            Assert.That(rig.Stamina(rig.Defender), Is.EqualTo(stamina - 6f).Within(0.01f), "Slipping a blow refunds stamina.");
            Assert.That(combat.TryDefend(rig.Attacker, rig.Defender, rig.AttackerKnife, rig.KnifeMelee, false), "A second blow is slipped too.");
            Assert.That(rig.Stamina(rig.Defender), Is.EqualTo(stamina - 6f).Within(0.01f), "...but refunds only once per dodge.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MeleeTiresButNeverKnocksDown()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair);

        await pair.Server.WaitAssertion(() =>
        {
            var stamina = rig.Entities.GetComponent<StaminaComponent>(rig.Attacker);
            rig.Entities.System<StaminaSystem>().TakeStaminaDamage(rig.Attacker, stamina.CritThreshold - 5f);
            Assert.That(rig.Combat.TryRaiseGuard((rig.Defender, rig.Def)));
            Assert.That(rig.Combat.TryDefend(rig.Attacker, rig.Defender, rig.AttackerKnife, rig.KnifeMelee, false), "The parry lands.");
            Assert.That(stamina.Critical, Is.False, "A parry winds an exhausted attacker but doesn't put them down.");
            Assert.That(stamina.StaminaDamage, Is.LessThan(stamina.CritThreshold));

            // An exhausted defender can still guard, but not parry.
            rig.Combat.LowerGuard(rig.Defender);
            rig.Def.ParryReadyAt = rig.Now;
            var defender = rig.Entities.GetComponent<StaminaComponent>(rig.Defender);
            rig.Entities.System<StaminaSystem>().TakeStaminaDamage(rig.Defender, defender.CritThreshold - 5f - defender.StaminaDamage);
            Assert.That(rig.Combat.TryRaiseGuard((rig.Defender, rig.Def)), "An exhausted fighter still raises guard.");
            Assert.That(rig.Def.ParryWindowEnd, Is.LessThanOrEqualTo(rig.Now), "...but opens no parry window.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BluntWindsAFighterAndFloorsAnOpenOne()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair);
        var melee = rig.Entities.System<SharedMeleeWeaponSystem>();

        await pair.Server.WaitAssertion(() =>
        {
            var hands = rig.Entities.System<SharedHandsSystem>();
            var staminas = rig.Entities.System<StaminaSystem>();
            Assert.That(hands.TryDrop(rig.Attacker, rig.AttackerKnife, checkActionBlocker: false));
            var club = rig.Entities.Spawn("Truncheon", rig.Coords);
            Assert.That(hands.TryPickup(rig.Attacker, club, checkActionBlocker: false, animate: false));
            var clubMelee = rig.Entities.GetComponent<MeleeWeaponComponent>(club);

            var stamina = rig.Entities.GetComponent<StaminaComponent>(rig.Defender);
            staminas.TakeStaminaDamage(rig.Defender, stamina.CritThreshold - 5f);
            clubMelee.NextAttack = rig.Now;
            Assert.That(melee.AttemptLightAttack(rig.Attacker, club, clubMelee, rig.Defender));
            Assert.That(stamina.Critical, Is.False, "A club winds a fighter in combat mode but doesn't put them down.");

            rig.Combat.Expose(rig.Defender, null, TimeSpan.FromSeconds(5));
            clubMelee.NextAttack = rig.Now;
            Assert.That(melee.AttemptLightAttack(rig.Attacker, club, clubMelee, rig.Defender));
            Assert.That(stamina.Critical, "An exposed fighter goes down to it.");

            // Someone not fighting back takes it in full.
            var bystander = rig.Entities.Spawn("MobHuman", new MapCoordinates(1, -1, rig.Coords.MapId));
            var theirs = rig.Entities.GetComponent<StaminaComponent>(bystander);
            staminas.TakeStaminaDamage(bystander, theirs.CritThreshold - 5f);
            clubMelee.NextAttack = rig.Now;
            Assert.That(melee.AttemptLightAttack(rig.Attacker, club, clubMelee, bystander));
            Assert.That(theirs.Critical, "A body out of combat mode goes down to it.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ALightBlowCostsTheGuardAShareOfItsSwing()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair, defenderArmed: true);
        var melee = rig.Entities.System<SharedMeleeWeaponSystem>();

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(rig.Combat.TryRaiseGuard((rig.Defender, rig.Def)));
            rig.Def.ParryWindowEnd = rig.Now;

            var price = rig.Combat.LightCost(rig.Attacker, rig.AttackerKnife);
            Assert.That(price, Is.GreaterThan(rig.Combat.Stat(rig.Attacker, rig.AttackerKnife, WGMeleeStat.LightStaminaCost)),
                "A weapon's damage adds to its light swing's cost.");

            var attacker = rig.Stamina(rig.Attacker);
            var defender = rig.Stamina(rig.Defender);
            rig.KnifeMelee.NextAttack = rig.Now;
            Assert.That(melee.AttemptLightAttack(rig.Attacker, rig.AttackerKnife, rig.KnifeMelee, rig.Defender));
            Assert.That(rig.Stamina(rig.Attacker) - attacker, Is.EqualTo(price).Within(0.01f), "The swinger pays the light cost.");
            var share = rig.Combat.Stat(rig.Defender, rig.Combat.HeldWeapon(rig.Defender), WGMeleeStat.LightGuardShare);
            Assert.That(share, Is.LessThan(1f), "A held guard pays less than the swing, so it outlasts mashing.");
            Assert.That(rig.Stamina(rig.Defender) - defender, Is.EqualTo(price * share).Within(0.01f),
                "...and the held guard that stops it pays its share.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LightSwingsInARowCostMore()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair);
        var melee = rig.Entities.System<SharedMeleeWeaponSystem>();

        await pair.Server.WaitAssertion(() =>
        {
            // Swing away from the defender, so nothing is hit and only the swings' costs move the stamina.
            rig.Entities.System<SharedTransformSystem>().SetWorldPosition(rig.Defender, new System.Numerics.Vector2(5f, 5f));
            var price = rig.Combat.LightCost(rig.Attacker, rig.AttackerKnife);
            var step = rig.Combat.Stat(rig.Attacker, rig.AttackerKnife, WGMeleeStat.LightChainCost);
            Assert.That(step, Is.GreaterThan(0f));

            float Swing()
            {
                var before = rig.Stamina(rig.Attacker);
                rig.KnifeMelee.NextAttack = rig.Now;
                Assert.That(melee.AttemptLightAttack(rig.Attacker, rig.AttackerKnife, rig.KnifeMelee, rig.Defender));
                return rig.Stamina(rig.Attacker) - before;
            }

            Assert.That(Swing(), Is.EqualTo(price).Within(0.01f), "The first light swing costs the plain price.");
            Assert.That(Swing(), Is.EqualTo(price + step).Within(0.01f), "One right after it costs more.");
            Assert.That(Swing(), Is.EqualTo(price + 2f * step).Within(0.01f), "And the next more again.");

            rig.Att.LightChainResetAt = rig.Now;
            Assert.That(Swing(), Is.EqualTo(price).Within(0.01f), "A pause resets the chain.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ALandedLightBlowIsFree()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair, defenderArmed: true);
        var melee = rig.Entities.System<SharedMeleeWeaponSystem>();

        await pair.Server.WaitAssertion(() =>
        {
            var price = rig.Combat.LightCost(rig.Attacker, rig.AttackerKnife);

            float Swing()
            {
                var before = rig.Stamina(rig.Attacker);
                rig.KnifeMelee.NextAttack = rig.Now;
                Assert.That(melee.AttemptLightAttack(rig.Attacker, rig.AttackerKnife, rig.KnifeMelee, rig.Defender));
                return rig.Stamina(rig.Attacker) - before;
            }

            Assert.That(Swing(), Is.Zero.Within(0.01f), "A light blow that lands costs its swinger nothing.");
            Assert.That(rig.Att.LightChain, Is.Zero, "...and doesn't build the chain.");

            Assert.That(rig.Combat.TryRaiseGuard((rig.Defender, rig.Def)));
            rig.Def.ParryWindowEnd = rig.Now;
            Assert.That(Swing(), Is.EqualTo(price).Within(0.01f), "One a guard stops pays in full.");
            Assert.That(rig.Att.LightChain, Is.EqualTo(1), "...and builds the chain.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Concussive gauntlets ran out of stamina within seconds of mining: swings at walls and rocks are free.</summary>
    [Test]
    public async Task BreakingThingsCostsNoStamina()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair);
        var melee = rig.Entities.System<SharedMeleeWeaponSystem>();

        await pair.Server.WaitAssertion(() =>
        {
            rig.Entities.System<SharedTransformSystem>().SetWorldPosition(rig.Defender, new System.Numerics.Vector2(5f, 5f));
            var wall = rig.Entities.Spawn("WallSolid", rig.Coords);
            var price = rig.Combat.LightCost(rig.Attacker, rig.AttackerKnife);

            float Swing(EntityUid target)
            {
                var before = rig.Stamina(rig.Attacker);
                rig.KnifeMelee.NextAttack = rig.Now;
                Assert.That(melee.AttemptLightAttack(rig.Attacker, rig.AttackerKnife, rig.KnifeMelee, target));
                return rig.Stamina(rig.Attacker) - before;
            }

            for (var i = 0; i < 20; i++)
            {
                Assert.That(Swing(wall), Is.Zero.Within(0.01f), $"Swing {i + 1} at a wall cost stamina.");
            }

            Assert.That(rig.Att.LightChain, Is.Zero, "Swings at a wall built up the chain.");
            Assert.That(Swing(rig.Defender), Is.EqualTo(price).Within(0.01f), "A swing at a body still costs its price.");

            // Even a fighter too tired to swing at a body can keep breaking a wall.
            var stamina = rig.Entities.GetComponent<StaminaComponent>(rig.Attacker);
            rig.Entities.System<StaminaSystem>().TakeStaminaDamage(rig.Attacker,
                stamina.CritThreshold - price / 2f - stamina.StaminaDamage, visual: false);
            Assert.That(Swing(wall), Is.Zero.Within(0.01f));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ASecondBladeFollowsUpAHeavyAsAHeavy()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair);

        await pair.Server.WaitAssertion(() =>
        {
            var second = rig.Entities.Spawn(Knife, rig.Coords);
            Assert.That(rig.Entities.System<SharedHandsSystem>().TryPickupAnyHand(rig.Attacker, second, checkActionBlocker: false, animate: false));
            var coords = rig.Entities.GetNetCoordinates(rig.Entities.GetComponent<TransformComponent>(rig.Defender).Coordinates);
            var targets = new List<NetEntity> { rig.Entities.GetNetEntity(rig.Defender) };
            var first = new HeavyAttackEvent(rig.Entities.GetNetEntity(rig.AttackerKnife), targets, coords);
            var follow = new HeavyAttackEvent(rig.Entities.GetNetEntity(second), targets, coords);

            rig.Entities.EnsureComponent<ActiveMultihitComponent>(second);
            Assert.That(rig.Combat.CanSwing(rig.Attacker, second, follow, false));
            Assert.That(rig.Att.Releasing, Is.False, "A follow-up with no released heavy before it stays plain.");

            rig.KnifeMelee.NextAttack = rig.Now;
            Assert.That(rig.Combat.TryStartWindup(rig.Attacker, rig.AttackerKnife));
            rig.Att.WindupEnd = rig.Now;
            Assert.That(rig.Combat.CanSwing(rig.Attacker, rig.AttackerKnife, first, true), "The first blade's heavy releases.");
            Assert.That(rig.Combat.CanSwing(rig.Attacker, second, follow, false));
            Assert.That(rig.Att.Releasing, "The second blade's follow-up lands as a heavy.");

            rig.Entities.RemoveComponent<ActiveMultihitComponent>(second);
            Assert.That(rig.Combat.CanSwing(rig.Attacker, second, follow, false));
            Assert.That(rig.Att.Releasing, Is.False, "A heavy made by code that isn't a follow-up stays plain.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AReleasedHeavyLandsWholeOnABody()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair);
        var melee = rig.Entities.System<SharedMeleeWeaponSystem>();

        await pair.Server.WaitAssertion(() =>
        {
            var start = rig.Total(rig.Defender);
            rig.KnifeMelee.NextAttack = rig.Now;
            Assert.That(melee.AttemptLightAttack(rig.Attacker, rig.AttackerKnife, rig.KnifeMelee, rig.Defender));
            var light = (rig.Total(rig.Defender) - start).Float();
            Assert.That(light, Is.GreaterThan(0f), "The light blow lands.");

            rig.KnifeMelee.NextAttack = rig.Now;
            Assert.That(rig.Combat.TryStartWindup(rig.Attacker, rig.AttackerKnife));
            rig.Att.WindupEnd = rig.Now;
            start = rig.Total(rig.Defender);
            var coords = rig.Entities.GetComponent<TransformComponent>(rig.Defender).Coordinates;
            Assert.That(melee.AttemptHeavyAttack(rig.Attacker, rig.AttackerKnife, rig.KnifeMelee,
                new List<EntityUid> { rig.Defender }, coords));
            var heavy = (rig.Total(rig.Defender) - start).Float();
            Assert.That(heavy, Is.GreaterThan(light * 1.5f),
                "A released heavy lands its whole bonus on a body, not the weapon's half share of it.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ASwingHitsEachBodyOnce()
    {
        await using var pair = await PoolManager.GetServerClient();
        var once = await Swing(1);
        var repeated = await Swing(5);
        Assert.That(once, Is.GreaterThan(0f), "The swing lands.");
        Assert.That(repeated, Is.EqualTo(once).Within(0.01f), "A target named several times takes one blow.");

        await pair.CleanReturnAsync();
        return;

        async Task<float> Swing(int times)
        {
            var rig = await Setup(pair);
            var dealt = 0f;
            await pair.Server.WaitAssertion(() =>
            {
                rig.KnifeMelee.NextAttack = rig.Now;
                Assert.That(rig.Combat.TryStartWindup(rig.Attacker, rig.AttackerKnife));
                rig.Att.WindupEnd = rig.Now;
                var start = rig.Total(rig.Defender);
                var coords = rig.Entities.GetComponent<TransformComponent>(rig.Defender).Coordinates;
                Assert.That(rig.Entities.System<SharedMeleeWeaponSystem>().AttemptHeavyAttack(rig.Attacker, rig.AttackerKnife, rig.KnifeMelee,
                    Enumerable.Repeat(rig.Defender, times).ToList(), coords));
                dealt = (rig.Total(rig.Defender) - start).Float();
            });
            return dealt;
        }
    }

    [Test]
    public async Task AFoePressedCloseIsStillInFront()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair);

        await pair.Server.WaitAssertion(() =>
        {
            // Beside the defender's centre, a hair to the front: square to its facing, measured from the centre.
            var transform = rig.Entities.System<SharedTransformSystem>();
            transform.SetWorldPosition(rig.Attacker, new System.Numerics.Vector2(0.25f, -0.05f));
            Assert.That(rig.Combat.Faces(rig.Defender, rig.Attacker, 120f), "The cone is measured from behind the body.");
            transform.SetWorldPosition(rig.Attacker, new System.Numerics.Vector2(1f, 0.2f));
            Assert.That(rig.Combat.Faces(rig.Defender, rig.Attacker, 120f), Is.False, "A foe at the side is still beside.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NpcsGuardARunOfLightBlows()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair, defender: "MobSalvager");
        var melee = rig.Entities.System<SharedMeleeWeaponSystem>();

        await pair.Server.WaitAssertion(() =>
        {
            rig.Entities.System<NPCSystem>().SleepNPC(rig.Defender);
            rig.Entities.System<SharedCombatModeSystem>().SetInCombatMode(rig.Defender, true);
            // Fists, so three blows can't put the NPC down before it guards.
            Assert.That(rig.Entities.System<SharedHandsSystem>().TryDrop(rig.Attacker, rig.AttackerKnife, checkActionBlocker: false));
            var fists = rig.Entities.GetComponent<MeleeWeaponComponent>(rig.Attacker);

            // Blows from behind don't count: the NPC faces north, away from the attacker in the south.
            var transform = rig.Entities.System<SharedTransformSystem>();
            transform.SetWorldRotation(rig.Defender, new Angle(Math.PI));
            for (var i = 0; i < 3; i++)
            {
                fists.NextAttack = rig.Now;
                Assert.That(melee.AttemptLightAttack(rig.Attacker, rig.Attacker, fists, rig.Defender));
            }

            Assert.That(rig.Def.Guarding, Is.False, "An NPC flanked from behind doesn't snap round to guard.");
            transform.SetWorldRotation(rig.Defender, Angle.Zero);
            for (var i = 0; i < 2; i++)
            {
                fists.NextAttack = rig.Now;
                Assert.That(melee.AttemptLightAttack(rig.Attacker, rig.Attacker, fists, rig.Defender));
            }

            Assert.That(rig.Def.Guarding, Is.False, "Two light blows don't make an NPC guard.");
            fists.NextAttack = rig.Now;
            Assert.That(melee.AttemptLightAttack(rig.Attacker, rig.Attacker, fists, rig.Defender));
            Assert.That(rig.Def.Guarding, "The third in a row does.");
            Assert.That(rig.Def.ParryWindowEnd, Is.LessThanOrEqualTo(rig.Def.GuardRaisedAt), "A reflex guard never parries.");

            var own = rig.Combat.HeldWeapon(rig.Defender);
            var swing = new LightAttackEvent(rig.Entities.GetNetEntity(rig.Attacker), rig.Entities.GetNetEntity(own),
                rig.Entities.GetNetCoordinates(rig.Entities.GetComponent<TransformComponent>(rig.Attacker).Coordinates));
            Assert.That(rig.Combat.CanSwing(rig.Defender, own, swing, false), Is.False, "An NPC doesn't swing out of its reflex guard.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AFighterCatchesItsBreath()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair);
        var server = pair.Server;
        var ticks = (int) Math.Ceiling(0.6 / rig.Timing.TickPeriod.TotalSeconds);
        var staminas = rig.Entities.System<StaminaSystem>();

        await server.WaitAssertion(() =>
        {
            staminas.TakeStaminaDamage(rig.Attacker, 30f);
            staminas.TakeStaminaDamage(rig.Defender, 30f);
            rig.Att.LastExertion = rig.Now - TimeSpan.FromSeconds(5);
            Assert.That(rig.Combat.TryRaiseGuard((rig.Defender, rig.Def)), "The defender keeps busy guarding.");
        });

        await server.WaitRunTicks(ticks);
        await server.WaitAssertion(() =>
        {
            // The usual recovery waits three seconds after any loss; neither has waited that long.
            Assert.That(rig.Stamina(rig.Attacker), Is.LessThan(29f), "A fighter at rest catches its breath.");
            Assert.That(rig.Stamina(rig.Defender), Is.GreaterThanOrEqualTo(30f), "One holding guard doesn't.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NpcsGuardWindupsTheyCanSee()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair, defender: "MobSalvager");
        var server = pair.Server;
        var period = rig.Timing.TickPeriod.TotalSeconds;
        int Ticks(double seconds) => (int) Math.Ceiling(seconds / period);

        await server.WaitAssertion(() =>
        {
            // Hold the AI still; the guard reaction only needs the NPC to be one.
            rig.Entities.GetComponent<Content.Server.NPC.HTN.HTNComponent>(rig.Defender).SleepPlayerCheckRangeOverride = NPCSystem.ManualSleepRange;
            rig.Entities.System<NPCSystem>().SleepNPC(rig.Defender);
            rig.Entities.System<SharedCombatModeSystem>().SetInCombatMode(rig.Defender, true);
            // Facing north, away from the attacker in the south.
            rig.Entities.System<SharedTransformSystem>().SetWorldRotation(rig.Defender, new Angle(Math.PI));
            rig.KnifeMelee.NextAttack = rig.Now;
            Assert.That(rig.Combat.TryStartWindup(rig.Attacker, rig.AttackerKnife));
        });

        await server.WaitRunTicks(Ticks(0.4));
        await server.WaitAssertion(() =>
        {
            Assert.That(rig.Def.Guarding, Is.False, "A windup behind an NPC catches it unguarded.");
            rig.Entities.System<SharedTransformSystem>().SetWorldRotation(rig.Defender, Angle.Zero);
            rig.Combat.EndWindup((rig.Attacker, rig.Att));
            rig.KnifeMelee.NextAttack = rig.Now;
            Assert.That(rig.Combat.TryStartWindup(rig.Attacker, rig.AttackerKnife));
        });

        await server.WaitRunTicks(Ticks(0.1));
        await server.WaitAssertion(() => Assert.That(rig.Def.Guarding, Is.False, "An NPC takes a moment to react."));

        // Reactions vary between 0.2 and 0.4 s into the windup.
        await server.WaitRunTicks(Ticks(0.45));
        await server.WaitAssertion(() =>
        {
            Assert.That(rig.Def.Guarding, "An NPC facing a windup guards against it.");
            Assert.That(rig.Def.ParryWindowEnd, Is.LessThanOrEqualTo(rig.Def.GuardRaisedAt), "An NPC guards but never parries.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LoweredHandShieldSoaksNothing()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair);

        await pair.Server.WaitAssertion(() =>
        {
            var hands = rig.Entities.System<SharedHandsSystem>();
            var damageable = rig.Entities.System<DamageableSystem>();

            FixedPoint2 Soaked(string shieldId, bool worn = false, bool stowed = false)
            {
                var shield = rig.Entities.Spawn(shieldId, rig.Coords);
                Assert.That(hands.TryPickup(rig.Defender, shield, checkActionBlocker: false, animate: false));
                if (stowed)
                {
                    var containers = rig.Entities.System<SharedContainerSystem>();
                    var bag = rig.Entities.Spawn(null, rig.Coords);
                    Assert.That(containers.Insert(shield, containers.EnsureContainer<Container>(bag, "test")));
                }

                if (worn)
                    Assert.That(rig.Entities.System<InventorySystem>().TryEquip(rig.Defender, shield, "back", force: true), "A shield can be worn on the back.");
                var damage = new DamageSpecifier();
                damage.DamageDict["Blunt"] = FixedPoint2.New(10);
                damageable.TryChangeDamage(rig.Defender, damage, origin: rig.Attacker);
                var soaked = rig.Total(shield);
                rig.Entities.DeleteEntity(shield);
                return soaked;
            }

            Assert.That(Soaked("RiotShield"), Is.EqualTo(FixedPoint2.Zero), "A lowered riot shield takes no share of a blow.");
            Assert.That(Soaked("HeavyBallisticShield"), Is.GreaterThan(FixedPoint2.Zero), "The heavy ballistic shield still blocks lowered.");
            Assert.That(Soaked("HeavyBallisticShield", worn: true), Is.EqualTo(FixedPoint2.Zero), "A shield worn on the back takes no share of a blow.");
            Assert.That(Soaked("HeavyBallisticShield", stowed: true), Is.EqualTo(FixedPoint2.Zero), "A shield put away in a bag takes no share of a blow.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RaisedShieldMeetsShotsFromTheFront()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair);

        await pair.Server.WaitAssertion(() =>
        {
            var combat = rig.Combat;
            var damageable = rig.Entities.System<DamageableSystem>();
            var shield = rig.Entities.Spawn("RiotShield", rig.Coords);
            Assert.That(rig.Entities.System<SharedHandsSystem>().TryPickup(rig.Defender, shield, checkActionBlocker: false, animate: false));
            var behind = rig.Entities.Spawn("MobHuman", new MapCoordinates(0, 1, rig.Coords.MapId));
            Assert.That(combat.HeldShield(rig.Defender), Is.EqualTo(shield));

            void Hit(EntityUid from)
            {
                var damage = new DamageSpecifier();
                damage.DamageDict["Blunt"] = FixedPoint2.New(10);
                damageable.TryChangeDamage(rig.Defender, damage, origin: from);
            }

            Assert.That(combat.ShieldCovers(rig.Defender, shield, combat.IncomingDirection(rig.Defender, null, rig.Attacker)), Is.False,
                "A lowered shield covers nothing.");

            Assert.That(combat.TryRaiseGuard((rig.Defender, rig.Def)));
            Assert.That(combat.ShieldCovers(rig.Defender, shield, combat.IncomingDirection(rig.Defender, null, rig.Attacker)),
                "A shield raised in a guard covers its front.");
            Assert.That(combat.ShieldCovers(rig.Defender, shield, combat.IncomingDirection(rig.Defender, null, behind)), Is.False,
                "A raised shield doesn't cover its holder's back.");

            // The rig stands in vacuum, whose barotrauma may already have landed during setup; measure from here.
            var start = rig.Total(rig.Defender);
            var stamina = rig.Stamina(rig.Defender);
            Hit(rig.Attacker);
            Assert.That(rig.Total(rig.Defender), Is.EqualTo(start), "A raised shield takes a hit from the front.");
            Assert.That(rig.Total(shield), Is.GreaterThan(FixedPoint2.Zero));
            Assert.That(rig.Stamina(rig.Defender), Is.GreaterThan(stamina), "The guard pays for what its shield takes.");

            var soaked = rig.Total(shield);
            Hit(behind);
            Assert.That(rig.Total(rig.Defender), Is.GreaterThan(start), "A hit from behind gets past a raised shield.");
            Assert.That(rig.Total(shield), Is.EqualTo(soaked));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ShoveIntoGuardOnlyWinds()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair);

        await pair.Server.WaitAssertion(() =>
        {
            var stamina = rig.Entities.System<StaminaSystem>();
            var comp = rig.Entities.GetComponent<StaminaComponent>(rig.Defender);

            void Shove()
            {
                stamina.TakeStaminaDamage(rig.Defender, comp.CritThreshold - 5f - comp.StaminaDamage);
                var shove = new DisarmedEvent(rig.Defender, rig.Attacker, 0.25f);
                rig.Entities.EventBus.RaiseLocalEvent(rig.Defender, ref shove);
            }

            Assert.That(rig.Combat.TryRaiseGuard((rig.Defender, rig.Def)));
            Shove();
            Assert.That(comp.Critical, Is.False, "A shove into a raised guard only winds its target.");
            Assert.That(rig.Stamina(rig.Defender), Is.GreaterThan(comp.CritThreshold - 5f), "The guarded shove still costs stamina.");

            rig.Combat.GuardKey(rig.Defender, false);
            Shove();
            Assert.That(comp.Critical, "An unguarded shove can still floor a winded fighter.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A parried attacker that is deleted leaves no reference behind in the parrier's networked state.</summary>
    [Test]
    public async Task ADeletedAttackerLeavesNoAutoDefendSource()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(rig.Combat.TryRaiseGuard((rig.Defender, rig.Def)));
            Assert.That(rig.Combat.TryDefend(rig.Attacker, rig.Defender, rig.AttackerKnife, rig.KnifeMelee, false));
            Assert.That(rig.Def.AutoDefendSource, Is.EqualTo(rig.Attacker), "A parry remembers the attacker.");
            rig.Entities.DeleteEntity(rig.Attacker);
        });

        await pair.Server.WaitRunTicks(2);
        await pair.Server.WaitAssertion(() =>
            Assert.That(rig.Def.AutoDefendSource, Is.Null, "A deleted attacker is forgotten."));

        await pair.CleanReturnAsync();
    }
}
