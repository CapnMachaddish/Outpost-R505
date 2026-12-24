#nullable enable
using Content.Server._WG.RaceOni.OpenHands;
using Content.Shared._WG.MeleeCombat;
using Content.Shared._WG.Modsuits.Modules;
using Content.Shared._NF.Cloning;
using Content.Shared._WG.RaceOni.Kata;
using Content.Shared._WG.RaceOni.OpenHands;
using Content.Shared.Actions.Events;
using Content.Shared.Bed.Sleep;
using Content.Shared.CombatMode.Pacification;
using Content.Shared.Cuffs;
using Content.Shared.Damage;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Standing;
using Content.Shared.Traits;
using Content.Shared.Weapons.Melee;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Serialization.Manager;

namespace Content.IntegrationTests.Tests._WG.RaceOni;

/// <summary>What the heavy attack key and the attack mode key do with two empty Oni hands, pressed by a player.</summary>
[TestFixture]
[TestOf(typeof(WGHandSchoolsSystem))]
public sealed class HandSchoolsTest : OniClientTest
{
    private WGMeleeCombatSystem Combat => SEntMan.System<WGMeleeCombatSystem>();
    private WGMeleeCombatantComponent Fighter(EntityUid uid) => SEntMan.GetComponent<WGMeleeCombatantComponent>(uid);

    /// <summary>Goes round to a school with the attack mode key, and waits until the stance is settled.</summary>
    private async Task Stand(string school)
    {
        for (var i = 0; i < 4; i++)
        {
            var there = false;
            await Server.WaitPost(() => there = Combat.CurrentMode(SPlayer, SPlayer).ID == school);
            if (there)
                break;

            await Tap(WGMeleeKeys.WGMeleeCycleMode);
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(Combat.CurrentMode(SPlayer, SPlayer).ID, Is.EqualTo(school));
            Assert.That(Combat.Stance(SPlayer), Is.Null, "the stance changed at once");
        });
        await RunSeconds(1.1f);
        await Server.WaitAssertion(() => Assert.That(Combat.Stance(SPlayer)?.ID, Is.EqualTo(school)));
    }

    [Test]
    public async Task PlainHandsShoveAndMountainPushes()
    {
        await Tap(EngineKeyFunctions.UseSecondary);
        Assert.That(Fighter(SPlayer).WindupWeapon, Is.Null, "plain hands wound something up");
        await RunSeconds(1.5f);
        var target = await Person(1f);

        // The test client has no mouse to turn them.
        await Server.WaitPost(() => OniTestFloor.Face(SEntMan, SPlayer, true));
        await Stand("WGMeleeModeMountain");
        await Tap(EngineKeyFunctions.UseSecondary);
        Assert.That(Fighter(SPlayer).WindupWeapon, Is.EqualTo(SPlayer), "the key shoved");
        await RunSeconds(2f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(X(target), Is.InRange(2.3f, 3.2f), "they weren't walked back two tiles");
            Assert.That(SEntMan.System<StandingStateSystem>().IsDown(target), Is.False, "they fell over");
            var damage = SEntMan.GetComponent<DamageableComponent>(target).TotalDamage;
            Assert.That(damage.Float(), Is.Zero, "a push hurt");

            // Rooted: the shove itself is refused, before any dice. In plain hands it isn't.
            bool Refused()
            {
                var shove = new DisarmAttemptEvent(SPlayer, target);
                SEntMan.EventBus.RaiseLocalEvent(SPlayer, shove);
                return shove.Cancelled;
            }

            Assert.That(Refused(), Is.True, "Mountain was shoved");
            Assert.That(Combat.SetFistMode(SPlayer, "WGMeleeModePlainHands"), Is.True);
            Assert.That(Refused(), Is.False);
        });
    }

    [Test]
    public async Task ABystanderIsOnlyMovedAside()
    {
        var target = await Person(1f, fighting: false);
        await Server.WaitPost(() => OniTestFloor.Face(SEntMan, SPlayer, true));
        await Stand("WGMeleeModeMountain");
        await Tap(EngineKeyFunctions.UseSecondary);
        await RunSeconds(2f);
        Assert.That(X(target), Is.InRange(1.5f, 2.2f));
    }

    [Test]
    public async Task RiverCatchesAndThrows()
    {
        var target = await Person(1f);
        await Stand("WGMeleeModeRiver");
        await Tap(EngineKeyFunctions.UseSecondary);
        Assert.That(Fighter(SPlayer).WindupWeapon, Is.Null, "wound up to throw nobody");

        await Server.WaitPost(() =>
        {
            OniTestFloor.Face(SEntMan, SPlayer, true);
            Assert.That(Combat.TryRaiseGuard((SPlayer, Fighter(SPlayer))), Is.True);
            Assert.That(Combat.TryDefend(target, SPlayer, target, SEntMan.GetComponent<MeleeWeaponComponent>(target), false), Is.True);
        });
        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Combat.Held(SPlayer), Is.EqualTo(target), "the arm got away");
            Assert.That(X(target), Is.LessThan(-0.5f), "they weren't turned past");
            var rules = SEntMan.System<WGMoveRulesSystem>();
            Assert.That(rules.CanMove(SPlayer, target), Is.False, "the catch doesn't count as a move");
            Assert.That(rules.CanMove(SPlayer, target, thrown: true), Is.True, "the throw can't follow it");
            Combat.LowerGuard(SPlayer);
        });

        // The mouse is east of the Oni, so that is where they go.
        await RunTicks(10);
        await Tap(EngineKeyFunctions.UseSecondary);
        Assert.That(Fighter(SPlayer).WindupWeapon, Is.EqualTo(SPlayer), "the key shoved");
        await RunSeconds(1.2f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(X(target), Is.InRange(1f, 2.6f), "they weren't thrown the way the Oni faces");
            Assert.That(SEntMan.System<StandingStateSystem>().IsDown(target), Is.True);
        });
    }

    [Test]
    public async Task APeacefulOrGuardingBodyIsNotThrown()
    {
        var target = await Person(1f, fighting: false);
        await Server.WaitAssertion(() =>
        {
            var moves = SEntMan.System<WGSchoolMovesSystem>();
            Assert.That(SEntMan.System<PullingSystem>().TryStartPull(SPlayer, target), Is.True);
            Assert.That(moves.TryThrow(SPlayer, target, 3f), Is.False, "threw a bystander");

            SEntMan.System<Content.Shared.CombatMode.SharedCombatModeSystem>().SetInCombatMode(target, true);
            Fighter(target).EvadeUntil = STiming.CurTime + TimeSpan.FromSeconds(1);
            Assert.That(moves.TryThrow(SPlayer, target, 3f), Is.False, "threw someone mid-dodge");
            Fighter(target).EvadeUntil = TimeSpan.Zero;
            Assert.That(Combat.TryRaiseGuard((target, Fighter(target)), false), Is.True);
            Assert.That(moves.TryThrow(SPlayer, target, 3f), Is.False, "threw someone behind a guard");
            Combat.LowerGuard(target);
            Assert.That(moves.TryThrow(SPlayer, target, 3f), Is.True);
        });
    }

    [Test]
    public async Task PrisonersPatientsAndTheHeldAreLeftAlone()
    {
        var target = await Person(1f);
        var other = await Person(2f);
        await Server.WaitAssertion(() =>
        {
            var rules = SEntMan.System<WGMoveRulesSystem>();
            Assert.That(rules.CanMove(SPlayer, target), Is.True);

            // Someone else's grip.
            Assert.That(SEntMan.System<PullingSystem>().TryStartPull(other, target), Is.True);
            Assert.That(rules.CanMove(SPlayer, target), Is.False, "took them off someone");
            SEntMan.System<PullingSystem>().TryStopPull(target, SEntMan.GetComponent<PullableComponent>(target));
            Assert.That(rules.CanMove(SPlayer, target), Is.True);

            SEntMan.EnsureComponent<SleepingComponent>(target);
            Assert.That(rules.CanMove(SPlayer, target), Is.False, "moved a sleeper");
            SEntMan.RemoveComponent<SleepingComponent>(target);

            var cuffs = SEntMan.SpawnAttachedTo("Handcuffs", Beside(1f));
            Assert.That(SEntMan.System<SharedCuffableSystem>().TryAddNewCuffs(target, other, cuffs), Is.True);
            Assert.That(rules.CanMove(SPlayer, target), Is.False, "freed a prisoner");
            Assert.That(rules.MayLayHandsOn(SPlayer, target), Is.True, "an ordinary shove works on them");

            SEntMan.EnsureComponent<PacifiedComponent>(SPlayer);
            Assert.That(rules.CanMove(SPlayer, other), Is.False, "pacified and still at it");
            Assert.That(rules.MayLayHandsOn(SPlayer, target), Is.False);
            SEntMan.RemoveComponent<PacifiedComponent>(SPlayer);

            SEntMan.EnsureComponent<ModShoveBlockerActiveComponent>(other);
            Assert.That(rules.CanMove(SPlayer, other), Is.False, "moved someone who can't be shoved");
            SEntMan.RemoveComponent<ModShoveBlockerActiveComponent>(other);
            Assert.That(rules.CanMove(SPlayer, other), Is.True);

            SEntMan.System<MobStateSystem>().ChangeMobState(other, MobState.Critical);
            Assert.That(rules.CanMove(SPlayer, other), Is.False, "moved a patient");
        });
    }

    [Test]
    public async Task ACloneKeepsWhatItWasTaught()
    {
        var clone = await Person(3f, id: "MobOni");
        await Server.WaitAssertion(() =>
        {
            SEntMan.System<WGHandSchoolsSystem>().Learn(SPlayer, "WGMeleeModeBell");
            SEntMan.System<WGKataSystem>().Learn(SPlayer, WGKataKind.HangUp);

            // What the cloner does with each component that goes along.
            var copy = Server.ResolveDependency<ISerializationManager>();
            SEntMan.AddComponent(clone, copy.CreateCopy(SEntMan.GetComponent<WGHandSchoolsComponent>(SPlayer), notNullableOverride: true), overwrite: true);
            SEntMan.AddComponent(clone, copy.CreateCopy(SEntMan.GetComponent<WGKataComponent>(SPlayer), notNullableOverride: true), overwrite: true);
            Assert.That(SEntMan.GetComponent<WGHandSchoolsComponent>(SPlayer), Is.InstanceOf<ITransferredByCloning>());
            Assert.That(SEntMan.GetComponent<WGKataComponent>(SPlayer), Is.InstanceOf<ITransferredByCloning>());
            Assert.That(SEntMan.GetComponent<WGHandSchoolsComponent>(clone).Modes, Is.EqualTo(SEntMan.GetComponent<WGHandSchoolsComponent>(SPlayer).Modes));
            Assert.That(SEntMan.GetComponent<WGKataComponent>(clone).Known, Is.EqualTo(SEntMan.GetComponent<WGKataComponent>(SPlayer).Known));
            Assert.That(SEntMan.GetComponent<WGKataComponent>(clone).Known, Does.Contain(WGKataKind.HangUp));
        });
    }

    [Test]
    public async Task TwoPicksReplaceTheUsualSchools()
    {
        await Server.WaitAssertion(() =>
        {
            var schools = SEntMan.GetComponent<WGHandSchoolsComponent>(SPlayer);
            Assert.That(schools.Modes, Has.Count.EqualTo(3));
            var system = SEntMan.System<WGHandSchoolsSystem>();
            system.Learn(SPlayer, "WGMeleeModeBell");
            Assert.That(schools.Modes, Has.Count.EqualTo(3), "a pick came on top");
            system.Learn(SPlayer, "WGMeleeModeRiver");
            system.Learn(SPlayer, "WGMeleeModeMountain");
            Assert.That(schools.Modes.ConvertAll(mode => mode.Id),
                Is.EqualTo(new[] { "WGMeleeModePlainHands", "WGMeleeModeBell", "WGMeleeModeRiver" }), "learned a third");

            foreach (var id in new[] { "WGSchoolMountain", "WGSchoolRiver", "WGSchoolBell" })
            {
                var trait = ProtoMan.Index<TraitPrototype>(id);
                Assert.That(trait.Effects, Has.Count.EqualTo(1));
                Assert.That(ProtoMan.HasIndex<WGMeleeModePrototype>(((WGLearnSchoolEffect) trait.Effects[0]).School));
            }
        });
    }

    [Test]
    public async Task BellBreaksGuards()
    {
        var target = await Person(1f);
        await Server.WaitAssertion(() =>
        {
            SEntMan.System<WGHandSchoolsSystem>().Learn(SPlayer, "WGMeleeModeBell");
            float Pay(string mode, bool heavy = true)
            {
                Assert.That(Combat.SetFistMode(SPlayer, mode), Is.True);
                var stamina = SEntMan.GetComponent<Content.Shared.Damage.Components.StaminaComponent>(target);
                stamina.StaminaDamage = 0f;
                var before = stamina.StaminaDamage;
                Fighter(SPlayer).Releasing = heavy;
                Combat.TryRaiseGuard((target, Fighter(target)), false);
                var spent = stamina.StaminaDamage;
                Assert.That(Combat.TryDefend(SPlayer, target, SPlayer, SEntMan.GetComponent<MeleeWeaponComponent>(SPlayer), heavy), Is.True);
                Fighter(SPlayer).Releasing = false;
                Assert.That(spent, Is.GreaterThanOrEqualTo(before));
                return stamina.StaminaDamage - spent;
            }

            var usual = Pay("WGMeleeModePlainHands");
            Assert.That(Pay("WGMeleeModeBell"), Is.EqualTo(usual * 2f).Within(0.5f));
            var light = Pay("WGMeleeModePlainHands", false);
            Assert.That(light, Is.GreaterThan(0f));
            Assert.That(Pay("WGMeleeModeBell", false), Is.EqualTo(light).Within(0.1f), "a light punch isn't the same in every school");

            // A guard raised just in time turns other heavy blows aside, not this one.
            Combat.LowerGuard(target);
            Fighter(target).ParryReadyAt = TimeSpan.Zero;
            Assert.That(Combat.TryRaiseGuard((target, Fighter(target))), Is.True);
            Combat.TryDefend(SPlayer, target, SPlayer, SEntMan.GetComponent<MeleeWeaponComponent>(SPlayer), true);
            Assert.That(Combat.IsExposed(SPlayer), Is.False, "it was deflected");
        });
    }
}
