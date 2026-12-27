#nullable enable
using System.Linq;
using Content.Server.EntityEffects.Effects.StatusEffects;
using Content.Server.Explosion.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Explosion.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._WG.LiveFixes;

/// <summary>Faults the build and the test logs had been warning about.</summary>
[TestFixture]
public sealed class WGWarningAuditTest
{
    /// <summary>Every status effect a reagent causes has a name in the guidebook, and the highlight button a tooltip.</summary>
    [Test]
    public async Task StatusEffectsHaveNames()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var loc = server.ResolveDependency<ILocalizationManager>();

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var reagent in server.ProtoMan.EnumeratePrototypes<ReagentPrototype>())
                {
                    if (reagent.Metabolisms == null)
                        continue;

                    foreach (var effect in reagent.Metabolisms.SelectMany(entry => entry.Value.Effects).OfType<GenericStatusEffect>())
                        Assert.That(loc.HasString($"reagent-effect-status-effect-{effect.Key}"), $"{reagent.ID}'s {effect.Key} has no name.");
                }

                Assert.That(loc.HasString("hud-chatbox-highlights-tooltip"), "The chat highlight button has no tooltip.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Shared code that queues an explosion reaches the server's, not the empty stub.</summary>
    [Test]
    public void SharedExplosionsReachTheServer()
    {
        var queue = typeof(ExplosionSystem).GetMethods()
            .Single(m => m.Name == nameof(ExplosionSystem.QueueExplosion) && m.GetParameters()[0].ParameterType == typeof(EntityUid));
        Assert.That(queue.GetBaseDefinition().DeclaringType, Is.EqualTo(typeof(SharedExplosionSystem)));
    }
}
