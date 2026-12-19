using Content.Server._WG.Numob;
using Content.Shared.Damage;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>
/// Hurt and a fallen ally lower a mob's morale; below its flee level it flees and below its surrender level it gives
/// up, while a mob whose flee and regroup levels are zero, as the crew's are, never does either however low it sinks.
/// </summary>
[TestFixture]
[TestOf(typeof(MobMoraleSystem))]
public sealed class NumobMoraleTest
{
    [Test]
    public async Task HurtAndLossesBreakMoraleTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            NumobTestKit.Floor(pair, map, 8, 8);
            var morale = entMan.System<MobMoraleSystem>();
            var mob = NumobTestKit.Mob(entMan, NumobTestKit.Merc, NumobTestKit.Tile(map, 2, 2));
            var ally = NumobTestKit.Mob(entMan, NumobTestKit.Merc, NumobTestKit.Tile(map, 4, 2));
            var comp = entMan.GetComponent<MobMoraleComponent>(mob);
            Assert.That(comp.CanSurrender, Is.True, "Precondition: SoldierMorale lets a mercenary surrender.");
            // Surrender is final, so its level stays out of reach until the last step.
            comp.SurrenderBelow = -10f;

            Assert.That(morale.Reassess(mob), Is.EqualTo(MobMoraleState.Steady));
            var calm = comp.Morale;

            var hit = new DamageSpecifier { DamageDict = { ["Blunt"] = 30 } };
            entMan.System<DamageableSystem>().TryChangeDamage(mob, hit, ignoreResistances: true);
            morale.Reassess(mob);
            var hurt = comp.Morale;
            Assert.That(hurt, Is.LessThan(calm - 0.05f), "being hurt did not lower morale");

            entMan.System<MobStateSystem>().ChangeMobState(ally, MobState.Dead);
            morale.Reassess(mob);
            Assert.That(comp.DeathPenalty, Is.GreaterThan(0f), "the ally dying beside it was not felt");
            Assert.That(comp.Morale, Is.LessThan(hurt - 0.1f), "an ally dying beside it did not lower morale");

            // The levels of a more brittle mob, just above where its morale stands.
            var senses = entMan.GetComponent<MobSensesComponent>(mob);
            senses.Hostile = entMan.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 6, 2));
            senses.HostileVisible = false;
            senses.HostileDistance = 4f;
            // A nonpositive threshold disables fleeing even when losses drive morale below zero.
            comp.FleeBelow = System.MathF.Max(0.01f, comp.Morale + 0.05f);
            Assert.That(morale.Reassess(mob), Is.EqualTo(MobMoraleState.Flee), "below its flee level it did not flee");
            comp.SurrenderBelow = comp.Morale + 0.05f;
            Assert.That(morale.Reassess(mob), Is.EqualTo(MobMoraleState.Flee), "it surrendered to someone out of sight");
            senses.HostileVisible = true;
            Assert.That(morale.Reassess(mob), Is.EqualTo(MobMoraleState.Flee), "it gave up while still fit to run");
            comp.SurrenderHurt = comp.FleeHurt;
            Assert.That(morale.Reassess(mob), Is.EqualTo(MobMoraleState.Surrender), "below its surrender level it did not give up");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ZeroLevelsNeverFleeTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            NumobTestKit.Floor(pair, map, 8, 8);
            var morale = entMan.System<MobMoraleSystem>();
            var mob = NumobTestKit.Mob(entMan, NumobTestKit.Merc, NumobTestKit.Tile(map, 2, 2));
            var now = server.ResolveDependency<IGameTiming>().CurTime;

            // Soldier without SoldierMorale, as the Crew family runs it.
            var comp = entMan.GetComponent<MobMoraleComponent>(mob);
            comp.FleeBelow = 0f;
            comp.RegroupBelow = 0f;
            comp.CanSurrender = false;

            // Hurt, pinned down, a fresh loss and allies beside it: morale well under zero.
            entMan.GetComponent<MobSensesComponent>(mob).Allies = 2;
            var hit = new DamageSpecifier { DamageDict = { ["Blunt"] = 40 } };
            entMan.System<DamageableSystem>().TryChangeDamage(mob, hit, ignoreResistances: true);
            comp.Suppression = 1f;
            comp.SuppressionAt = now;
            comp.DeathPenalty = 0.6f;
            comp.DeathPenaltyAt = now;

            var state = morale.Reassess(mob);
            Assert.That(comp.Morale, Is.LessThan(0f), "Precondition: morale is below zero.");
            Assert.That(state, Is.EqualTo(MobMoraleState.Cover), "a mob with no flee or regroup level left cover for them");
        });

        await pair.CleanReturnAsync();
    }
}
