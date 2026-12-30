#nullable enable
using System.IO;
using System.Linq;
using Content.Shared.Clothing.Components;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.LiveFixes;

/// <summary>
/// A suit's hood is kept when its ship or box is loaded, and restoring lost parts never doubles them on a new suit.
/// </summary>
[TestFixture]
public sealed class ToggleableClothingRepairTest
{
    private const string SuitProto = "ClothingOuterSuitRad";
    private const string HoodProto = "ClothingHeadHatHoodRad";

    /// <summary>A new suit ends up with one hood, from map init, and the repair adds none.</summary>
    [Test]
    public async Task NewSuitKeepsOneHood()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid suit = default;
        await server.WaitPost(() => suit = entMan.SpawnAttachedTo(SuitProto, map.GridCoords));
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ToggleableClothingComponent>(suit);
            Assert.That(comp.Container, Is.Not.Null);
            Assert.That(comp.Container!.ContainedEntities, Has.Count.EqualTo(1), "The suit doesn't hold exactly one hood.");

            var hoods = 0;
            var query = entMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out _, out var meta, out var xform))
            {
                if (meta.EntityPrototype?.ID == HoodProto && xform.MapID == map.MapId)
                    hoods++;
            }

            Assert.That(hoods, Is.EqualTo(1), "A second hood was spawned for a new suit.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The radiation hood exists, so no migration may delete it from a loaded ship.</summary>
    [Test]
    public async Task RadiationHoodIsNotMigratedAway()
    {
        await using var pair = await PoolManager.GetServerClient();
        var res = pair.Server.ResolveDependency<IResourceManager>();

        string text;
        using (var reader = new StreamReader(res.ContentFileRead(new ResPath("/migration.yml"))))
            text = reader.ReadToEnd();

        var mapped = text.Split('\n').Any(line => line.TrimStart().StartsWith($"{HoodProto}:"));
        Assert.That(mapped, Is.False, $"migration.yml maps {HoodProto}, which still exists, so loading a ship drops it.");

        await pair.CleanReturnAsync();
    }
}
