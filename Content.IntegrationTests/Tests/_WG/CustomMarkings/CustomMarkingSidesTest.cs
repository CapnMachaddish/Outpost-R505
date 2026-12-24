using System.Collections.Generic;
using Content.Client._WG.CustomMarkings;
using Content.Client.Humanoid;
using Content.Shared._WG.CustomMarkings;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Robust.Client.GameObjects;
using Robust.Client.ResourceManagement;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.IntegrationTests.Tests._WG.CustomMarkings;

/// <summary>A marking placed under the hair from the front and over it from the sides has a layer at each place.</summary>
[TestFixture]
[TestOf(typeof(CustomMarkingSides))]
public sealed class CustomMarkingSidesTest
{
    // A hash no other fixture stores art under: a pooled client keeps what it cut from a hash.
    private static readonly string Hash = new('7', CustomMarkingRules.HashLength);

    [Test]
    public async Task FacingsAreDrawnApart()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var entMan = client.EntMan;
            var sprites = entMan.System<SpriteSystem>();
            var humanoids = entMan.System<HumanoidAppearanceSystem>();
            var art = new CustomMarkingArt();
            for (var facing = 0; facing < CustomMarkingRules.Facings; facing++)
            {
                for (var y = 0; y < CustomMarkingRules.FrameSize; y++)
                {
                    for (var x = 0; x < CustomMarkingRules.FrameSize; x++)
                    {
                        art.SetPixel(0, facing, x, y, new Rgba32(255, 0, 0, 255));
                    }
                }
            }

            CustomMarkingResources.For(client.ResolveDependency<IResourceCache>()).Store(Hash, art.ToPng());

            var (placement, sides) = CustomMarkingSides.Set(CustomMarkingPlacement.Skin, 0, CustomMarkingArt.East, CustomMarkingPlacement.Hair);
            (placement, sides) = CustomMarkingSides.Set(placement, sides, CustomMarkingArt.West, CustomMarkingPlacement.Hair);
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            var ears = profile.WithCustomMarkings(new List<CustomMarking> { new(Hash, placement, sides) });
            var species = client.ResolveDependency<IPrototypeManager>().Index<SpeciesPrototype>(profile.Species);
            var doll = entMan.Spawn(species.DollPrototype, MapCoordinates.Nullspace);
            humanoids.LoadProfile(doll, ears);
            var sprite = entMan.GetComponent<SpriteComponent>(doll);

            var front = CustomMarkingSystem.LayerKey(0);
            var side = CustomMarkingSystem.OnSide(front, 1 << CustomMarkingArt.East | 1 << CustomMarkingArt.West);
            Assert.That(sprites.LayerMapTryGet((doll, sprite), front, out var under, false), Is.True);
            Assert.That(sprites.LayerMapTryGet((doll, sprite), side, out var over, false), Is.True);
            Assert.That(sprites.LayerMapTryGet((doll, sprite), HumanoidVisualLayers.Hair, out var hair, false), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(under, Is.LessThan(hair));
                Assert.That(over, Is.GreaterThan(hair));
                Assert.That(((SpriteComponent.Layer) sprite[under]).ActualRsi, Is.Not.SameAs(((SpriteComponent.Layer) sprite[over]).ActualRsi));
            });

            // Placed the same all round again, it is one layer.
            humanoids.LoadProfile(doll, profile.WithCustomMarkings(new List<CustomMarking> { new(Hash, CustomMarkingPlacement.Skin) }));
            Assert.That(sprites.LayerMapTryGet((doll, sprite), front, out _, false), Is.True);
            Assert.That(sprites.LayerMapTryGet((doll, sprite), side, out _, false), Is.False);
            entMan.DeleteEntity(doll);
        });

        await pair.CleanReturnAsync();
    }
}
