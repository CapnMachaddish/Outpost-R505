using System.Collections.Generic;
using Content.Client.Humanoid;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Robust.Client.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Humanoid;

/// <summary>A naga's tail stands in for the legs: they aren't drawn, and it slithers. Hidden, it gives them back.</summary>
[TestFixture]
public sealed class NagaTailTest
{
    private static readonly HumanoidVisualLayers[] Legs =
    {
        HumanoidVisualLayers.LLeg, HumanoidVisualLayers.RLeg, HumanoidVisualLayers.LFoot, HumanoidVisualLayers.RFoot,
    };

    [TestCase("ReptilianTailNaga", 2)]
    [TestCase("ReptilianTailNagaStriped", 3)]
    [TestCase("ReptilianTailNagaRattlesnake", 3)]
    public async Task TailTakesTheLegsPlace(string tail, int colors)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var human = HumanoidCharacterProfile.DefaultWithSpecies("Human");
        var naga = human.WithCharacterAppearance(human.Appearance.WithMarkings(new List<Marking> { new(tail, colors) }));

        await client.WaitAssertion(() =>
        {
            var entMan = client.EntMan;
            var humanoids = entMan.System<HumanoidAppearanceSystem>();
            var sprites = entMan.System<SpriteSystem>();
            var species = client.ResolveDependency<IPrototypeManager>().Index<SpeciesPrototype>("Human");
            var doll = entMan.Spawn(species.DollPrototype, MapCoordinates.Nullspace);
            var sprite = entMan.GetComponent<SpriteComponent>(doll);
            var humanoid = entMan.GetComponent<HumanoidAppearanceComponent>(doll);

            humanoids.LoadProfile(doll, human);
            CheckLegs(true, "without the tail");
            Assert.That(humanoids.TryGetMarkingFootsteps(doll, out _), Is.False);

            humanoids.LoadProfile(doll, naga);
            CheckLegs(false, "under the tail");
            Assert.That(humanoids.TryGetMarkingFootsteps(doll, out var sound), Is.True);
            Assert.That((sound as SoundCollectionSpecifier)?.Collection?.Id, Is.EqualTo("FootstepSnake"));

            humanoids.SetLayerVisibility((doll, humanoid), HumanoidVisualLayers.Tail, false);
            CheckLegs(true, "with the tail hidden");
            Assert.That(humanoids.TryGetMarkingFootsteps(doll, out _), Is.False);

            humanoids.SetLayerVisibility((doll, humanoid), HumanoidVisualLayers.Tail, true);
            CheckLegs(false, "with the tail back");
            entMan.DeleteEntity(doll);

            void CheckLegs(bool shown, string when)
            {
                foreach (var leg in Legs)
                {
                    Assert.That(sprites.LayerMapTryGet((doll, sprite), leg, out var index, false), Is.True, $"{leg}");
                    Assert.That(sprite[index].Visible, Is.EqualTo(shown), $"{leg} {when}");
                }
            }
        });

        await pair.CleanReturnAsync();
    }
}
