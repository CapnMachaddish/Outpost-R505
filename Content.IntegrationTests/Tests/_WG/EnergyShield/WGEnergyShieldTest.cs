using System.Linq;
using System.Numerics;
using Content.Client._WG.EnergyShield;
using Content.IntegrationTests.Pair;
using Content.Shared._Mono.PersonalShield;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.Augments;
using Content.Shared._WG.EnergyShield;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Emp;
using Content.Shared.FixedPoint;
using Content.Shared.Inventory;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Projectiles;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Reflect;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._WG.EnergyShield;

/// <summary>Checks worn energy shields stop shots and thrown objects, let melee through and obey their limits.</summary>
[TestFixture]
public sealed class WGEnergyShieldTest
{
    private const string Bullet = "Bullet45_ACPFMJ";
    private const string Laser = "RedLaser";
    private const string Knife = "CombatKnife";
    private const string HeavySuit = "ClothingOuterHardsuitUIEnforcer";
    private const string MediumVest = "ClothingOuterArmorBasic";

    private static DamageSpecifier Damage(string type, int amount)
    {
        var damage = new DamageSpecifier();
        damage.DamageDict[type] = FixedPoint2.New(amount);
        return damage;
    }

    private sealed class Rig
    {
        public required IEntityManager Entities;
        public required MapCoordinates Coords;
        public EntityUid Human;
        public EntityUid Shooter;
        public EntityUid Emitter;

        public PersonalShieldComponent Field => Entities.GetComponent<PersonalShieldComponent>(Emitter);
        public FixedPoint2 Total => Entities.GetComponent<DamageableComponent>(Human).TotalDamage;
    }

    private static async Task<Rig> Raise(TestPair pair, string emitter, string suit = null, string slot = "neck")
    {
        var server = pair.Server;
        var entities = server.ResolveDependency<IEntityManager>();
        var inventory = entities.System<InventorySystem>();
        var toggle = entities.System<ItemToggleSystem>();
        Rig rig = null!;

        await server.WaitAssertion(() =>
        {
            entities.System<SharedMapSystem>().CreateMap(out var mapId);
            rig = new Rig { Entities = entities, Coords = new MapCoordinates(0, 0, mapId) };
            rig.Human = entities.Spawn("MobHuman", rig.Coords);
            rig.Shooter = entities.Spawn("MobHuman", new MapCoordinates(3, 0, mapId));
            rig.Emitter = entities.Spawn(emitter, rig.Coords);
            if (suit != null)
                Assert.That(inventory.TryEquip(rig.Human, entities.Spawn(suit, rig.Coords), "outerClothing", silent: true, force: true));
            Assert.That(inventory.TryEquip(rig.Human, rig.Emitter, slot, silent: true, force: true), Is.True);
            Assert.That(toggle.TryActivate(rig.Emitter, rig.Human, predicted: false), Is.True);
        });

        await server.WaitRunTicks(300);
        await server.WaitAssertion(() =>
        {
            Assert.That(rig.Field.IsUp, Is.True, "The field should be up after spin-up.");
            // Fields start empty; the rig tops this one up so each test starts from a charged field.
            rig.Field.Runtime.Charge = rig.Field.Shield.MaxCharge;
            entities.Dirty(rig.Emitter, rig.Field);
        });
        return rig;
    }

    /// <summary>An emitter kept in a deposit box carries the time of its last hit on an earlier round's clock.</summary>
    [Test]
    public async Task RechargesAfterAnEarlierRound()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var rig = await Raise(pair, "WGEnergyShieldCivilian");

        await server.WaitPost(() =>
        {
            rig.Field.Runtime.Charge = 1f;
            rig.Entities.GetComponent<WGEnergyShieldComponent>(rig.Emitter).RechargeAt = server.Timing.CurTime + TimeSpan.FromHours(3);
        });
        await server.WaitRunTicks(60);
        await server.WaitAssertion(() =>
            Assert.That(rig.Field.Runtime.Charge, Is.GreaterThan(1f), "The field waits for a time from an earlier round."));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StopsShotsAndBeamsButNotBlades()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var rig = await Raise(pair, "WGEnergyShieldCivilian");
        var entities = rig.Entities;
        var damageable = entities.System<DamageableSystem>();

        await server.WaitAssertion(() =>
        {
            // The rig stands in vacuum, which the field rightly lets through; measure from here.
            var start = rig.Total;
            var charge = rig.Field.Runtime.Charge;
            var bullet = entities.Spawn(Bullet, rig.Coords);
            damageable.TryChangeDamage(rig.Human, Damage("Piercing", 20), origin: rig.Shooter, tool: bullet);
            Assert.That(rig.Total, Is.EqualTo(start), "A bullet stops at the field.");
            Assert.That(rig.Field.Runtime.Charge, Is.EqualTo(charge - 20f).Within(0.01f), "The round costs its damage, once.");

            charge = rig.Field.Runtime.Charge;
            var beam = entities.Spawn(Laser, rig.Coords);
            damageable.TryChangeDamage(rig.Human, Damage("Heat", 20), origin: rig.Shooter, tool: beam);
            Assert.That(rig.Total, Is.EqualTo(start), "A laser stops at the field.");
            Assert.That(rig.Field.Runtime.Charge, Is.EqualTo(charge - 35f).Within(0.01f), "Lasers drain the field 1.75 times as fast.");

            charge = rig.Field.Runtime.Charge;
            var rock = entities.Spawn("SheetSteel1", rig.Coords);
            entities.EnsureComponent<ThrownItemComponent>(rock);
            damageable.TryChangeDamage(rig.Human, Damage("Blunt", 10), origin: rig.Shooter, tool: rock);
            Assert.That(rig.Total, Is.EqualTo(start), "A thrown object stops at the field.");
            Assert.That(rig.Field.Runtime.Charge, Is.EqualTo(charge - 10f).Within(0.01f));

            charge = rig.Field.Runtime.Charge;
            var field = entities.GetComponent<WGEnergyShieldComponent>(rig.Emitter);
            field.RechargeAt = TimeSpan.Zero;
            var knife = entities.Spawn(Knife, rig.Coords);
            damageable.TryChangeDamage(rig.Human, Damage("Slash", 20), origin: rig.Shooter, tool: knife);
            Assert.That(rig.Total, Is.GreaterThan(start), "A blade passes straight through.");
            Assert.That(rig.Field.Runtime.Charge, Is.EqualTo(charge).Within(0.01f), "A blade costs the field nothing.");
            Assert.That(field.RechargeAt, Is.GreaterThan(server.Timing.CurTime), "A blade through the field puts off its recharge.");

            var before = rig.Total;
            damageable.TryChangeDamage(rig.Human, Damage("Blunt", 10), origin: rig.Shooter);
            Assert.That(rig.Total, Is.GreaterThan(before), "A blast or blow with no ranged tool passes through.");

            // Firing out of the field keeps it from recharging, as a hit would.
            field.RechargeAt = TimeSpan.Zero;
            var gun = entities.Spawn("WeaponPistolMk58", rig.Coords);
            var shot = new SelfBeforeGunShotEvent(rig.Human, (gun, entities.GetComponent<GunComponent>(gun)), new());
            entities.EventBus.RaiseLocalEvent(rig.Human, shot);
            Assert.That(field.RechargeAt, Is.GreaterThan(server.Timing.CurTime), "A shot from inside puts off the recharge.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ARunningFieldGoesBeforeAReflectiveVest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var rig = await Raise(pair, "WGEnergyShieldCivilian", "ClothingOuterArmorReflective");
        var entities = rig.Entities;

        bool BoltTurned()
        {
            var bolt = entities.Spawn("BulletLaser", new MapCoordinates(2, 0, rig.Coords.MapId));
            var ev = new ProjectileReflectAttemptEvent(bolt, entities.GetComponent<ProjectileComponent>(bolt), false);
            entities.EventBus.RaiseLocalEvent(rig.Human, ref ev);
            return ev.Cancelled;
        }

        bool BeamTurned()
        {
            var beam = entities.Spawn(Laser, rig.Coords);
            var ev = new HitScanReflectAttemptEvent(rig.Shooter, rig.Shooter, ReflectType.Energy, new Vector2(-1, 0), false,
                Damage("Heat", 20), beam);
            entities.EventBus.RaiseLocalEvent(rig.Human, ref ev);
            return ev.Reflected;
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.System<InventorySystem>().TryGetSlotEntity(rig.Human, "outerClothing", out var vest));
            entities.GetComponent<ReflectComponent>(vest!.Value).ReflectProb = 1f;

            Assert.That(BoltTurned(), Is.False, "A laser bolt the field would stop is left to the field.");
            Assert.That(BeamTurned(), Is.False, "A beam the field would stop is left to the field.");

            entities.System<SharedPersonalShieldSystem>().Fracture((rig.Emitter, rig.Field));
            Assert.That(BoltTurned(), Is.True, "With the field down, the vest turns the bolt.");
            Assert.That(BeamTurned(), Is.True, "With the field down, the vest turns the beam.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ARunningFieldGoesBeforeAZaslon()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var rig = await Raise(pair, "WGEnergyShieldCivilian");
        var entities = rig.Entities;
        var transform = entities.System<SharedTransformSystem>();

        await server.WaitAssertion(() =>
        {
            // A raised Zaslon, fitted straight onto the rig's left hand.
            var hand = entities.System<SharedBodySystem>()
                .GetBodyChildrenOfType(rig.Human, BodyPartType.Hand, symmetry: BodyPartSymmetry.Left).Single().Id;
            var zaslon = new WGHandShieldComponent { Action = "WGActionToggleLeftHandShield" };
            entities.AddComponent(hand, zaslon);
            entities.EnsureComponent<WGHandShieldUserComponent>(rig.Human).Part = hand;

            var facing = transform.GetWorldRotation(rig.Human).ToWorldVec();
            var position = transform.GetWorldPosition(rig.Human);

            bool BoltStopped()
            {
                var bolt = entities.Spawn("BulletLaser", new MapCoordinates(position + facing * 2, rig.Coords.MapId));
                entities.System<SharedPhysicsSystem>().SetLinearVelocity(bolt, -facing * 10);
                var ev = new ProjectileReflectAttemptEvent(bolt, entities.GetComponent<ProjectileComponent>(bolt), false);
                entities.EventBus.RaiseLocalEvent(rig.Human, ref ev);
                return ev.Cancelled;
            }

            bool BeamTurned()
            {
                var ev = new HitScanReflectAttemptEvent(rig.Shooter, rig.Shooter, ReflectType.Energy, -facing, false,
                    Damage("Heat", 20), entities.Spawn(Laser, rig.Coords));
                entities.EventBus.RaiseLocalEvent(rig.Human, ref ev);
                return ev.Reflected;
            }

            // A knife thrown from in front is a blow to the Zaslon and a thrown object to the field.
            transform.SetWorldPosition(rig.Shooter, position + facing);
            var knife = entities.Spawn(Knife, rig.Coords);
            entities.EnsureComponent<ThrownItemComponent>(knife);
            void Throw() => entities.System<DamageableSystem>().TryChangeDamage(rig.Human, Damage("Slash", 10),
                origin: rig.Shooter, tool: knife);

            Assert.That(BoltStopped(), Is.False, "A bolt the field would stop is left to the field.");
            Assert.That(BeamTurned(), Is.False, "A beam the field would stop is left to the field.");
            var fieldCharge = rig.Field.Runtime.Charge;
            Throw();
            Assert.That(rig.Field.Runtime.Charge, Is.EqualTo(fieldCharge - 10f).Within(0.01f), "The field takes the thrown knife.");
            Assert.That(zaslon.Charge, Is.EqualTo(zaslon.MaxCharge), "The Zaslon paid for hits the field takes.");

            entities.System<SharedPersonalShieldSystem>().Fracture((rig.Emitter, rig.Field));
            Assert.That(BoltStopped(), "With the field down, the Zaslon stops the bolt.");
            Assert.That(BeamTurned(), "With the field down, the Zaslon turns the beam.");
            var zaslonCharge = zaslon.Charge;
            Assert.That(zaslonCharge, Is.LessThan(zaslon.MaxCharge), "The Zaslon pays once the field is down.");
            Throw();
            Assert.That(zaslon.Charge, Is.EqualTo(zaslonCharge - 10f).Within(0.01f), "With the field down, the Zaslon takes the knife.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AFieldSpinsUpEmptyAndChargesFromItsRegen()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var rig = await Raise(pair, "WGEnergyShieldMilitary");
        var toggle = rig.Entities.System<ItemToggleSystem>();
        var rate = server.Timing.TickRate;
        var charge = 0f;

        await server.WaitAssertion(() =>
            Assert.That(toggle.TryDeactivate(rig.Emitter, rig.Human, predicted: false), Is.True));
        await server.WaitRunTicks(rate);
        await server.WaitAssertion(() =>
            Assert.That(toggle.TryActivate(rig.Emitter, rig.Human, predicted: false), Is.True));

        // The tactical field spins up in 1.5 s and then fills at 15 a second.
        await server.WaitRunTicks(rate * 2);
        await server.WaitAssertion(() =>
        {
            Assert.That(rig.Field.IsUp, Is.True);
            charge = rig.Field.Runtime.Charge;
            Assert.That(charge, Is.LessThan(15f), "A full field switched off and on comes back empty.");
        });

        await server.WaitRunTicks(rate * 2);
        await server.WaitAssertion(() =>
            Assert.That(rig.Field.Runtime.Charge, Is.EqualTo(charge + 30f).Within(1.5f),
                "It fills from its regen, not all at once."));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ASpareEmitterWaitsOutTheFieldThatWentDown()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var rig = await Raise(pair, "WGEnergyShieldCivilian");
        var entities = rig.Entities;
        var toggle = entities.System<ItemToggleSystem>();
        var inventory = entities.System<InventorySystem>();
        EntityUid spare = default;

        await server.WaitAssertion(() =>
        {
            spare = entities.Spawn("WGEnergyShieldMilitary", rig.Coords);
            Assert.That(inventory.TryEquip(rig.Human, spare, "neck2", silent: true, force: true));

            Assert.That(toggle.TryDeactivate(rig.Emitter, rig.Human, predicted: false), Is.True);
            Assert.That(toggle.TryActivate(spare, rig.Human, predicted: false), Is.True,
                "A full field switched off leaves nothing to wait out.");
            Assert.That(toggle.TryDeactivate(spare, rig.Human, predicted: false), Is.True);
            Assert.That(toggle.TryActivate(rig.Emitter, rig.Human, predicted: false), Is.True);
        });

        await server.WaitRunTicks(300);
        await server.WaitAssertion(() =>
        {
            Assert.That(rig.Field.IsUp, Is.True);
            entities.System<SharedPersonalShieldSystem>().Fracture((rig.Emitter, rig.Field));
            Assert.That(toggle.TryActivate(spare, rig.Human, predicted: false), Is.False,
                "A spare emitter can't take over from a field that just broke.");
        });

        await server.WaitRunTicks(server.Timing.TickRate * 16);
        await server.WaitAssertion(() =>
            Assert.That(toggle.TryActivate(spare, rig.Human, predicted: false), Is.True,
                "Once the broken field's cooldown has passed, the spare may form."));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OverflowLandsAndCollapsesTheField()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var rig = await Raise(pair, "WGEnergyShieldCivilian");
        var entities = rig.Entities;

        await server.WaitAssertion(() =>
        {
            var start = rig.Total;
            rig.Field.Runtime.Charge = 5f;
            var bullet = entities.Spawn(Bullet, rig.Coords);
            entities.System<DamageableSystem>().TryChangeDamage(rig.Human, Damage("Piercing", 20), origin: rig.Shooter, tool: bullet);

            Assert.That((rig.Total - start).Float(), Is.EqualTo(15f).Within(1f), "The field takes 5 and the other 15 lands.");
            Assert.That(rig.Field.IsUp, Is.False, "An emptied field collapses.");
            Assert.That(entities.GetComponent<ItemToggleComponent>(rig.Emitter).Activated, Is.False);
        });

        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
            Assert.That(entities.HasComponent<WGEnergyShieldWearerComponent>(rig.Human), Is.False,
                "A collapsed field stops marking its wearer."));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StaminaPassesUnlessTheDeflectorStopsIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        var rig = await Raise(pair, "WGEnergyShieldCivilian");
        var stamina = rig.Entities.System<StaminaSystem>();
        await server.WaitAssertion(() =>
        {
            var bolt = rig.Entities.Spawn(Bullet, rig.Coords);
            stamina.TakeStaminaDamage(rig.Human, 30f, source: rig.Shooter, with: bolt);
            Assert.That(rig.Entities.GetComponent<StaminaComponent>(rig.Human).StaminaDamage, Is.GreaterThan(0f),
                "Stun bolts pass a standard field, so security can still stun.");
        });

        var deflector = await Raise(pair, "WGEnergyShieldStamina");
        await server.WaitAssertion(() =>
        {
            var entities = deflector.Entities;
            var charge = deflector.Field.Runtime.Charge;
            var start = deflector.Total;
            var bolt = entities.Spawn(Bullet, deflector.Coords);
            stamina.TakeStaminaDamage(deflector.Human, 30f, source: deflector.Shooter, with: bolt);
            Assert.That(entities.GetComponent<StaminaComponent>(deflector.Human).StaminaDamage, Is.EqualTo(0f),
                "The deflector stops stun bolts.");
            Assert.That(deflector.Field.Runtime.Charge, Is.EqualTo(charge - 30f).Within(0.01f));

            var baton = entities.Spawn(Knife, deflector.Coords);
            stamina.TakeStaminaDamage(deflector.Human, 30f, source: deflector.Shooter, with: baton);
            Assert.That(entities.GetComponent<StaminaComponent>(deflector.Human).StaminaDamage, Is.GreaterThan(0f),
                "A baton or blade still tires a deflector's wearer.");

            var tired = entities.GetComponent<StaminaComponent>(deflector.Human).StaminaDamage;
            charge = deflector.Field.Runtime.Charge;
            var thrown = entities.Spawn(Knife, deflector.Coords);
            entities.EnsureComponent<ThrownItemComponent>(thrown);
            stamina.TakeStaminaDamage(deflector.Human, 30f, source: deflector.Shooter, with: thrown);
            Assert.That(entities.GetComponent<StaminaComponent>(deflector.Human).StaminaDamage, Is.EqualTo(tired).Within(0.01f),
                "A thrown baton is a missile, and the deflector stops it.");
            Assert.That(deflector.Field.Runtime.Charge, Is.EqualTo(charge - 30f).Within(0.01f));

            charge = deflector.Field.Runtime.Charge;
            var landed = entities.Spawn(Bullet, deflector.Coords);
            stamina.TakeStaminaDamage(deflector.Human, 10f, source: landed);
            Assert.That(entities.GetComponent<StaminaComponent>(deflector.Human).StaminaDamage, Is.EqualTo(tired).Within(0.01f),
                "A bolt that tires through its own collision names no tool, and is still stopped.");
            Assert.That(deflector.Field.Runtime.Charge, Is.EqualTo(charge - 10f).Within(0.01f));

            // A shove names its shover and no tool.
            charge = deflector.Field.Runtime.Charge;
            stamina.TakeStaminaDamage(deflector.Human, 10f, source: deflector.Shooter);
            Assert.That(entities.GetComponent<StaminaComponent>(deflector.Human).StaminaDamage, Is.GreaterThan(tired),
                "A shove gets through a deflector.");
            Assert.That(deflector.Field.Runtime.Charge, Is.EqualTo(charge).Within(0.01f), "A shove costs the field nothing.");

            var bullet = entities.Spawn(Bullet, deflector.Coords);
            entities.System<DamageableSystem>().TryChangeDamage(deflector.Human, Damage("Piercing", 20),
                origin: deflector.Shooter, tool: bullet);
            Assert.That(deflector.Total, Is.GreaterThan(start), "Lethal rounds pass the deflector.");
        });

        await pair.CleanReturnAsync();
    }

    [TestCase("ClothingOuterHardsuitNfsdExperimental", 300f)]
    [TestCase("ClothingOuterHardsuitViperGroupShield", 250f)]
    public async Task ShieldSuitsCarryABuiltInField(string suit, float maxCharge)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var rig = await Raise(pair, suit, slot: "outerClothing");
        var entities = rig.Entities;
        var damageable = entities.System<DamageableSystem>();

        await server.WaitAssertion(() =>
        {
            Assert.That(rig.Field.Shield.MaxCharge, Is.EqualTo(maxCharge), "The suit's field has its own grade.");
            var start = rig.Total;
            var charge = rig.Field.Runtime.Charge;
            damageable.TryChangeDamage(rig.Human, Damage("Piercing", 20), origin: rig.Shooter,
                tool: entities.Spawn(Bullet, rig.Coords));
            Assert.That(rig.Total, Is.EqualTo(start), "A bullet stops at the suit's field.");
            Assert.That(rig.Field.Runtime.Charge, Is.EqualTo(charge - 20f).Within(0.01f));

            damageable.TryChangeDamage(rig.Human, Damage("Slash", 20), origin: rig.Shooter,
                tool: entities.Spawn(Knife, rig.Coords));
            Assert.That(rig.Total, Is.GreaterThan(start), "A blade passes the suit's field too.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EmpCollapsesOrDrainsByRetention()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        var civilian = await Raise(pair, "WGEnergyShieldCivilian");
        var hardened = await Raise(pair, "WGEnergyShieldBulwark");
        var emp = civilian.Entities.System<SharedEmpSystem>();

        await server.WaitAssertion(() =>
        {
            var full = hardened.Field.Runtime.Charge;
            emp.EmpPulse(civilian.Coords, 2f, 1000f, TimeSpan.FromSeconds(5));
            emp.EmpPulse(hardened.Coords, 2f, 1000f, TimeSpan.FromSeconds(5));

            Assert.That(civilian.Field.IsUp, Is.False, "An EMP collapses a civilian field.");
            Assert.That(hardened.Field.IsUp, Is.True, "A hardened field rides it out.");
            Assert.That(hardened.Field.Runtime.Charge, Is.EqualTo(full * 0.25f).Within(0.5f), "It keeps a quarter of its charge.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AnyFieldFormsOverAnyArmorButOnePerBody()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.ResolveDependency<IEntityManager>();
        var inventory = entities.System<InventorySystem>();
        var toggle = entities.System<ItemToggleSystem>();

        await server.WaitAssertion(() =>
        {
            entities.System<SharedMapSystem>().CreateMap(out var mapId);
            var coords = new MapCoordinates(0, 0, mapId);

            var heavy = entities.Spawn("MobHuman", coords);
            Assert.That(inventory.TryEquip(heavy, entities.Spawn(HeavySuit, coords), "outerClothing", silent: true, force: true));
            var civilian = entities.Spawn("WGEnergyShieldCivilian", coords);
            var spare = entities.Spawn("WGEnergyShieldMilitary", coords);
            Assert.That(inventory.TryEquip(heavy, civilian, "neck", silent: true, force: true));
            Assert.That(inventory.TryEquip(heavy, spare, "neck2", silent: true, force: true));
            Assert.That(toggle.TryActivate(civilian, heavy, predicted: false), Is.True, "Even a civilian field forms over heavy armor.");
            Assert.That(toggle.TryActivate(spare, heavy, predicted: false), Is.False, "A body runs one field at a time.");

            var vested = entities.Spawn("MobHuman", coords);
            var tactical = entities.Spawn("WGEnergyShieldMilitary", coords);
            Assert.That(inventory.TryEquip(vested, entities.Spawn(MediumVest, coords), "outerClothing", silent: true, force: true));
            Assert.That(inventory.TryEquip(vested, tactical, "neck", silent: true, force: true));
            var unshielded = entities.GetComponent<MovementSpeedModifierComponent>(vested).WalkSpeedModifier;
            Assert.That(toggle.TryActivate(tactical, vested, predicted: false), Is.True);
            Assert.That(entities.GetComponent<MovementSpeedModifierComponent>(vested).WalkSpeedModifier,
                Is.EqualTo(unshielded * 0.85f).Within(0.01f), "A running field slows its wearer by 15%.");
            Assert.That(inventory.TryUnequip(vested, "outerClothing", silent: true, force: true));
            Assert.That(inventory.TryEquip(vested, entities.Spawn(HeavySuit, coords), "outerClothing", silent: true, force: true));
            Assert.That(entities.GetComponent<ItemToggleComponent>(tactical).Activated, Is.True,
                "A field holds when heavier armor goes on.");

            var bulky = entities.Spawn("MobHuman", coords);
            var bulwark = entities.Spawn("WGEnergyShieldBulwark", coords);
            Assert.That(inventory.TryEquip(bulky, bulwark, "neck", silent: true, force: true));
            var walk = entities.GetComponent<MovementSpeedModifierComponent>(bulky).WalkSpeedModifier;
            Assert.That(toggle.TryActivate(bulwark, bulky, predicted: false), Is.True);
            Assert.That(entities.GetComponent<MovementSpeedModifierComponent>(bulky).WalkSpeedModifier,
                Is.EqualTo(walk * 0.65f).Within(0.01f), "The bulwark slows its wearer by 35%.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheFieldWrapsItsWearerAndRipplesOnHits()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var rig = await Raise(pair, "WGEnergyShieldCivilian");
        // Hits are sent to the players who can see the wearer, so the test player needs a body beside it.
        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, rig.Shooter));
        // The rig fills the field after it spun up empty; give the skin its 5 s linger and 1 s fade from then.
        await pair.RunTicksSync(server.Timing.TickRate * 7);

        var netHuman = rig.Entities.GetNetEntity(rig.Human);
        WGEnergyShieldSkinComponent Skin() =>
            client.EntMan.GetComponent<WGEnergyShieldSkinComponent>(client.EntMan.GetEntity(netHuman));

        await client.WaitAssertion(() =>
        {
            var human = client.EntMan.GetEntity(netHuman);
            Assert.That(client.EntMan.HasComponent<WGEnergyShieldSkinComponent>(human), "A running field puts a skin on its wearer.");
            Assert.That(client.System<SpriteSystem>().HasPostShader(human, WGEnergyShieldSkinSystem.Pass), Is.True,
                "A running field keeps its post-shader attached for the subtle idle rim.");
            Assert.That(Skin().Presence, Is.EqualTo(0f).Within(0.01f),
                "A full idle field drops its interior hex presence.");
        });

        await server.WaitAssertion(() =>
        {
            var bullet = rig.Entities.Spawn(Bullet, rig.Coords);
            rig.Entities.System<DamageableSystem>().TryChangeDamage(rig.Human, Damage("Piercing", 10),
                origin: rig.Shooter, tool: bullet, targetPart: TargetBodyPart.LeftArm);
        });
        // The client applies the server's ticks a few behind.
        await pair.RunTicksSync(12);

        await client.WaitAssertion(() =>
        {
            var hits = Skin().Hits;
            Assert.That(hits, Has.Count.EqualTo(1), "A stopped hit ripples the field.");
            Assert.That(hits[0].Part, Is.EqualTo(TargetBodyPart.LeftArm), "...on the limb it struck.");
            Assert.That(hits[0].Limb, Is.EqualTo(-1), "A species body has no custom part to ripple on.");
            Assert.That(hits[0].Through, Is.False);
            Assert.That(client.System<SpriteSystem>().HasPostShader(client.EntMan.GetEntity(netHuman), WGEnergyShieldSkinSystem.Pass),
                "A hit shows the field, drawn as a pass over the wearer's sprite.");
            Assert.That(Skin().Presence, Is.GreaterThan(0f), "A hit raises the field's interior hex presence.");
        });

        // It waits out its recharge delay, refills, lingers five seconds, then fades its interior hexes back to the idle rim.
        await pair.RunTicksSync(450);
        await client.WaitAssertion(() =>
        {
            Assert.That(client.System<SpriteSystem>().HasPostShader(client.EntMan.GetEntity(netHuman), WGEnergyShieldSkinSystem.Pass),
                Is.True, "Recharged and left alone, the field keeps its subtle idle rim.");
            Assert.That(Skin().Presence, Is.EqualTo(0f).Within(0.01f), "Recharged and left alone, the interior hexes fade out.");
        });

        await server.WaitAssertion(() =>
            Assert.That(rig.Entities.System<ItemToggleSystem>().TryDeactivate(rig.Emitter, rig.Human, predicted: false)));
        await pair.RunTicksSync(12);
        await client.WaitAssertion(() =>
        {
            Assert.That(Skin().OffAt, Is.Not.Null, "Switched off, the field starts to break away.");
            Assert.That(client.System<SpriteSystem>().HasPostShader(client.EntMan.GetEntity(netHuman), WGEnergyShieldSkinSystem.Pass),
                "...and shows while it does, even from hidden.");
        });

        await pair.RunTicksSync(90);
        await client.WaitAssertion(() =>
        {
            var human = client.EntMan.GetEntity(netHuman);
            Assert.That(client.EntMan.HasComponent<WGEnergyShieldSkinComponent>(human), Is.False, "Once it has broken away the skin is gone.");
            Assert.That(client.System<SpriteSystem>().HasPostShader(human, WGEnergyShieldSkinSystem.Pass), Is.False);
        });

        await pair.CleanReturnAsync();
    }
}
