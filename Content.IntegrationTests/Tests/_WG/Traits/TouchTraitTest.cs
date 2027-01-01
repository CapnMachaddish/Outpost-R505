using Content.Shared._WG.Standing;
using Content.Shared._WG.Traits;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Stunnable;
using Content.Shared.Traits;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Traits;

/// <summary>The touch traits' lines exist, and a pat on either kind of character still counts as the interaction.</summary>
[TestFixture]
public sealed class TouchTraitTest
{
    private static readonly ProtoId<TraitPrototype>[] TouchTraits = { "WGPettable", "WGTouchAverse" };

    [Test]
    public async Task PatUsesTraitLines()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var loc = server.ResolveDependency<ILocalizationManager>();
            foreach (var id in TouchTraits)
            {
                var trait = server.ProtoMan.Index(id);
                Assert.That(trait.Cost, Is.EqualTo(0), $"{id} is free");

                var user = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
                var target = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
                entMan.AddComponents(target, trait.Components, false);
                var touch = entMan.GetComponent<WGTouchComponent>(target);
                Assert.That(loc.HasString(touch.UserMessage), Is.True, $"{id} has no line for the one patting");
                Assert.That(loc.HasString(touch.OthersMessage), Is.True, $"{id} has no line for onlookers");

                var pat = new InteractHandEvent(user, target);
                entMan.EventBus.RaiseLocalEvent(target, pat);
                Assert.That(pat.Handled, Is.True, $"a pat on {id} did nothing");

                var floored = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
                entMan.AddComponents(floored, trait.Components, false);
                Assert.That(entMan.System<SharedStunSystem>().TryKnockdown(floored, TimeSpan.FromSeconds(30), true));
                entMan.EventBus.RaiseLocalEvent(floored, new InteractHandEvent(user, floored));
                Assert.That(entMan.HasComponent<WGHelpedUpComponent>(floored), Is.True, $"{id} can't be helped up by hand");
            }
        });

        await pair.CleanReturnAsync();
    }
}
