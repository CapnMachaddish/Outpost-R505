#nullable enable
using System.Numerics;
using Content.Shared._WG.MeleeCombat;
using Content.Shared._WG.RaceOni.TwoPalms;
using Content.Shared.ActionBlocker;
using Content.Shared.CombatMode;
using Content.Shared.CombatMode.Pacification;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;

namespace Content.IntegrationTests.Tests._WG.RaceOni;

/// <summary>A tap of the guard key at the last moment of a heavy blow catches the blade, and clicking pulls it away.</summary>
[TestFixture]
[TestOf(typeof(WGTwoPalmsComponent))]
public sealed class TwoPalmsTest : OniClientTest
{
    private WGMeleeCombatSystem Combat => SEntMan.System<WGMeleeCombatSystem>();

    private async Task<(EntityUid Attacker, EntityUid Sword)> Attacker()
    {
        var attacker = await Person(1f);
        EntityUid sword = default;
        await Server.WaitAssertion(() =>
        {
            sword = SEntMan.SpawnAttachedTo("Machete", Beside(1f));
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(attacker, sword, checkActionBlocker: false, animate: false), Is.True);
            OniTestFloor.Face(SEntMan, SPlayer, true);
        });
        await RunSeconds(1.5f);
        return (attacker, sword);
    }

    /// <summary>Has the attacker wind up, and the player tap guard at some share of it.</summary>
    private async Task TapAt(EntityUid attacker, EntityUid sword, float share)
    {
        await Server.WaitAssertion(() => Assert.That(Combat.TryStartWindup(attacker, sword), Is.True));
        var fighter = SEntMan.GetComponent<WGMeleeCombatantComponent>(attacker);
        for (var i = 0; i < 60; i++)
        {
            var now = 0f;
            await Server.WaitPost(() => now = Combat.WindupShare(fighter));
            if (now >= share)
                break;

            await RunTicks(1);
        }

        await Tap(WGMeleeKeys.WGMeleeGuard, 1);
    }

    [Test]
    public async Task CatchesLateAndPullsItAway()
    {
        var (attacker, sword) = await Attacker();
        await TapAt(attacker, sword, 0.8f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WGPalmLockComponent>(SPlayer), Is.True, "never caught it");
            Assert.That(SEntMan.HasComponent<WGPalmLockComponent>(attacker), Is.True);
            Assert.That(SEntMan.System<ActionBlockerSystem>().CanMove(attacker), Is.False);
            Assert.That(SEntMan.GetComponent<WGMeleeCombatantComponent>(attacker).WindupWeapon, Is.Null, "the blow still comes");
        });

        // The other one has no player and pulls five times a second.
        for (var i = 0; i < 25 && SEntMan.HasComponent<WGPalmLockComponent>(SPlayer); i++)
        {
            await Tap(EngineKeyFunctions.Use, 2);
        }

        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WGPalmLockComponent>(SPlayer), Is.False);
            Assert.That(SEntMan.HasComponent<WGPalmLockComponent>(attacker), Is.False);
            Assert.That(Combat.HeldWeapon(SPlayer), Is.EqualTo(sword), "clicking won nothing");
        });

        // A second tap tosses it behind them, which is west.
        await Tap(WGMeleeKeys.WGMeleeGuard, 1);
        await RunSeconds(1f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Combat.HeldWeapon(SPlayer), Is.EqualTo(SPlayer));
            Assert.That(X(sword), Is.LessThan(-1f));
        });
    }

    [Test]
    public async Task NoKeyIsAWayOut()
    {
        var (attacker, sword) = await Attacker();
        await TapAt(attacker, sword, 0.8f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WGPalmLockComponent>(attacker), Is.True, "never caught it");
            SEntMan.System<SharedMoverController>().SetWishDir((attacker, SEntMan.GetComponent<InputMoverComponent>(attacker)), new Vector2(0f, 1f));
            Assert.That(Combat.TryDodge(attacker), Is.False, "dodged out of it");
            var fighter = SEntMan.GetComponent<WGMeleeCombatantComponent>(attacker);
            Assert.That(Combat.TryRaiseGuard((attacker, fighter)), Is.False);
            Assert.That(Combat.TryStartWindup(attacker, sword), Is.False);
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(attacker, false);
        });
        await RunTicks(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WGPalmLockComponent>(attacker), Is.False);
            Assert.That(Combat.HeldWeapon(SPlayer), Is.EqualTo(sword), "walked off with it");
        });
    }

    [Test]
    public async Task ThePacifiedCatchNothing()
    {
        var (attacker, sword) = await Attacker();
        await Server.WaitPost(() => SEntMan.EnsureComponent<PacifiedComponent>(SPlayer));
        await TapAt(attacker, sword, 0.8f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WGPalmLockComponent>(SPlayer), Is.False);
            Assert.That(Combat.HeldWeapon(attacker), Is.EqualTo(sword));
        });
    }

    [Test]
    public async Task TooEarlyIsOnlyAGuard()
    {
        var (attacker, sword) = await Attacker();
        await TapAt(attacker, sword, 0.2f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WGPalmLockComponent>(SPlayer), Is.False);
            Assert.That(SEntMan.GetComponent<WGMeleeCombatantComponent>(attacker).WindupWeapon, Is.EqualTo(sword));
        });
    }

    [Test]
    public async Task WhoeverDoesNotPullLoses()
    {
        var (attacker, sword) = await Attacker();
        await TapAt(attacker, sword, 0.8f);
        await RunSeconds(3.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WGPalmLockComponent>(attacker), Is.False, "locked forever");
            Assert.That(Combat.HeldWeapon(attacker), Is.EqualTo(sword));
            Assert.That(SEntMan.System<ActionBlockerSystem>().CanMove(SPlayer), Is.True);
            Assert.That(SEntMan.GetComponent<WGTwoPalmsComponent>(SPlayer).Ready, Is.GreaterThan(STiming.CurTime), "no wait for the next");
        });
    }
}
