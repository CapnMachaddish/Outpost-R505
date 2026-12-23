#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._Crescent.ShipShields;
using Content.Server._Mono.Detection;
using Content.Server._WG.ShipModules;
using Content.Server._WG.ShipShields;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._Crescent.ShipShields;
using Content.Shared._WG.ShipModules;
using Content.Shared._WG.ShipShields;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Radiation.Components;
using Content.Shared.Shuttles.Components;
using Content.Shared.Tiles;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.ShipModules;

/// <summary>Checks the heat sinks, the ill-advised modules, heavy armor, safety overrides and the burn drive on a test hull.</summary>
[TestFixture]
public sealed class WGShipHullmodsTest
{
    private const string Radiator = "WGShipModuleRadiatorFins";
    private const string Flush = "WGShipModuleEmergencyFlush";
    private const string Exchanger = "WGShipModuleHeatExchanger";
    private const string Redline = "WGShipModuleRedlineReactor";
    private const string Last = "WGShipModuleLastArgument";
    private const string Unshielded = "WGShipModuleUnshieldedReactor";
    private const string BurnHull = "WGShipModuleBurnTheHull";
    private const string Armor = "WGShipModuleHeavyArmor";
    private const string Overrides = "WGShipModuleSafetyOverrides";
    private const string BurnDrive = "WGShipModuleBurnDrive";
    private const string Gun = "WeaponTurretL85Autocannon";

    /// <summary>A small walled hull with a powered helm, a pilot and, if asked, a raised shield.</summary>
    private sealed class Hull
    {
        public TestPair Pair = default!;
        public TestMapData Map = default!;
        public IEntityManager Entities = default!;
        public WGShipModuleSystem Modules = default!;
        public WGShipTuningSystem Tuning = default!;
        public ShipShieldsSystem Shields = default!;
        public EntityUid Grid;
        public EntityUid Helm;
        public EntityUid Pilot;
        public EntityUid Gun;
        public EntityUid Generator;
        public readonly List<EntityUid> Walls = new();

        public float Heat => Shields.GetWolfgateShipHeat(Grid).Heat;
        public float Capacity => Shields.GetWolfgateShipHeat(Grid).Capacity;
        public float Hard => Shields.GetWolfgateShipHardHeat(Grid);
        public Task Post(Action act) => Pair.Server.WaitPost(act);
        public Task Assertion(Action act) => Pair.Server.WaitAssertion(act);

        public Task Seconds(float seconds)
        {
            var timing = Pair.Server.ResolveDependency<IGameTiming>();
            return Pair.RunTicksSync((int) MathF.Ceiling(seconds / (float) timing.TickPeriod.TotalSeconds));
        }

        public EntityCoordinates At(int x, int y) => new(Grid, new Vector2(x + 0.5f, y + 0.5f));

        public WGShipModuleLock Lock(string module)
        {
            var timing = Pair.Server.ResolveDependency<IGameTiming>();
            var prototypes = Pair.Server.ResolveDependency<IPrototypeManager>();
            return Modules.GetLock(Grid, Entities.GetComponent<WGShipModuleBayComponent>(Grid),
                prototypes.Index<WGShipModulePrototype>(module), true, timing.CurTime);
        }

        public float FireRate()
        {
            var ev = new QueryFireRateMultiplierEvent(1f);
            Entities.EventBus.RaiseLocalEvent(Gun, ref ev);
            return 1f / ev.ReloadTimeMul;
        }

        public float GunDamage()
        {
            var ev = new GunDamageModifierEvent(1f);
            Entities.EventBus.RaiseLocalEvent(Gun, ref ev);
            return ev.Modifier;
        }

        public bool CanShoot()
        {
            var ev = new AttemptShootEvent(Pilot, null);
            Entities.EventBus.RaiseLocalEvent(Gun, ref ev);
            return !ev.Cancelled;
        }
    }

    private static async Task<Hull> Build(TestPair pair, bool shield = false)
    {
        var map = await pair.CreateTestMap();
        var entities = pair.Server.EntMan;
        var hull = new Hull
        {
            Pair = pair,
            Map = map,
            Entities = entities,
            Modules = entities.System<WGShipModuleSystem>(),
            Tuning = entities.System<WGShipTuningSystem>(),
            Shields = entities.System<ShipShieldsSystem>(),
            Grid = map.Grid.Owner,
        };
        await hull.Post(() =>
        {
            var maps = entities.System<SharedMapSystem>();
            for (var x = 0; x < 9; x++)
            {
                for (var y = 0; y < 9; y++)
                {
                    maps.SetTile(map.Grid, new Vector2i(x, y), map.Tile.Tile);
                    if (x is 0 or 8 || y is 0 or 8)
                        hull.Walls.Add(entities.SpawnAttachedTo("WallSolid", hull.At(x, y)));
                }
            }

            hull.Helm = entities.SpawnAttachedTo("ComputerShuttle", hull.At(2, 2));
            entities.GetComponent<ApcPowerReceiverComponent>(hull.Helm).NeedsPower = false;
            hull.Pilot = entities.SpawnAttachedTo(null, hull.At(2, 3));
            entities.AddComponent<PilotComponent>(hull.Pilot);
            hull.Gun = entities.SpawnAttachedTo(Gun, hull.At(4, 6));
            if (!shield)
                return;

            hull.Generator = entities.SpawnAttachedTo("ShieldGeneratorSmall", hull.At(5, 3));
            entities.GetComponent<ApcPowerReceiverComponent>(hull.Generator).NeedsPower = false;
        });
        await hull.Seconds(3f);
        if (shield)
            await hull.Assertion(() => Assert.That(hull.Shields.IsWolfgateShipFieldRaised(hull.Grid), Is.True, "The test shield didn't rise."));
        return hull;
    }

    private static PoolSettings Settings => new() { Connected = false, Dirty = true };

    [Test]
    public async Task FamiliesShareNoShip()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var hull = await Build(pair);
        await hull.Assertion(() =>
        {
            Assert.That(hull.Modules.Fit(hull.Grid, 0, Redline), Is.True);
            Assert.That(hull.Modules.ConflictSlot(hull.Grid, 1, Last), Is.EqualTo(0));
            Assert.That(hull.Modules.Fit(hull.Grid, 1, Last), Is.False, "A ship took two ill-advised modules.");
            Assert.That(hull.Modules.Fit(hull.Grid, 0, Last), Is.True, "An ill-advised module can replace another.");
            Assert.That(hull.Modules.Fit(hull.Grid, 1, Radiator), Is.True);
            Assert.That(hull.Modules.Fit(hull.Grid, 2, Flush), Is.False, "A ship took two soft heat sinks.");
            Assert.That(hull.Modules.Fit(hull.Grid, 2, Exchanger), Is.True, "A soft and a hard heat sink go together.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ArmorAndOverridesTuneTheShip()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var hull = await Build(pair);
        var damage = pair.Server.EntMan.System<DamageableSystem>();
        var blunt = pair.Server.ResolveDependency<IPrototypeManager>().Index<DamageTypePrototype>("Blunt");
        float Hit(EntityUid part)
        {
            var before = hull.Entities.GetComponent<DamageableComponent>(part).TotalDamage.Float();
            damage.TryChangeDamage(part, new DamageSpecifier(blunt, 40), true);
            return hull.Entities.GetComponent<DamageableComponent>(part).TotalDamage.Float() - before;
        }

        var wall = 0f;
        var gun = 0f;
        await hull.Assertion(() =>
        {
            wall = Hit(hull.Walls[0]);
            gun = Hit(hull.Gun);
            Assert.That(wall, Is.GreaterThan(0f));
            Assert.That(gun, Is.GreaterThan(0f));
            Assert.That(hull.Modules.Fit(hull.Grid, 0, Armor), Is.True);
        });
        await hull.Seconds(0.5f);
        await hull.Assertion(() =>
        {
            Assert.That(Hit(hull.Walls[1]), Is.EqualTo(wall * 0.75f).Within(0.05f), "Heavy armor takes a quarter off what a wall takes.");
            Assert.That(Hit(hull.Gun), Is.EqualTo(gun * 0.75f).Within(0.05f), "And off what a gun takes, once.");
            Assert.That(hull.Tuning.Get(hull.Grid).Thrust, Is.EqualTo(0.85f).Within(0.001f));

            hull.Shields.AddWolfgateShipHeat(hull.Grid, 5000f);
            Assert.That(hull.Shields.CanWolfgateVent(hull.Grid), Is.True);
            Assert.That(hull.Modules.Fit(hull.Grid, 1, Overrides), Is.True);
        });
        await hull.Seconds(0.5f);
        await hull.Assertion(() =>
        {
            var tuning = hull.Tuning.Get(hull.Grid);
            Assert.That(tuning.Thrust, Is.EqualTo(0.85f * 1.5f).Within(0.001f), "Two modules' factors multiply.");
            Assert.That(tuning.GunRange, Is.EqualTo(0.5f).Within(0.001f));
            Assert.That(hull.Shields.CanWolfgateVent(hull.Grid), Is.False, "Safety overrides rule out a vent.");
            hull.Modules.Unfit(hull.Grid, 0);
            hull.Modules.Unfit(hull.Grid, 1);
            Assert.That(hull.Tuning.Get(hull.Grid).Thrust, Is.EqualTo(1f), "Taken out, the modules leave nothing behind.");
            Assert.That(hull.Shields.CanWolfgateVent(hull.Grid), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SoftHeatSinks()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var hull = await Build(pair, true);
        var plain = 0f;
        await hull.Post(() =>
        {
            hull.Shields.AddWolfgateShipHeat(hull.Grid, 8000f, hard: true);
            hull.Shields.AddWolfgateShipHeat(hull.Grid, 12000f);
            hull.Entities.GetComponent<WGShipHeatComponent>(hull.Grid).LastHit = pair.Server.ResolveDependency<IGameTiming>().CurTime;
            plain = hull.Heat;
        });
        await hull.Seconds(6f);
        await hull.Post(() =>
        {
            plain -= hull.Heat;
            hull.Modules.Fit(hull.Grid, 0, Radiator);
        });
        var before = 0f;
        await hull.Seconds(0.1f);
        await hull.Post(() => before = hull.Heat);
        await hull.Seconds(6f);
        await hull.Assertion(() =>
        {
            Assert.That(plain, Is.GreaterThan(0f));
            Assert.That((before - hull.Heat) / plain, Is.EqualTo(1.5f).Within(0.1f), "Radiator fins cool soft heat half as fast again.");
            Assert.That(hull.Hard, Is.EqualTo(8000f).Within(1f), "And leave hard heat alone.");
            var finned = new GetThermalSignatureEvent();
            hull.Entities.EventBus.RaiseLocalEvent(hull.Grid, ref finned);
            hull.Modules.Unfit(hull.Grid, 0);
            var bare = new GetThermalSignatureEvent();
            hull.Entities.EventBus.RaiseLocalEvent(hull.Grid, ref bare);
            Assert.That(finned.Signature - bare.Signature, Is.EqualTo(1000000f).Within(1000f), "The fins show on sensors.");

            Assert.That(hull.Modules.Fit(hull.Grid, 0, Flush), Is.True);
            Assert.That(hull.Modules.TryActivate(hull.Grid, 0, hull.Pilot, hull.Helm), Is.True);
            Assert.That(hull.CanShoot(), Is.False, "The guns are silent through a flush.");
        });
        await hull.Seconds(2.5f);
        await hull.Assertion(() =>
        {
            Assert.That(hull.Heat, Is.EqualTo(hull.Hard).Within(1f), "A flush leaves no soft heat.");
            Assert.That(hull.Hard, Is.EqualTo(8000f).Within(1f));
            Assert.That(hull.Shields.IsWolfgateShipFieldRaised(hull.Grid), Is.True, "The field stays up through a flush.");
        });
        await hull.Seconds(2f);
        await hull.Assertion(() => Assert.That(hull.CanShoot(), Is.True, "The guns come back after the flush."));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ExchangerSoftensHardHeat()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var hull = await Build(pair, true);
        var before = 0f;
        await hull.Assertion(() =>
        {
            hull.Shields.AddWolfgateShipHeat(hull.Grid, hull.Capacity * 0.6f, hard: true);
            hull.Entities.GetComponent<WGShipHeatComponent>(hull.Grid).LastHit = pair.Server.ResolveDependency<IGameTiming>().CurTime;
            before = hull.Hard;
            Assert.That(hull.Modules.Fit(hull.Grid, 0, Exchanger), Is.True);
        });
        await hull.Seconds(5f);
        await hull.Assertion(() =>
        {
            Assert.That(before - hull.Hard, Is.EqualTo(hull.Capacity * 0.006f * 5f).Within(hull.Capacity * 0.006f),
                "The exchanger turns hard heat soft under a field that was just hit.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RedlineReactorBlowsUpAFullShip()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var hull = await Build(pair);
        var walls = 0;
        await hull.Assertion(() => Assert.That(hull.Modules.Fit(hull.Grid, 0, Redline), Is.True));
        await hull.Seconds(0.5f);
        await hull.Assertion(() =>
        {
            Assert.That(hull.FireRate(), Is.EqualTo(2f).Within(0.01f));
            Assert.That(hull.GunDamage(), Is.EqualTo(1.5f).Within(0.01f));
            hull.Shields.AddWolfgateShipHeat(hull.Grid, hull.Capacity * 0.97f);
            Assert.That(hull.Shields.IsWolfgateShipHeatHeld(hull.Grid), Is.False, "A redlined ship's guns never hold for heat.");
            Assert.That(hull.Entities.HasComponent<WGShipReactorCriticalComponent>(hull.Grid), Is.False);
            hull.Shields.AddWolfgateShipHeat(hull.Grid, hull.Capacity);
        });
        await hull.Seconds(1f);
        await hull.Assertion(() =>
        {
            Assert.That(hull.Entities.HasComponent<WGShipReactorCriticalComponent>(hull.Grid), Is.True, "A full ship goes critical.");
            Assert.That(hull.Shields.StartWolfgateVent(hull.Grid), Is.True);
            hull.Shields.ClearWolfgateShipHeat(hull.Grid);
            walls = hull.Walls.Count(w => !hull.Entities.Deleted(w));
        });
        await hull.Seconds(3f);
        await hull.Assertion(() => Assert.That(hull.Walls.Count(w => !hull.Entities.Deleted(w)), Is.EqualTo(walls), "It blew before the countdown ended."));
        await hull.Seconds(6f);
        await hull.Assertion(() =>
        {
            Assert.That(hull.Walls.Count(w => !hull.Entities.Deleted(w)), Is.LessThan(walls), "Neither a vent nor a cold hull stops the blast.");
            if (!hull.Entities.Deleted(hull.Grid))
                Assert.That(hull.Modules.FittedSlot(hull.Grid, Redline), Is.Null, "The blast uses the module up.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PartsCutOutAndComeBack()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var hull = await Build(pair);
        var faults = pair.Server.EntMan.System<WGShipPartFaultSystem>();
        EntityUid thruster = default;
        await hull.Post(() =>
        {
            // A thruster only runs with open space at its nozzle.
            hull.Entities.System<SharedMapSystem>().SetTile(hull.Map.Grid, new Vector2i(6, 7), Tile.Empty);
            thruster = hull.Entities.SpawnAttachedTo("Thruster", hull.At(6, 6));
            hull.Entities.GetComponent<ApcPowerReceiverComponent>(thruster).NeedsPower = false;
        });
        await hull.Seconds(1f);
        await hull.Assertion(() =>
        {
            var engine = hull.Entities.GetComponent<ThrusterComponent>(thruster);
            var thrusters = pair.Server.EntMan.System<ThrusterSystem>();
            if (thrusters.CanEnable(thruster, engine))
                thrusters.EnableThruster(thruster, engine);
            Assert.That(engine.IsOn, Is.True, "The test thruster didn't start.");
            Assert.That(hull.CanShoot(), Is.True);
            faults.Fault(thruster, TimeSpan.FromSeconds(1));
            faults.Fault(hull.Gun, TimeSpan.FromSeconds(1));
            Assert.That(engine.IsOn, Is.False);
            Assert.That(thrusters.CanEnable(thruster, engine), Is.False,
                "Power flickering back would have restarted it.");
            Assert.That(hull.CanShoot(), Is.False);
        });
        await hull.Seconds(1.5f);
        await hull.Assertion(() =>
        {
            Assert.That(hull.Entities.GetComponent<ThrusterComponent>(thruster).IsOn, Is.True, "The thruster comes back.");
            Assert.That(hull.CanShoot(), Is.True, "So does the gun.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OverridesHalveShellFlightAndNotMissiles()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var hull = await Build(pair);
        await hull.Assertion(() => Assert.That(hull.Modules.Fit(hull.Grid, 0, Overrides), Is.True));
        await hull.Seconds(0.5f);
        await hull.Assertion(() =>
        {
            float Flight(bool missile)
            {
                var shot = hull.Entities.Spawn(null, hull.Map.MapCoords);
                hull.Entities.AddComponent<TimedDespawnComponent>(shot).Lifetime = 10f;
                if (missile)
                    hull.Entities.AddComponent<WGShipMissileComponent>(shot);
                hull.Entities.EventBus.RaiseLocalEvent(hull.Gun, new AmmoShotEvent { FiredProjectiles = new List<EntityUid> { shot } });
                return hull.Entities.GetComponent<TimedDespawnComponent>(shot).Lifetime;
            }

            Assert.That(Flight(false), Is.EqualTo(5f).Within(0.01f));
            Assert.That(Flight(true), Is.EqualTo(10f).Within(0.01f), "A missile's flight was cut.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RedlineReactorShutsDownNearAStation()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var hull = await Build(pair);
        await hull.Post(() =>
        {
            var maps = hull.Entities.System<SharedMapSystem>();
            var station = maps.CreateGridEntity(hull.Map.MapId);
            maps.SetTile(station, Vector2i.Zero, hull.Map.Tile.Tile);
            hull.Entities.System<SharedTransformSystem>().SetWorldPosition(station.Owner, new Vector2(100f, 0f));
            hull.Entities.AddComponent<ProtectedGridComponent>(station.Owner);
            hull.Modules.Fit(hull.Grid, 0, Redline);
        });
        await hull.Seconds(0.5f);
        await hull.Post(() => hull.Shields.AddWolfgateShipHeat(hull.Grid, hull.Capacity * 2f));
        await hull.Seconds(0.5f);
        await hull.Assertion(() =>
        {
            Assert.That(hull.Entities.HasComponent<WGShipReactorCriticalComponent>(hull.Grid), Is.False, "It went critical beside a station.");
            Assert.That(hull.Entities.HasComponent<WGShipBurnoutComponent>(hull.Grid), Is.True);
            Assert.That(hull.Heat, Is.LessThan(hull.Capacity * 0.1f));
            Assert.That(hull.CanShoot(), Is.False);
            Assert.That(hull.Modules.FittedSlot(hull.Grid, Redline), Is.EqualTo(0), "A shutdown keeps the module.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LastArgumentLeavesTheShipDead()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var hull = await Build(pair, true);
        await hull.Assertion(() =>
        {
            Assert.That(hull.Modules.Fit(hull.Grid, 0, Last), Is.True);
            Assert.That(hull.Modules.TryActivate(hull.Grid, 0, hull.Pilot, hull.Helm), Is.True);
            Assert.That(hull.GunDamage(), Is.EqualTo(3f).Within(0.01f));
        });
        await hull.Seconds(6f);
        await hull.Assertion(() =>
        {
            Assert.That(hull.GunDamage(), Is.EqualTo(1f).Within(0.01f));
            Assert.That(hull.CanShoot(), Is.False);
            Assert.That(hull.Shields.IsWolfgateShipFieldRaised(hull.Grid), Is.False, "The burnout drops the field.");
            Assert.That(hull.Tuning.Get(hull.Grid).Thrust, Is.LessThan(0.1f));
            Assert.That(hull.Lock(Last), Is.EqualTo(WGShipModuleLock.BurntOut));
        });
        await hull.Seconds(27f);
        await hull.Assertion(() =>
        {
            Assert.That(hull.CanShoot(), Is.True, "The ship comes back.");
            Assert.That(hull.Tuning.Get(hull.Grid).Thrust, Is.EqualTo(1f));
            Assert.That(hull.Shields.IsWolfgateShipFieldRaised(hull.Grid), Is.True, "And so does its field.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task UnshieldedReactorHoldsTwiceTheHeat()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var hull = await Build(pair, true);
        var capacity = 0f;
        await hull.Post(() =>
        {
            capacity = hull.Capacity;
            hull.Modules.Fit(hull.Grid, 0, Unshielded);
        });
        await hull.Seconds(2f);
        await hull.Assertion(() =>
        {
            Assert.That(hull.Capacity, Is.EqualTo(capacity * 2f).Within(1f));
            hull.Shields.AddWolfgateShipHeat(hull.Grid, capacity * 1.5f);
            Assert.That(hull.Heat, Is.EqualTo(capacity * 1.5f).Within(1f));
            var source = hull.Entities.GetComponent<WGUnshieldedReactorComponent>(hull.Grid).Source;
            Assert.That(source, Is.Not.Null);
            Assert.That(hull.Entities.GetComponent<TransformComponent>(source!.Value).GridUid, Is.EqualTo(hull.Grid));
        });
        await hull.Seconds(1.5f);
        await hull.Assertion(() =>
        {
            Assert.That(hull.Shields.IsWolfgateShipFieldRaised(hull.Grid), Is.True, "Heat under the doubled capacity overloaded the field.");
            var source = hull.Entities.GetComponent<WGUnshieldedReactorComponent>(hull.Grid).Source!.Value;
            Assert.That(hull.Entities.GetComponent<RadiationSourceComponent>(source).Intensity, Is.GreaterThan(2f), "A hot ship irradiates harder.");
            hull.Modules.Unfit(hull.Grid, 0);
            Assert.That(hull.Capacity, Is.EqualTo(capacity).Within(1f));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BurnTheHullTakesTheHeatInTheWalls()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var hull = await Build(pair, true);
        await hull.Assertion(() => Assert.That(hull.Modules.Fit(hull.Grid, 0, BurnHull), Is.True));
        await hull.Seconds(0.5f);
        await hull.Post(() => hull.Shields.AddWolfgateShipHeat(hull.Grid, hull.Capacity + 3000f, hard: true));
        await hull.Seconds(3f);
        await hull.Assertion(() =>
        {
            Assert.That(hull.Shields.IsWolfgateShipFieldRaised(hull.Grid), Is.True, "The field overloaded.");
            Assert.That(hull.Shields.IsWolfgateOverloaded(hull.Generator), Is.False);
            Assert.That(hull.Walls.Any(w => hull.Entities.Deleted(w) || hull.Entities.GetComponent<DamageableComponent>(w).TotalDamage > 0),
                Is.True, "No wall burned.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BurnDrivePushesAlongTheNose()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var hull = await Build(pair);
        // An unpiloted hull is braked as a drifting wreck (WGGridSettleSystem), so someone has to be at the helm.
        await hull.Post(() => hull.Entities.GetComponent<ShuttleConsoleComponent>(hull.Helm).SubscribedPilots.Add(hull.Pilot));
        await hull.Seconds(1.5f);
        await hull.Assertion(() =>
        {
            Assert.That(hull.Modules.Fit(hull.Grid, 0, BurnDrive), Is.True);
            Assert.That(hull.Lock(BurnDrive), Is.EqualTo(WGShipModuleLock.None));
            Assert.That(hull.Modules.TryActivate(hull.Grid, 0, hull.Pilot, hull.Helm), Is.True);
            Assert.That(hull.Tuning.Get(hull.Grid).Turn, Is.EqualTo(0.2f).Within(0.001f));
        });
        await hull.Seconds(5.5f);
        await hull.Assertion(() =>
        {
            var velocity = hull.Entities.GetComponent<PhysicsComponent>(hull.Grid).LinearVelocity;
            var nose = hull.Entities.System<SharedTransformSystem>().GetWorldRotation(hull.Grid).RotateVec(Vector2.UnitY);
            Assert.That(Vector2.Dot(velocity, nose), Is.GreaterThan(40f), "The drive barely moved the ship.");
            Assert.That(Vector2.Dot(velocity, nose), Is.LessThan(56f));
            Assert.That(hull.Tuning.Get(hull.Grid).Turn, Is.EqualTo(1f));
        });
        await pair.CleanReturnAsync();
    }
}
