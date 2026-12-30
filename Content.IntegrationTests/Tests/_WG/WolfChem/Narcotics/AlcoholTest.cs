using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.WolfChem.Narcotics;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.EntityEffects.Effects;
using Content.Shared._WG.WolfChem.Narcotics;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Drunk;
using Content.Shared.EntityEffects;
using Content.Shared.FixedPoint;
using Content.Shared.StatusEffect;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.WolfChem.Narcotics;

/// <summary>
/// Ethanol holds the drunk timer at its units in the blood, and a smaller hold never cuts a longer timer short.
/// </summary>
[TestFixture]
[TestOf(typeof(WGAlcoholSystem))]
public sealed class AlcoholTest
{
    [Test]
    public async Task DrunkFollowsBloodTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var status = server.System<StatusEffectsSystem>();
            var timing = server.ResolveDependency<IGameTiming>();
            var ethanol = server.ProtoMan.Index<ReagentPrototype>("Ethanol");
            var drunk = ethanol.Metabolisms!["Alcohol"].Effects.OfType<Drunk>().Single();
            var mob = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);

            double Left()
            {
                return status.TryGetTime(mob, SharedDrunkSystem.DrunkKey, out var time)
                    ? (time.Value.Item2 - timing.CurTime).TotalSeconds
                    : 0;
            }

            void Metabolise(float units)
            {
                var blood = new Solution();
                blood.AddReagent(ethanol.ID, FixedPoint2.New(units));
                drunk.Effect(new EntityEffectReagentArgs(mob, entMan, null, blood, FixedPoint2.New(0.025), ethanol, null,
                    FixedPoint2.New(1)));
            }

            Metabolise(5f);
            Assert.That(Left(), Is.EqualTo(100).Within(0.5), "5 u holds 100 s: booze power 2 times 10 a unit.");

            Metabolise(2f);
            Assert.That(Left(), Is.EqualTo(100).Within(0.5), "Less ethanol doesn't cut a longer timer short.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The drunk veer to both sides, more the drunker they are, and never faster. The sober walk straight.</summary>
    [Test]
    public async Task DrunkStumbleTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var walk = server.System<WGDrunkWalkSystem>();
        var wish = new Vector2(0, 4);
        EntityUid mob = default;
        await server.WaitAssertion(() =>
        {
            mob = server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            Assert.That(walk.Stumble(mob, wish), Is.EqualTo(wish));
        });

        var veered = new List<double>();
        foreach (var seconds in new[] { 60f, 300f })
        {
            var (left, right) = (0d, 0d);
            await server.WaitPost(() => server.System<WGAlcoholSystem>().HoldDrunkenness(mob, seconds, false));
            for (var i = 0; i < 16; i++)
            {
                await pair.RunTicksSync(server.Timing.TickRate / 3);
                await server.WaitAssertion(() =>
                {
                    var step = walk.Stumble(mob, wish);
                    Assert.That(step.Length(), Is.EqualTo(wish.Length()).Within(0.001));
                    var off = Angle.ShortestDistance(wish.ToAngle(), step.ToAngle()).Degrees;
                    left = Math.Max(left, off);
                    right = Math.Max(right, -off);
                });
            }

            Assert.That(left, Is.GreaterThan(3));
            Assert.That(right, Is.GreaterThan(3));
            veered.Add(Math.Max(left, right));
        }

        Assert.That(veered[0], Is.LessThan(15));
        Assert.That(veered[1], Is.InRange(25, 50));
        await pair.CleanReturnAsync();
    }

    /// <summary>A human liver clears a drink slowly, and faster from 18 u so that drinks don't pile up.</summary>
    [Test]
    public async Task ClearanceTest()
    {
        const int seconds = 25;
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var solutions = server.System<SharedSolutionContainerSystem>();
        EntityUid tipsy = default;
        EntityUid wasted = default;

        float Ethanol(EntityUid mob)
        {
            Assert.That(solutions.TryGetSolution(mob, BloodstreamComponent.DefaultChemicalsSolutionName, out _, out var blood));
            return blood!.GetTotalPrototypeQuantity("Ethanol").Float();
        }

        await server.WaitAssertion(() =>
        {
            var bloodstream = server.System<BloodstreamSystem>();
            tipsy = server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            wasted = server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            Assert.That(bloodstream.TryAddToChemicals(tipsy, new Solution("Ethanol", 5)));
            Assert.That(bloodstream.TryAddToChemicals(wasted, new Solution("Ethanol", 22)));
        });
        await pair.RunTicksSync(server.Timing.TickRate * seconds);
        await server.WaitAssertion(() =>
        {
            Assert.That(5 - Ethanol(tipsy), Is.EqualTo(0.012f * seconds).Within(0.04));
            Assert.That(22 - Ethanol(wasted), Is.EqualTo(0.032f * seconds).Within(0.08));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An overdose drunkenness counts only the units above its threshold: Bicaridine from 16 u.</summary>
    [Test]
    public async Task DrunkAboveThresholdTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var status = server.System<StatusEffectsSystem>();
            var timing = server.ResolveDependency<IGameTiming>();
            var bicaridine = server.ProtoMan.Index<ReagentPrototype>("Bicaridine");
            var drunk = bicaridine.Metabolisms!["Medicine"].Effects.OfType<Drunk>().Single();
            var mob = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);

            double Left()
            {
                return status.TryGetTime(mob, SharedDrunkSystem.DrunkKey, out var time)
                    ? (time.Value.Item2 - timing.CurTime).TotalSeconds
                    : 0;
            }

            void Metabolise(float units)
            {
                var blood = new Solution();
                blood.AddReagent(bicaridine.ID, FixedPoint2.New(units));
                drunk.Effect(new EntityEffectReagentArgs(mob, entMan, null, blood, FixedPoint2.New(0.2), bicaridine,
                    null, FixedPoint2.New(1)));
            }

            Metabolise(15f);
            Assert.That(Left(), Is.EqualTo(0), "Below the threshold there is no drunkenness.");

            Metabolise(20f);
            Assert.That(Left(), Is.EqualTo(3 * drunk.PerUnitInBlood * 4).Within(0.5), "Only the 4 u above 16 count.");
        });

        await pair.CleanReturnAsync();
    }
}
