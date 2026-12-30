using System.Linq;
using Content.Shared._WG.Species;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Species;

/// <summary>A hardsuit helmet covers the hair of every playable species that grows it (report 2969).</summary>
[TestFixture]
public sealed class HelmetHairTest
{
    private const string Helmet = "ClothingHeadHelmetHardsuitBasic";

    [Test]
    public async Task HelmetHidesHairTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var protos = server.ResolveDependency<IPrototypeManager>();
        var markings = server.ResolveDependency<MarkingManager>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var inventory = entMan.System<InventorySystem>();
            var haired = protos.EnumeratePrototypes<SpeciesPrototype>()
                .Where(s => s.RoundStart && MismatchedPartsRules.IsNative(MarkingCategories.Hair, s.ID, markings, protos))
                .OrderBy(s => s.ID)
                .ToList();

            Assert.Multiple(() =>
            {
                Assert.That(haired.Select(s => s.ID), Does.Contain("Feroxi").And.Contain("Reptilian"));

                foreach (var species in haired)
                {
                    foreach (var body in new[] { species.Prototype, species.DollPrototype })
                    {
                        var mob = entMan.Spawn(body, map.MapCoords);
                        var helmet = entMan.Spawn(Helmet, map.MapCoords);
                        var humanoid = entMan.GetComponent<HumanoidAppearanceComponent>(mob);

                        Assert.That(inventory.TryEquip(mob, helmet, "head", silent: true, force: true), Is.True, $"{body} can't wear a helmet.");
                        Assert.That(humanoid.HiddenLayers.Keys, Does.Contain(HumanoidVisualLayers.Hair), $"{body}: hair shows through the helmet.");

                        Assert.That(inventory.TryUnequip(mob, "head", silent: true, force: true), Is.True);
                        Assert.That(humanoid.HiddenLayers.Keys, Does.Not.Contain(HumanoidVisualLayers.Hair), $"{body}: hair stays hidden.");

                        entMan.DeleteEntity(helmet);
                        entMan.DeleteEntity(mob);
                    }
                }
            });
        });

        await pair.CleanReturnAsync();
    }
}
