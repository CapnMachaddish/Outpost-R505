#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._Mono.Cloning;
using Content.Server._WG.Cooking;
using Content.Server._WG.Warmth;
using Content.Server.Materials;
using Content.Server.Traits;
using Content.Shared._WG.Cooking;
using Content.Shared._WG.Traits;
using Content.Shared.Cloning;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Mind;
using Content.Shared.Movement.Systems;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Traits;

/// <summary>Steadfast changes how much damage slows a body that already has its own slowdown, and a clone keeps it.</summary>
[TestFixture]
[TestOf(typeof(WGSteadfastSystem))]
public sealed class SteadfastTest
{
    /// <summary>
    /// The speed left at 65, 75 and 95 damage, without the trait and with it. A goblin is slowed 25% at the most by
    /// itself, which Steadfast must not make worse.
    /// </summary>
    [TestCase("Human", "MobHuman", new[] { 0.7f, 0.7f, 0.5f }, new[] { 1f, 0.83f, 0.7f })]
    [TestCase("Vulpkanin", "MobVulpkanin", new[] { 0.7f, 0.7f, 0.5f }, new[] { 1f, 0.83f, 0.7f })]
    [TestCase("WGCanine", "WGMobCanine", new[] { 0.7f, 0.7f, 0.5f }, new[] { 1f, 0.83f, 0.7f })]
    [TestCase("IPC", "MobIPC", new[] { 0.7f, 0.7f, 0.5f }, new[] { 1f, 0.83f, 0.7f })]
    [TestCase("Goblin", "MobGoblin", new[] { 0.85f, 0.85f, 0.75f }, new[] { 1f, 0.85f, 0.75f })]
    public async Task SteadfastSlowsLess(string species, string prototype, float[] without, float[] with)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var levels = new[] { 65, 75, 95 };

        await server.WaitAssertion(() =>
        {
            var mob = entMan.SpawnAttachedTo(prototype, map.GridCoords);

            float Speed(int damage)
            {
                var damageable = entMan.GetComponent<DamageableComponent>(mob);
                var spec = new DamageSpecifier();
                spec.DamageDict["Blunt"] = FixedPoint2.New(damage);
                entMan.System<DamageableSystem>().SetDamage(mob, damageable, spec);
                Assert.That(damageable.TotalDamage, Is.EqualTo(FixedPoint2.New(damage)));

                var ev = new RefreshMovementSpeedModifiersEvent();
                entMan.EventBus.RaiseLocalEvent(mob, ev);
                return ev.SprintSpeedModifier;
            }

            var before = levels.Select(Speed).ToArray();
            var profile = HumanoidCharacterProfile.DefaultWithSpecies(species).WithTraitPreference("Steadfast", server.ProtoMan);
            entMan.System<TraitSystem>().WgApplyProfileTraits(mob, pair.Player!, profile);
            var after = levels.Select(Speed).ToArray();

            // Anything else that slows the body does so both times, so the ratio holds only the damage's share.
            Assert.Multiple(() =>
            {
                for (var i = 0; i < levels.Length; i++)
                {
                    Assert.That(after[i] / before[i], Is.EqualTo(with[i] / without[i]).Within(0.01f),
                        $"{species} at {levels[i]} damage: {before[i]:F2} of its speed without Steadfast, {after[i]:F2} with it.");
                }
            });
            entMan.DeleteEntity(mob);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A Numbed drink eases the slowdown Steadfast leaves, as it does anyone else's.</summary>
    [Test]
    public async Task NumbedCupAddsToSteadfast()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var mob = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithTraitPreference("Steadfast", server.ProtoMan);
            entMan.System<TraitSystem>().WgApplyProfileTraits(mob, pair.Player!, profile);
            var spec = new DamageSpecifier();
            spec.DamageDict["Blunt"] = FixedPoint2.New(75);
            entMan.System<DamageableSystem>().SetDamage(mob, entMan.GetComponent<DamageableComponent>(mob), spec);

            float Slowed()
            {
                var ev = new ModifySlowOnDamageSpeedEvent(0.7f);
                entMan.EventBus.RaiseLocalEvent(mob, ref ev);
                return ev.Speed;
            }

            Assert.That(Slowed(), Is.EqualTo(0.83f).Within(0.001f));

            var tea = new WGMealBuffEvent(mob, new List<WGMealTrait> { WGMealTrait.Numbed }, 1f, 6f, Cup: true);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref tea);
            var ease = Math.Min(0.3f, 0.2f * entMan.System<WGMealSystem>().ComfortFactor(mob));
            Assert.That(ease, Is.GreaterThan(0.01f), "The drink does nothing.");
            Assert.That(Slowed(), Is.EqualTo(1f - 0.17f * (1f - ease)).Within(0.001f));
            entMan.DeleteEntity(mob);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CloneKeepsSteadfastAndTemperatureTolerance()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var session = pair.Player!;
            var source = entMan.SpawnAttachedTo("MobVulpkanin", map.GridCoords);
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Vulpkanin")
                .WithTraitPreference("Steadfast", server.ProtoMan)
                .WithTraitPreference("TemperatureTolerance", server.ProtoMan);
            entMan.System<TraitSystem>().WgApplyProfileTraits(source, session, profile);

            var minds = entMan.System<SharedMindSystem>();
            var mind = minds.CreateMind(session.UserId, "Tester");
            minds.TransferTo(mind, source, mind: mind.Comp);
            minds.SetUserId(mind, session.UserId, mind.Comp);

            var cloning = entMan.System<GeneticCloningSystem>();
            var record = cloning.CreateRecord(source, out var failReason);
            Assert.That(record, Is.Not.Null, failReason);

            var pod = entMan.SpawnAttachedTo("CloningPod", map.GridCoords);
            var podComp = entMan.GetComponent<CloningPodComponent>(pod);
            entMan.System<MaterialStorageSystem>().TryChangeMaterialAmount(pod, podComp.RequiredMaterial, 100000);
            Assert.That(cloning.TryCloning(pod, record!, podComp), Is.True);
            var clone = podComp.BodyContainer.ContainedEntity!.Value;

            Assert.Multiple(() =>
            {
                Assert.That(entMan.TryGetComponent(clone, out WGSteadfastComponent? steadfast), Is.True, "The clone lost Steadfast.");
                Assert.That(steadfast?.SpeedModifierThresholds, Has.Count.EqualTo(2));
                Assert.That(entMan.TryGetComponent(clone, out WGColdToleranceComponent? tolerance), Is.True, "The clone lost Temperature Tolerance.");
                Assert.That(tolerance?.CoolingCoefficient, Is.EqualTo(0.6f));
            });
        });

        await pair.CleanReturnAsync();
    }
}
