#nullable enable
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.RaceOni.Tripod;
using Content.Shared._DV.Weapons.Ranged.Components;
using Content.Shared._WG.MeleeCombat;
using Content.Shared._WG.RaceOni.Tripod;
using Content.Shared._WG.RMCCore.Tackle;
using Content.Shared.ActionBlocker;
using Content.Shared.CombatMode;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.MouseRotator;
using Content.Shared.Movement.Components;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RaceOni;

/// <summary>An Oni with planted feet holds a long gun steadier, can do nothing else, and is knocked out of it by a shove or a heavy blow.</summary>
[TestFixture]
[TestOf(typeof(WGTripodSystem))]
public sealed class TripodTest
{
    private const string Gun = "WeaponLMGMR8B";

    /// <summary>Puts a machine gun in both of someone's hands.</summary>
    private static EntityUid Arm(IEntityManager entMan, EntityUid body)
    {
        var gun = entMan.SpawnAttachedTo(Gun, entMan.GetComponent<TransformComponent>(body).Coordinates);
        Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(body, gun, checkActionBlocker: false, animate: false), Is.True);
        Assert.That(entMan.System<SharedWieldableSystem>().TryWield(gun, entMan.GetComponent<WieldableComponent>(gun), body), Is.True);
        return gun;
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task PlantingSteadiesAndRoots(bool tackle)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        await OniTestFloor.Ground(pair, map);
        var system = server.System<WGTripodSystem>();
        var melee = server.System<WGMeleeCombatSystem>();
        var blocker = server.System<ActionBlockerSystem>();
        var combat = server.System<SharedCombatModeSystem>();

        EntityUid oni = default, shover = default;
        await server.WaitPost(() =>
        {
            oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, 0));
            shover = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, 1));
            if (!tackle)
                return;

            entMan.EnsureComponent<TackleComponent>(shover);
            entMan.EnsureComponent<TackleableComponent>(oni);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(system.TryPlant((oni, entMan.GetComponent<WGTripodComponent>(oni))), Is.False, "planted with no gun");
            Arm(entMan, oni);
            combat.SetInCombatMode(oni, true);
            combat.SetInCombatMode(shover, true);
            Assert.That(entMan.GetComponent<PlayerAccuracyModifierComponent>(oni).SpreadMultiplier, Is.EqualTo(4f));
            Assert.That(system.TryPlant((oni, entMan.GetComponent<WGTripodComponent>(oni))), Is.True);
        });
        await pair.RunSeconds(1f);
        await server.WaitAssertion(() => Assert.That(entMan.HasComponent<WGPlantedComponent>(oni), Is.False, "planted too fast"));
        await pair.RunSeconds(1f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGPlantedComponent>(oni), Is.True, "never planted");
            var combatant = entMan.GetComponent<WGMeleeCombatantComponent>(oni);
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<PlayerAccuracyModifierComponent>(oni).SpreadMultiplier, Is.EqualTo(1.5f));
                Assert.That(blocker.CanMove(oni), Is.False, "walked while planted");
                Assert.That(blocker.CanAttack(oni), Is.True, "can't fire while planted");
                Assert.That(blocker.CanAttack(oni, shover, (oni, entMan.GetComponent<MeleeWeaponComponent>(oni))), Is.False, "swung while planted");
                Assert.That(melee.TryRaiseGuard((oni, combatant)), Is.False, "guarded while planted");
            });

            // A real shove, whether or not it knocks anything loose.
            var fists = entMan.GetComponent<MeleeWeaponComponent>(shover);
            server.System<SharedMeleeWeaponSystem>().AttemptDisarmAttack(shover, shover, fists, oni);
            Assert.Multiple(() =>
            {
                Assert.That(entMan.HasComponent<WGPlantedComponent>(oni), Is.False, "a shove didn't break it");
                Assert.That(entMan.GetComponent<PlayerAccuracyModifierComponent>(oni).SpreadMultiplier, Is.EqualTo(4f), "kept the steady aim");
                Assert.That(blocker.CanMove(oni), Is.True, "stayed rooted");
                Assert.That(system.Plant((oni, entMan.GetComponent<WGTripodComponent>(oni))), Is.False, "planted again at once");
                Assert.That(entMan.GetComponent<WGTripodComponent>(oni).Ready - server.Timing.CurTime, Is.EqualTo(TimeSpan.FromSeconds(10)));
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TurnsSlowlyAndFiresAhead()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        await OniTestFloor.Ground(pair, map);
        var transform = server.System<SharedTransformSystem>();

        EntityUid oni = default, gun = default;
        Angle start = default;
        bool Fires(int x)
        {
            var comp = entMan.GetComponent<GunComponent>(gun);
            comp.ShootCoordinates = OniTestFloor.At(map, x);
            var ev = new ShotAttemptedEvent { User = oni, Used = (gun, comp) };
            entMan.EventBus.RaiseLocalEvent(oni, ref ev);
            return !ev.Cancelled;
        }

        await server.WaitPost(() => oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, 0)));
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            gun = Arm(entMan, oni);
            server.System<SharedCombatModeSystem>().SetInCombatMode(oni, true);
            OniTestFloor.Face(entMan, oni, true);
            Assert.That(server.System<WGTripodSystem>().Plant((oni, entMan.GetComponent<WGTripodComponent>(oni))), Is.True);
            Assert.That(Fires(2), Is.True, "can't fire ahead");
            Assert.That(Fires(-2), Is.False, "fired behind its back");

            start = transform.GetWorldRotation(oni);
            entMan.GetComponent<MouseRotatorComponent>(oni).GoalRotation = start + Angle.FromDegrees(170);
        });
        await pair.RunSeconds(1f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGPlantedComponent>(oni), Is.True, "lost their footing");
            var turned = Math.Abs(Angle.ShortestDistance(start, transform.GetWorldRotation(oni)).Degrees);
            Assert.That(turned, Is.EqualTo(90).Within(10));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OnlyAHeavyBlowBreaksIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        await OniTestFloor.Ground(pair, map);
        var system = server.System<WGTripodSystem>();
        var melee = server.System<WGMeleeCombatSystem>();

        EntityUid oni = default, human = default;
        await server.WaitPost(() =>
        {
            oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, 0));
            human = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, 1));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Arm(entMan, oni);
            Assert.That(system.Plant((oni, entMan.GetComponent<WGTripodComponent>(oni))), Is.True);
            var fists = entMan.GetComponent<MeleeWeaponComponent>(human);
            Assert.That(melee.TryDefend(human, oni, human, fists, false), Is.False);
            Assert.That(entMan.HasComponent<WGPlantedComponent>(oni), Is.True, "a light blow broke it");
            Assert.That(melee.TryDefend(human, oni, human, fists, true), Is.False);
            Assert.That(entMan.HasComponent<WGPlantedComponent>(oni), Is.False, "a heavy blow didn't break it");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AFriendRestsTheirGun()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        await OniTestFloor.Ground(pair, map);
        var system = server.System<WGTripodSystem>();
        var blocker = server.System<ActionBlockerSystem>();

        EntityUid oni = default, friend = default, gun = default;
        await server.WaitPost(() =>
        {
            oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, 0));
            friend = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, 1));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Arm(entMan, oni);
            gun = Arm(entMan, friend);
            var tripod = (oni, entMan.GetComponent<WGTripodComponent>(oni));
            var kick = entMan.GetComponent<GunComponent>(gun).AngleIncreaseModified.Degrees;
            Assert.That(system.TryOffer(tripod, friend), Is.False, "offered a shoulder while up and about");
            Assert.That(system.Plant(tripod), Is.True);
            Assert.That(system.TryOffer(tripod, friend), Is.True);
            Assert.That(entMan.HasComponent<WGRestedGunComponent>(friend), Is.False, "rested it without a yes");
            Assert.That(server.System<WGPlayerAskSystem>().TryAccept(friend, "WGTripodOffer"), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(entMan.HasComponent<WGRestedGunComponent>(friend), Is.True);
                Assert.That(blocker.CanMove(friend), Is.False, "the friend walked");
                Assert.That(entMan.GetComponent<GunComponent>(gun).AngleIncreaseModified.Degrees, Is.EqualTo(kick * 0.5).Within(0.01));
            });

            system.Unplant(oni);
            Assert.Multiple(() =>
            {
                Assert.That(entMan.HasComponent<WGRestedGunComponent>(friend), Is.False, "the friend was left rooted");
                Assert.That(blocker.CanMove(friend), Is.True);
                Assert.That(entMan.GetComponent<GunComponent>(gun).AngleIncreaseModified.Degrees, Is.EqualTo(kick).Within(0.01));
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AMachineGunSlowsAnOniHalfAsMuch()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);

        EntityUid oni = default, human = default;
        var free = (Oni: 0f, Human: 0f);
        float Speed(EntityUid uid) => entMan.GetComponent<MovementSpeedModifierComponent>(uid).CurrentSprintSpeed;
        await server.WaitPost(() =>
        {
            oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, 0));
            human = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, 1));
        });
        await pair.RunTicksSync(5);
        await server.WaitPost(() =>
        {
            free = (Speed(oni), Speed(human));
            Arm(entMan, oni);
            Arm(entMan, human);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var lost = 1f - Speed(human) / free.Human;
            Assert.That(lost, Is.GreaterThan(0.05f), "the gun slows nobody");
            Assert.That(1f - Speed(oni) / free.Oni, Is.EqualTo(lost / 2f).Within(0.02f));
        });

        await pair.CleanReturnAsync();
    }
}
