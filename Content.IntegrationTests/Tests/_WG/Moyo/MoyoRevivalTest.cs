#nullable enable
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Electrocution;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Systems;
using NUnit.Framework;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Moyo;

/// <summary>
/// The playtest of 2026-11-24: a Moyo in cardiac arrest from blood loss was shocked, the shock was accepted, and the
/// player came back to the same arrest card, at 42 % deep-blue and again at 74 %. This runs that shock on a Moyo that
/// bled out, from death and from a living collapsed arrest, with the Bloodloss ledger full as the analyzer showed it,
/// beside a human on the same numbers: a shock that lands has to end the arrest and keep it ended.
/// </summary>
[TestFixture]
public sealed class MoyoRevivalTest : WolfmedGameTest
{
    private sealed record Case(string Label, string Prototype, bool Dead, float Fraction)
    {
        public EntityUid Body;
    }

    [Test]
    public async Task ShockedMoyoStaysOutOfArrestTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var life = server.System<WolfmedLifeSystem>();
        var revival = server.System<WolfmedRevivalSystem>();
        var bloodstream = server.System<BloodstreamSystem>();
        var damageable = server.System<DamageableSystem>();
        var electrocution = server.System<ElectrocutionSystem>();
        var mobState = server.System<MobStateSystem>();

        var cases = new List<Case>();
        foreach (var (prototype, species) in new[] { ("WGMobMoyo", "moyo"), ("MobHuman", "human") })
        {
            foreach (var dead in new[] { true, false })
            {
                foreach (var fraction in new[] { 0.42f, 0.74f })
                    cases.Add(new Case($"{species} {(dead ? "dead" : "living")} at {fraction:P0}", prototype, dead, fraction));
            }
        }

        // Every shock lands: the question is what happens after one that does.
        revival.ForcedRoll = 0f;
        try
        {
            await server.WaitPost(() =>
            {
                foreach (var c in cases)
                    c.Body = SEntMan.SpawnAttachedTo(c.Prototype, map.GridCoords);
            });
            await Pair.RunTicksSync(5);

            await server.WaitAssertion(() =>
            {
                foreach (var c in cases)
                {
                    // Bled to the fraction, the Bloodloss ledger as full as the playtest had it, then the heart stops.
                    var blood = SEntMan.GetComponent<BloodstreamComponent>(c.Body);
                    var missing = blood.BloodMaxVolume * (1f - c.Fraction);
                    Assert.That(bloodstream.TryModifyBloodLevel(c.Body, -missing), $"{c.Label}: could not bleed the body.");
                    damageable.TryChangeDamage(c.Body,
                        new DamageSpecifier { DamageDict = { ["Bloodloss"] = FixedPoint2.New(200) } },
                        ignoreResistances: true, interruptsDoAfters: false);
                    // Collapsed at once: the Dying state the card showed, without the 45 s walk to it.
                    Assert.That(life.StartArrest(c.Body, "blood", atOnce: true), $"{c.Label}: the fixture could not stop the heart.");
                    if (c.Dead)
                        Assert.That(life.Kill(c.Body), $"{c.Label}: the fixture could not kill the body.");
                }
            });
            await Pair.RunSeconds(2);

            await server.WaitAssertion(() =>
            {
                foreach (var c in cases)
                {
                    Assert.That(life.InArrest(c.Body) || mobState.IsDead(c.Body), $"{c.Label}: not in arrest before the shock.");
                    if (!c.Dead)
                        Assert.That(life.ArrestCollapsed(c.Body), $"{c.Label}: the arrest had not collapsed.");

                    // The paddles, in the defibrillator's own order: the zap's electrocution, then the shock.
                    electrocution.TryDoElectrocution(c.Body, null, 5, TimeSpan.FromSeconds(3), true, ignoreInsulation: true);
                    Assert.That(revival.TryDefibrillate(c.Body, out var line), $"{c.Label}: the shock was refused: {line}.");
                    Assert.That(line, Is.EqualTo(WolfmedRevivalSystem.Success), $"{c.Label}: the paddles said {line}.");
                    Check(c, "right after the shock");
                }
            });

            foreach (var seconds in new[] { 2, 8, 30 })
            {
                await Pair.RunSeconds(seconds);
                await server.WaitAssertion(() =>
                {
                    foreach (var c in cases)
                        Check(c, $"{seconds} s on");
                });
            }
        }
        finally
        {
            revival.ForcedRoll = null;
        }

        void Check(Case c, string when)
        {
            var state = SEntMan.GetComponent<WolfmedConsciousnessComponent>(c.Body).State;
            var report = $"{c.Label}, {when}: {(mobState.IsDead(c.Body) ? "dead" : "alive")}, " +
                         $"{(life.InArrest(c.Body) ? "in arrest" : "no arrest")}, {state}, " +
                         $"oxygenation {life.GetOxygenation(c.Body):F2}, blood {life.GetBlood(c.Body):P0}, " +
                         $"grace {life.GetPostShockGraceSeconds(c.Body):F0} s";
            TestContext.Out.WriteLine(report);
            Assert.Multiple(() =>
            {
                Assert.That(mobState.IsDead(c.Body), Is.False, $"{report}: dead again.");
                Assert.That(life.InArrest(c.Body), Is.False, $"{report}: in arrest again.");
            });
        }
    }
}
