#nullable enable
using System.Numerics;
using Content.Shared._WG.MeleeCombat;
using Content.Shared._WG.RaceOni.StandBehind;
using Content.Shared.CombatMode;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Weapons.Melee;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RaceOni;

/// <summary>An Oni's guard covers the one person behind it, at its own price.</summary>
[TestFixture]
[TestOf(typeof(WGGuardianComponent))]
public sealed class StandBehindTest
{
    [Test]
    public async Task AGuardPaysForWhoeverIsBehindIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        var combat = server.System<WGMeleeCombatSystem>();
        var stamina = server.System<StaminaSystem>();

        EntityUid oni = default, friend = default, attacker = default, knife = default;
        float Spent(EntityUid uid) => entMan.GetComponent<StaminaComponent>(uid).StaminaDamage;
        bool Strike(bool heavy = false) => combat.TryDefend(attacker, friend, knife, entMan.GetComponent<MeleeWeaponComponent>(knife), heavy);
        await server.WaitPost(() =>
        {
            friend = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, 0));
            oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, 1));
            attacker = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, 2));
            knife = entMan.SpawnAttachedTo("CombatKnife", OniTestFloor.At(map, 2));
            server.System<SharedCombatModeSystem>().SetInCombatMode(oni, true);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            OniTestFloor.Face(entMan, oni, true);
            Assert.That(Strike(), Is.False, "covered without a guard");

            var guard = (oni, entMan.GetComponent<WGMeleeCombatantComponent>(oni));
            Assert.That(combat.TryRaiseGuard(guard, false), Is.True);
            var before = Spent(oni);
            var unhurt = Spent(friend);
            Assert.That(Strike(), Is.True, "the guard didn't cover them");
            var after = Spent(oni);
            Assert.That(after, Is.GreaterThan(before), "the cover was free");
            Assert.That(Spent(friend), Is.EqualTo(unhurt).Within(0.01f));

            // The same sweep reaching the Oni as well costs nothing more.
            Assert.That(combat.TryDefend(attacker, oni, knife, entMan.GetComponent<MeleeWeaponComponent>(knife), false), Is.True);
            Assert.That(Spent(oni), Is.EqualTo(after).Within(0.01f), "one sweep was paid for twice");

            OniTestFloor.Face(entMan, oni, false);
            Assert.That(Strike(), Is.False, "covered them from a blow it didn't face");
            OniTestFloor.Face(entMan, oni, true);
        });
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            var pool = entMan.GetComponent<StaminaComponent>(oni);
            OniTestFloor.Face(entMan, oni, true);
            stamina.TakeStaminaDamage(oni, pool.CritThreshold - pool.StaminaDamage - 0.5f, pool, visual: false);
            Assert.That(Strike(true), Is.False, "a spent guard still held");
            Assert.That(combat.IsExposed(oni), Is.True);
            Assert.That(combat.IsExposed(friend), Is.True, "the friend wasn't left open");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OnlyTheNearestBehindIsCovered()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        var combat = server.System<WGMeleeCombatSystem>();

        EntityUid oni = default, near = default, far = default, attacker = default;
        await server.WaitPost(() =>
        {
            near = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, 0));
            far = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, -1));
            oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, 1));
            attacker = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, 2));
            server.System<SharedCombatModeSystem>().SetInCombatMode(oni, true);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            OniTestFloor.Face(entMan, oni, true);
            Assert.That(combat.TryRaiseGuard((oni, entMan.GetComponent<WGMeleeCombatantComponent>(oni)), false), Is.True);
            var guardian = (oni, entMan.GetComponent<WGGuardianComponent>(oni));
            Assert.That(combat.Covers(guardian, attacker, near), Is.True);
            Assert.That(combat.Covers(guardian, attacker, far), Is.False);

            // An animal in between takes nobody's place.
            var mouse = entMan.SpawnAttachedTo("MobMouse", OniTestFloor.At(map, 0).Offset(new Vector2(0.4f, 0f)));
            Assert.That(combat.Covers(guardian, attacker, mouse), Is.False, "covered a mouse");
            Assert.That(combat.Covers(guardian, attacker, near), Is.True);

            // Whoever just hit the Oni isn't covered.
            combat.TryDefend(near, oni, near, entMan.GetComponent<MeleeWeaponComponent>(near), false);
            Assert.That(entMan.GetComponent<WGMeleeCombatantComponent>(oni).Guarding, Is.True);
            Assert.That(combat.Covers(guardian, attacker, near), Is.False, "covered an enemy");
        });

        await pair.CleanReturnAsync();
    }
}
