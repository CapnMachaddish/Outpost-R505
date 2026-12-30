using System.Collections.Generic;
using Content.Shared.Research.Components;
using Content.Shared.Research.Prototypes;
using Content.Shared.Research.TechnologyDisk.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Prototypes;

/// <summary>Research saved with a technology or recipe that was since removed loads with the ones that took its place.</summary>
[TestFixture]
public sealed class WGLegacyResearchTest
{
    [Test]
    public async Task RemovedIdsAreResolved()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var saved = entMan.SpawnAttachedTo(null, map.GridCoords);
            var database = new TechnologyDatabaseComponent();
            var disk = new TechnologyDiskComponent();
#pragma warning disable RA0002 // What a save made before the ids were removed holds.
            database.UnlockedTechnologies.AddRange(new[] { "UniversalMaterialResearchT1", "UniversalMaterialResearchT2", "UniversalPlastitaniumCore" });
            database.UnlockedRecipes.AddRange(new[] { "Magazine556x45mmPlasteelAP", "AmmoBox556x45mmUranium" });
            disk.Recipes = new List<ProtoId<LatheRecipePrototype>> { "AmmoBox9x19mmPlasteelAP" };
#pragma warning restore RA0002
            entMan.AddComponent(saved, database);
            entMan.AddComponent(saved, disk);

            Assert.Multiple(() =>
            {
                Assert.That(database.UnlockedTechnologies, Is.EqualTo(new[] { "UniversalMaterialResearchT1", "UniversalMaterialResearchT2" }));
                Assert.That(database.UnlockedRecipes, Is.EqualTo(new[] { "Magazine556x45mmFMJ", "AmmoBox556x45mmUranium" }));
                Assert.That(disk.Recipes, Has.Count.EqualTo(1));
                Assert.That(disk.Recipes![0].Id, Is.EqualTo("AmmoBox9x19mmFMJ"));
            });
        });

        await pair.CleanReturnAsync();
    }
}
