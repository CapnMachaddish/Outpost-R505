#nullable enable
using System.Linq;
using Content.Server._WG.Remade.Abilities;
using Content.Server._WG.Remade.Holds;
using Content.Server._WG.Remade.Limbs;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Shared._WG.Wolfmed.Compat;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Body.Part;
using Content.Shared.FixedPoint;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.CCVar;
using Content.Shared.Damage;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Stunnable;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Remade;

/// <summary>
/// What the Remade do to someone they have hold of: a pin roots them without flooring them and comes off by moving, a
/// stagger slows without compounding, riders are thrown off, and a swarm round someone pinned takes two of their limbs
/// and no more.
/// </summary>
[TestFixture]
public sealed class HoldsTest
{
    private const string Slasher = "WGRemadeSlasher";

    /// <summary>Spawns a mob that only does what the test makes it do: its own thinking is off, whatever the server's NPCs are set to.</summary>
    private static EntityUid Inert(IEntityManager entMan, string proto, EntityCoordinates at)
    {
        var uid = entMan.SpawnAttachedTo(proto, at);
        if (entMan.TryGetComponent<HTNComponent>(uid, out var htn))
        {
            htn.Enabled = false;
            entMan.System<NPCSystem>().SleepNPC(uid, htn);
        }

        return uid;
    }

    [Test]
    public async Task APinnedVictimIsRootedOnItsFeetAndTearsFreeByMoving()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var holds = entMan.System<WGRemadeHoldSystem>();
        var timing = server.ResolveDependency<IGameTiming>();
        EntityUid victim = default;
        EntityUid slasher = default;
        EntityUid second = default;
        var baseSpeed = 0f;

        await server.WaitPost(() =>
        {
            LimbsTest.LayDeck(pair, map);
            victim = Inert(entMan, "MobCarp", LimbsTest.At(map, 0, 0));
            slasher = Inert(entMan, Slasher, LimbsTest.At(map, 1, 0));
            second = Inert(entMan, Slasher, LimbsTest.At(map, -1, 0));
            baseSpeed = entMan.GetComponent<MovementSpeedModifierComponent>(victim).CurrentSprintSpeed;

            Assert.That(holds.CanPin(victim), Is.True);
            Assert.That(holds.CanPin(second), Is.False, "one of the Remade can be pinned.");
            Assert.That(holds.TryPin(slasher, victim, 4, 1.5f, 5f), Is.True);
            Assert.That(holds.TryPin(second, victim, 4, 1.5f, 5f), Is.False, "two Remade pinned the same victim.");
            Assert.That(holds.HeldByAnother(victim, second), Is.True, "the one beside a pinned victim has no opening.");
            Assert.That(holds.HeldByAnother(victim, slasher), Is.False, "the one holding counts as its own opening.");
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var speed = entMan.GetComponent<MovementSpeedModifierComponent>(victim);
            Assert.That(speed.CurrentSprintSpeed, Is.EqualTo(0f).Within(0.001f), "a pinned victim can still walk.");
            Assert.That(entMan.HasComponent<KnockedDownComponent>(victim), Is.False, "the pin put its victim on the floor.");
            Assert.That(holds.IsPinnedBy(victim, slasher), Is.True);
            Assert.That(entMan.HasComponent<WGRemadeHoldingComponent>(slasher), Is.True);
        });

        // Four fresh presses of a movement key, spaced as a player's would be.
        for (var i = 0; i < 4; i++)
        {
            await server.WaitPost(() =>
            {
                var mover = entMan.GetComponent<InputMoverComponent>(victim);
                mover.HeldMoveButtons = MoveButtons.Up;
                var press = new MoveInputEvent((victim, mover), MoveButtons.None);
                entMan.EventBus.RaiseLocalEvent(victim, ref press);
                mover.HeldMoveButtons = MoveButtons.None;
            });
            await pair.RunTicksSync(15);
        }

        await server.WaitAssertion(() =>
        {
            var speed = entMan.GetComponent<MovementSpeedModifierComponent>(victim);
            Assert.That(holds.IsPinned(victim), Is.False, "four wrenches didn't free it.");
            Assert.That(speed.CurrentSprintSpeed, Is.EqualTo(baseSpeed).Within(0.01f), "its speed didn't come back.");
            Assert.That(holds.IsReeling(slasher), Is.True, "thrown off, the Remade didn't reel.");
            Assert.That(entMan.GetComponent<WGRemadeHoldingComponent>(slasher).LastBreak, Is.EqualTo(WGHoldBreak.Struggled));
            Assert.That(holds.CanPin(victim), Is.False, "it could be pinned again at once.");
            Assert.That(holds.TryPin(second, victim, 4, 1.5f, 5f), Is.False, "another Remade pinned it straight after it got free.");
        });

        await pair.RunSeconds(6);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGRemadeHoldingComponent>(slasher), Is.False, "the Remade is still reeling.");
            Assert.That(entMan.HasComponent<WGRemadeHeldComponent>(victim), Is.False, "the victim is still marked once it is all over.");
            Assert.That(holds.CanPin(victim), Is.True, "the mercy never ran out.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AStaggerSlowsWithoutFlooringAndNeverCompounds()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var holds = entMan.System<WGRemadeHoldSystem>();
        EntityUid victim = default;
        var baseSpeed = 0f;

        await server.WaitPost(() =>
        {
            LimbsTest.LayDeck(pair, map);
            victim = Inert(entMan, "MobCarp", LimbsTest.At(map, 0, 0));
            baseSpeed = entMan.GetComponent<MovementSpeedModifierComponent>(victim).CurrentSprintSpeed;
            holds.Stagger(victim, 1.5f, 0.5f);
            holds.Stagger(victim, 1.5f, 0.5f);
            holds.Stagger(victim, 1.5f, 0.6f);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var speed = entMan.GetComponent<MovementSpeedModifierComponent>(victim);
            Assert.That(speed.CurrentSprintSpeed, Is.EqualTo(baseSpeed * 0.5f).Within(0.01f), "three staggers stacked, or the weakest won.");
            Assert.That(entMan.HasComponent<KnockedDownComponent>(victim), Is.False, "a stagger floored it.");
        });

        await pair.RunSeconds(2.5f);
        await server.WaitAssertion(() =>
        {
            var speed = entMan.GetComponent<MovementSpeedModifierComponent>(victim);
            Assert.That(speed.CurrentSprintSpeed, Is.EqualTo(baseSpeed).Within(0.01f), "the stagger never wore off.");
            Assert.That(entMan.HasComponent<WGRemadeHeldComponent>(victim), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RidersSlowTheirVictimAndAreThrownOffByThrashing()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var holds = entMan.System<WGRemadeHoldSystem>();
        EntityUid victim = default;
        EntityUid first = default;
        EntityUid second = default;
        var baseSpeed = 0f;

        await server.WaitPost(() =>
        {
            LimbsTest.LayDeck(pair, map);
            victim = Inert(entMan, "MobCarp", LimbsTest.At(map, 0, 0));
            first = Inert(entMan, "WGRemadeHopper", LimbsTest.At(map, 0, 0));
            second = Inert(entMan, "WGRemadeHopper", LimbsTest.At(map, 0, 0));
            baseSpeed = entMan.GetComponent<MovementSpeedModifierComponent>(victim).CurrentSprintSpeed;
            Assert.That(holds.AddRider(first, victim, 0.75f), Is.True);
            Assert.That(holds.AddRider(second, victim, 0.75f), Is.True);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var speed = entMan.GetComponent<MovementSpeedModifierComponent>(victim);
            Assert.That(speed.CurrentSprintSpeed, Is.EqualTo(baseSpeed * 0.75f * 0.75f).Within(0.01f));
            Assert.That(holds.IsRiding(first, victim) && holds.IsRiding(second, victim), Is.True);
        });

        for (var i = 0; i < 4; i++)
        {
            await server.WaitPost(() => Assert.That(holds.Tug((victim, entMan.GetComponent<WGRemadeHeldComponent>(victim))), Is.True, "a wrench didn't count."));
            await pair.RunTicksSync(15);
        }

        await server.WaitAssertion(() =>
        {
            var speed = entMan.GetComponent<MovementSpeedModifierComponent>(victim);
            Assert.That(holds.IsRiding(first, victim) || holds.IsRiding(second, victim), Is.False, "thrashing didn't throw them off.");
            Assert.That(speed.CurrentSprintSpeed, Is.EqualTo(baseSpeed).Within(0.01f));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ASwarmRoundSomeonePinnedTearsTwoLimbsOffAndNoMore()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var holds = entMan.System<WGRemadeHoldSystem>();
        var bodies = entMan.System<SharedBodySystem>();
        EntityUid alone = default;
        EntityUid swarmed = default;
        EntityUid holder = default;
        EntityUid loner = default;
        var limbsBefore = 0;

        await server.WaitPost(() =>
        {
            LimbsTest.LayDeck(pair, map);
            // One pinned by a lone slasher, and one with three of them on it.
            alone = Inert(entMan, "MobHuman", LimbsTest.At(map, -10, 0));
            loner = Inert(entMan, Slasher, LimbsTest.At(map, -9, 0));
            swarmed = Inert(entMan, "MobHuman", LimbsTest.At(map, 10, 0));
            holder = Inert(entMan, Slasher, LimbsTest.At(map, 11, 0));
            Inert(entMan, Slasher, LimbsTest.At(map, 9, 0));
            Inert(entMan, Slasher, LimbsTest.At(map, 10, 1));
            limbsBefore = bodies.WgLimbs((swarmed, entMan.GetComponent<BodyComponent>(swarmed))).Count;
            Assert.That(limbsBefore, Is.GreaterThanOrEqualTo(4), "a human should have arms and legs.");

            Assert.That(holds.TryPin(loner, alone, 50, 1.5f, 5f), Is.True);
            Assert.That(holds.TryPin(holder, swarmed, 50, 1.5f, 5f), Is.True);
        });

        // Not at once: the pin has to have held a while first.
        await pair.RunSeconds(1.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGRemadeHeldComponent>(swarmed).Tears, Is.EqualTo(0), "the swarm tore a limb off the moment the pin landed.");
        });

        await pair.RunSeconds(4f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGRemadeHeldComponent>(swarmed).Tears, Is.GreaterThanOrEqualTo(1), "three Remade round a pinned victim took nothing.");
            Assert.That(bodies.WgLimbs((swarmed, entMan.GetComponent<BodyComponent>(swarmed))).Count, Is.LessThan(limbsBefore), "no limb came off.");

            var lone = entMan.GetComponent<WGRemadeHeldComponent>(alone);
            Assert.That(lone.Tears, Is.EqualTo(0), "one Remade alone tore a limb off.");
            Assert.That(bodies.WgLimbs((alone, entMan.GetComponent<BodyComponent>(alone))).Count, Is.EqualTo(limbsBefore));
        });

        // They keep at it, and the limbs stop coming off at two: an arm and a leg are always left.
        await pair.RunSeconds(9f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGRemadeHeldComponent>(swarmed).Tears, Is.GreaterThanOrEqualTo(3), "the swarm stopped tearing.");
            var left = bodies.WgLimbs((swarmed, entMan.GetComponent<BodyComponent>(swarmed)));
            Assert.That(left.Count, Is.EqualTo(limbsBefore - 2), "the swarm took more or fewer than two limbs.");
            Assert.That(left.Any(part => part.Component.PartType == BodyPartType.Arm), Is.True, "it was left with no arm.");
            Assert.That(left.Any(part => part.Component.PartType == BodyPartType.Leg), Is.True, "it was left with no leg.");
            Assert.That(holds.MayTakeLimb(swarmed), Is.False);
            Assert.That(holds.TakeLimb(swarmed), Is.Null, "a limb came off past the limit.");

            // A Remade's blow that would sever a third is refused; a blast, or a blow on someone who has lost nothing, isn't.
            var limb = left[0].Id;
            holds.Struck(swarmed, holder);
            var blow = new WolfmedSeverAttemptEvent(limb, FixedPoint2.New(60));
            entMan.EventBus.RaiseLocalEvent(swarmed, ref blow);
            Assert.That(blow.Cancelled, Is.True, "a Remade's blow could still sever a third limb.");

            var blast = new WolfmedSeverAttemptEvent(limb, FixedPoint2.New(60)) { IsExplosion = true };
            entMan.EventBus.RaiseLocalEvent(swarmed, ref blast);
            Assert.That(blast.Cancelled, Is.False, "the limit stopped a blast.");

            // Someone else's hit isn't the Remade's: the limit doesn't stop it.
            var damage = new DamageSpecifier { DamageDict = { ["Blunt"] = FixedPoint2.New(1) } };
            entMan.System<DamageableSystem>().TryChangeDamage(swarmed, damage, origin: alone);
            var shot = new WolfmedSeverAttemptEvent(limb, FixedPoint2.New(60));
            entMan.EventBus.RaiseLocalEvent(swarmed, ref shot);
            Assert.That(shot.Cancelled, Is.False, "the Remade's limit stopped someone else's hit.");

            holds.Struck(alone, loner);
            var first = new WolfmedSeverAttemptEvent(bodies.WgLimbs((alone, entMan.GetComponent<BodyComponent>(alone)))[0].Id, FixedPoint2.New(60));
            entMan.EventBus.RaiseLocalEvent(alone, ref first);
            Assert.That(first.Cancelled, Is.False, "someone who has lost nothing can't lose a limb to a blow.");

            // Down to one arm and one leg some other way, they keep both.
            var wolfmedBody = entMan.System<WolfmedBodySystem>();
            var parts = bodies.WgLimbs((alone, entMan.GetComponent<BodyComponent>(alone)));
            Assert.That(wolfmedBody.TryDetachPart(parts.First(part => part.Component.PartType == BodyPartType.Arm).Id), Is.True);
            Assert.That(wolfmedBody.TryDetachPart(parts.First(part => part.Component.PartType == BodyPartType.Leg).Id), Is.True);
            Assert.That(holds.MayTakeLimb(alone), Is.True);
            Assert.That(holds.TakeLimb(alone), Is.Null, "the swarm took someone's last arm or leg.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ASlasherImpalesWhoeverItReachesBitesAndLetsGoWhenItLosesTheBlade()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var holds = entMan.System<WGRemadeHoldSystem>();
        var limbs = entMan.System<WGRemadeLimbsSystem>();
        EntityUid crewman = default;
        EntityUid slasher = default;

        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(CCVars.NPCEnabled, true);
            LimbsTest.LayDeck(pair, map);
            crewman = LimbsTest.SpawnCrewman(pair, LimbsTest.At(map, 0, 0));
            // Close enough that it is cornered and fights at once.
            slasher = entMan.SpawnAttachedTo(Slasher, LimbsTest.At(map, 2, 0));
        });

        var system = entMan.System<WGAbilitySystem>();
        var impale = system.Find<WGImpaleAbility>(slasher)!;
        var damageable = entMan.System<DamageableSystem>();
        var stabbed = false;

        // The test's crewman is a carp that dies at 40: it is mended each time it is looked at, so it lives to be bitten.
        void Mend()
        {
            stabbed |= LimbsTest.Total(pair, crewman) > 0f;
            damageable.SetAllDamage(crewman, entMan.GetComponent<DamageableComponent>(crewman), 0);
        }

        await LimbsTest.RunUntil(pair, () =>
        {
            Mend();
            return impale.Victim == crewman;
        }, 20);

        var damageAtPin = 0f;
        await server.WaitAssertion(() =>
        {
            Assert.That(impale.Pins, Is.EqualTo(1), "it never impaled the crewman beside it.");
            Assert.That(holds.IsPinnedBy(crewman, slasher), Is.True);
            Assert.That(entMan.HasComponent<KnockedDownComponent>(crewman), Is.False, "the impale floored its victim.");
            Assert.That(stabbed, Is.True, "the stab did nothing.");
            Mend();
        });

        var bitten = false;
        await LimbsTest.RunUntil(pair, () =>
        {
            bitten |= LimbsTest.Total(pair, crewman) > damageAtPin;
            Mend();
            return impale.Bites >= 2;
        }, 8);
        await server.WaitAssertion(() =>
        {
            var why = entMan.TryGetComponent<WGRemadeHoldingComponent>(slasher, out var grip) ? grip.LastBreak.ToString() : "no grip";
            Assert.That(impale.Bites, Is.GreaterThanOrEqualTo(2),
                $"it held on and never bit twice: pinned {holds.IsPinnedBy(crewman, slasher)}, last break {why}, apart {system.Distance(slasher, crewman):0.0}, crewman hurt {LimbsTest.Total(pair, crewman):0}.");
            Assert.That(bitten, Is.True, "its bites did nothing.");
            Assert.That(impale.Punctures, Is.GreaterThanOrEqualTo(1), "with a blade free, it never stabbed while it bit.");
            Assert.That(holds.IsPinnedBy(crewman, slasher), Is.True, "it let go before its time.");

            // Cut off a blade it holds with.
            Assert.That(limbs.TrySever(slasher, "l_arm"), Is.True);
        });

        await pair.RunTicksSync(10);
        await server.WaitAssertion(() =>
        {
            Assert.That(holds.IsPinned(crewman), Is.False, "it held on with the blade cut off.");
            Assert.That(entMan.GetComponent<WGRemadeHoldingComponent>(slasher).LastBreak, Is.EqualTo(WGHoldBreak.Severed));
            Assert.That(holds.IsReeling(slasher), Is.True);
            Assert.That(entMan.GetComponent<MovementSpeedModifierComponent>(slasher).CurrentSprintSpeed, Is.EqualTo(0f).Within(0.001f), "it isn't reeling in place.");
            server.PlayerMan.SetAttachedEntity(pair.Player!, null);
            server.CfgMan.SetCVar(CCVars.NPCEnabled, false);
        });
        await pair.CleanReturnAsync();
    }
}
