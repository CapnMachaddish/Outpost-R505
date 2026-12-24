#nullable enable
using Content.Server._WG.RaceOni.OpenHands;
using Content.Shared._WG.MeleeCombat;
using Content.Shared._WG.Modsuits.Modules;
using Content.Shared._WG.RaceOni.Kata;
using Content.Shared.ActionBlocker;
using Content.Shared.CombatMode.Pacification;
using Content.Shared.Damage;
using Content.Shared.Standing;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Weapons.Melee;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;

namespace Content.IntegrationTests.Tests._WG.RaceOni;

/// <summary>Kata done with the keys a player presses, and what clears or refuses them.</summary>
[TestFixture]
[TestOf(typeof(WGKataSystem))]
public sealed class KataTest : OniClientTest
{
    private WGMeleeCombatSystem Combat => SEntMan.System<WGMeleeCombatSystem>();
    private WGKataComponent Kata => SEntMan.GetComponent<WGKataComponent>(SPlayer);

    private float Hurt(EntityUid uid)
    {
        var total = SEntMan.GetComponent<DamageableComponent>(uid).TotalDamage;
        return total.Float();
    }

    /// <summary>
    /// A light punch, as the client sends it. The test client can't click on a body, which takes a viewport, so the
    /// message names it.
    /// </summary>
    private async Task Punch(EntityUid target)
    {
        var net = SEntMan.GetNetEntity(target);
        await Client.WaitPost(() =>
        {
            var there = CEntMan.GetNetCoordinates(CEntMan.GetComponent<TransformComponent>(CEntMan.GetEntity(net)).Coordinates);
            CEntMan.RaisePredictiveEvent(new Content.Shared.Weapons.Melee.Events.LightAttackEvent(net, CEntMan.GetNetEntity(CPlayer), there));
        });
        await RunTicks(5);
        await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(new Content.Shared.Weapons.Melee.Events.StopAttackEvent(CEntMan.GetNetEntity(CPlayer))));
        await RunSeconds(1.1f);
    }

    [Test]
    public async Task PutAwayShutsThemInTheLocker()
    {
        EntityUid locker = default;
        await Server.WaitPost(() =>
        {
            locker = SEntMan.SpawnAttachedTo("LockerSteel", Beside(2f));
            SEntMan.System<SharedEntityStorageSystem>().OpenStorage(locker);
        });
        var target = await Person(1f);
        await Punch(target);
        Assert.That(Kata.Steps, Has.Count.EqualTo(1));
        await Punch(target);
        Assert.That(Kata.Steps, Has.Count.EqualTo(2));
        await Client.WaitAssertion(() =>
            Assert.That(CEntMan.GetComponent<WGKataComponent>(CPlayer).Steps, Has.Count.EqualTo(2), "nobody sees the dots"));

        var hurt = Hurt(target);
        await Tap(EngineKeyFunctions.UseSecondary);
        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<SharedContainerSystem>().TryGetContainingContainer(target, out var container), Is.True, "still outside");
            Assert.That(container!.Owner, Is.EqualTo(locker));
            Assert.That(Hurt(target), Is.EqualTo(hurt).Within(0.5f), "the last step hurt");
            Assert.That(Kata.Steps, Is.Empty);

            var storage = SEntMan.System<SharedEntityStorageSystem>();
            Assert.That(storage.IsOpen(locker), Is.False);
            storage.OpenStorage(locker);
            Assert.That(SEntMan.System<WGKataSystem>().IsFair(target, WGKataKind.PutAway), Is.False, "the same again at once");
            Assert.That(SEntMan.System<WGKataSystem>().IsFair(target, WGKataKind.ChangePlaces), Is.True);
        });
    }

    [Test]
    public async Task ChangePlacesSwaps()
    {
        var target = await Person(1f);
        await Punch(target);
        await Server.WaitPost(() => SEntMan.System<WGKataSystem>().Step(SPlayer, WGKataStep.Dodge));
        var hurt = Hurt(target);
        await Punch(target);
        await Server.WaitAssertion(() =>
        {
            Assert.That(X(SPlayer), Is.EqualTo(1f).Within(0.4f));
            Assert.That(X(target), Is.EqualTo(0f).Within(0.4f));
            Assert.That(Hurt(target), Is.EqualTo(hurt).Within(0.5f));
        });
    }

    [Test]
    public async Task HangUpHoldsThemAndTheyWriggleFree()
    {
        await Server.WaitPost(() =>
        {
            for (var y = -1; y <= 1; y++)
            {
                SEntMan.SpawnAttachedTo("WallSolid", Beside(2f, y));
            }

            Kata.Known = new System.Collections.Generic.List<WGKataKind> { WGKataKind.HangUp };
            SEntMan.Dirty(SPlayer, Kata);
        });
        var target = await Person(1f);
        await Server.WaitPost(() =>
        {
            OniTestFloor.Face(SEntMan, SPlayer, true);
            Combat.TryRaiseGuard((SPlayer, SEntMan.GetComponent<WGMeleeCombatantComponent>(SPlayer)));
            Combat.TryDefend(target, SPlayer, target, SEntMan.GetComponent<MeleeWeaponComponent>(target), false);
            Assert.That(Kata.Steps, Is.EqualTo(new[] { WGKataStep.Parry }));
            Combat.LowerGuard(SPlayer);
        });
        await RunTicks(5);
        await Punch(target);
        await Tap(EngineKeyFunctions.UseSecondary);
        await RunTicks(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WGHungUpComponent>(target), Is.True, "not on the wall");
            Assert.That(SEntMan.System<ActionBlockerSystem>().CanMove(target), Is.False);
            Assert.That(SEntMan.System<StandingStateSystem>().IsDown(target), Is.False);
            Assert.That(X(target), Is.LessThan(1.5f), "inside the wall");
        });
        await RunSeconds(3.2f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WGHungUpComponent>(target), Is.False);
            Assert.That(SEntMan.System<ActionBlockerSystem>().CanMove(target), Is.True);
        });
    }

    [Test]
    public async Task SweepSitsDownThoseWithoutAGuard()
    {
        var open = await Person(1f);
        var guarding = await Person(-1f);
        var bystander = await Person(0.9f, fighting: false);
        await Server.WaitAssertion(() =>
        {
            Transform.SetCoordinates(bystander, Beside(0f, 1f));
            var kata = SEntMan.System<WGKataSystem>();
            Assert.That(Combat.TryRaiseGuard((guarding, SEntMan.GetComponent<WGMeleeCombatantComponent>(guarding)), false), Is.True);
            kata.Step(SPlayer, WGKataStep.Heavy, open);
            kata.Step(SPlayer, WGKataStep.Light, open);

            SEntMan.EnsureComponent<PacifiedComponent>(SPlayer);
            Assert.That(kata.CanFinish(SPlayer, WGKataStep.Dodge, null), Is.False, "pacified and still at it");
            SEntMan.RemoveComponent<PacifiedComponent>(SPlayer);
            SEntMan.EnsureComponent<ModShoveBlockerActiveComponent>(open);
            Assert.That(kata.CanFinish(SPlayer, WGKataStep.Dodge, null), Is.False, "swept someone who can't be shoved");
            SEntMan.RemoveComponent<ModShoveBlockerActiveComponent>(open);
            Assert.That(kata.TryFinish(SPlayer, WGKataStep.Dodge), Is.True);
        });
        await RunTicks(3);
        await Server.WaitAssertion(() =>
        {
            var standing = SEntMan.System<StandingStateSystem>();
            Assert.That(standing.IsDown(open), Is.True);
            Assert.That(standing.IsDown(guarding), Is.False, "a guard didn't help");
            Assert.That(standing.IsDown(bystander), Is.False, "a bystander sat down");
        });
    }

    [Test]
    public async Task TheHandsHaveToReachThem()
    {
        EntityUid locker = default;
        await Server.WaitPost(() =>
        {
            locker = SEntMan.SpawnAttachedTo("LockerSteel", Beside(5f));
            SEntMan.System<SharedEntityStorageSystem>().OpenStorage(locker);
        });
        var target = await Person(1f);
        await Punch(target);
        await Punch(target);
        await Server.WaitAssertion(() =>
        {
            var kata = SEntMan.System<WGKataSystem>();
            Transform.SetCoordinates(target, Beside(4f));
            Assert.That(kata.LockerBehind((SPlayer, Kata), target), Is.EqualTo(locker));
            Assert.That(kata.CanFinish(SPlayer, WGKataStep.Grab, null), Is.False, "reached four tiles");

            // Near enough, but moved by someone a moment ago.
            Transform.SetCoordinates(locker, Beside(2f));
            Transform.SetCoordinates(target, Beside(1f));
            Assert.That(kata.CanFinish(SPlayer, WGKataStep.Grab, null), Is.True);
            SEntMan.System<WGPersonMoveSystem>().Spare(target, SPlayer);
            Assert.That(kata.CanFinish(SPlayer, WGKataStep.Grab, null), Is.False);
        });

        // The client knows it too, so the key shoves as ever.
        await RunTicks(5);
        await Client.WaitAssertion(() =>
            Assert.That(CEntMan.System<WGKataSystem>().CanFinish(CPlayer, WGKataStep.Grab, null), Is.False, "the client swallows the key"));
        await Tap(EngineKeyFunctions.UseSecondary);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<SharedContainerSystem>().IsEntityInContainer(target), Is.False);
            Assert.That(SEntMan.GetComponent<MeleeWeaponComponent>(SPlayer).NextAttack, Is.GreaterThan(STiming.CurTime), "the key did nothing");
        });
    }

    [Test]
    public async Task ItIsClearedAndRefused()
    {
        var target = await Person(1f);
        var peaceful = await Person(-1f, fighting: false);
        await Server.WaitAssertion(() =>
        {
            var kata = SEntMan.System<WGKataSystem>();
            Assert.That(kata.IsFair(peaceful, WGKataKind.PutAway), Is.False, "a bystander can be stuffed in a locker");
            void Two()
            {
                kata.Step(SPlayer, WGKataStep.Light, target);
                kata.Step(SPlayer, WGKataStep.Light, target);
                Assert.That(Kata.Steps, Has.Count.EqualTo(2));
            }

            // No locker behind them: the key does what it always does.
            Two();
            Assert.That(kata.CanFinish(SPlayer, WGKataStep.Grab, null), Is.False);

            // They parry the next one.
            Combat.TryRaiseGuard((target, SEntMan.GetComponent<WGMeleeCombatantComponent>(target)));
            OniTestFloor.Face(SEntMan, target, false);
            Combat.TryDefend(SPlayer, target, SPlayer, SEntMan.GetComponent<MeleeWeaponComponent>(SPlayer), false);
            Assert.That(Kata.Steps, Is.Empty, "a parry didn't clear it");
            Combat.LowerGuard(target);

            // They dodge it.
            Two();
            SEntMan.GetComponent<WGMeleeCombatantComponent>(target).EvadeUntil = STiming.CurTime + TimeSpan.FromSeconds(1);
            Combat.TryDefend(SPlayer, target, SPlayer, SEntMan.GetComponent<MeleeWeaponComponent>(SPlayer), false);
            Assert.That(Kata.Steps, Is.Empty, "a dodge didn't clear it");

            // Someone else starts over.
            Two();
            kata.Step(SPlayer, WGKataStep.Light, peaceful);
            Assert.That(Kata.Steps, Has.Count.EqualTo(1));
            Two();
        });
        await RunSeconds(4.5f);
        await Server.WaitAssertion(() => Assert.That(Kata.Steps, Is.Empty, "it waits forever"));
    }
}
