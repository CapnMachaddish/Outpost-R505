#nullable enable
using Content.IntegrationTests.Tests._WG.Cyborgs;
using Content.Server._WG.AiCoreCell;
using Content.Shared._WG.AiCoreCell;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.AiCoreCell;

/// <summary>An AI keeps its name, and its view, while its core is without a cell.</summary>
[TestFixture]
[TestOf(typeof(SharedStationAiSystem))]
public sealed class WGAiCoreNameTest
{
    private const string AiName = "Testing Designation";

    /// <summary>Taking the cell out of a core isn't taking the AI out.</summary>
    [Test]
    public async Task CellOutKeepsTheNameTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var brain = WGAiTestHelpers.SpawnAi(entMan, map.GridCoords);
            var core = entMan.GetComponent<TransformComponent>(brain).ParentUid;
            entMan.System<MetaDataSystem>().SetEntityName(brain, AiName);
            Assert.That(Name(entMan, core), Is.EqualTo(AiName), "Precondition: the core has its AI's name.");
            var eye = entMan.GetComponent<StationAiCoreComponent>(core).RemoteEntity;
            Assert.That(eye, Is.Not.Null);

            var containers = entMan.System<SharedContainerSystem>();
            var cell = entMan.System<WGAiCoreCellSystem>().CellOf(core)!.Value;
            Assert.That(containers.Remove(cell.Owner, containers.GetContainer(core, WGAiCoreCellComponent.Slot)), Is.True);

            Assert.That(Name(entMan, brain), Is.EqualTo(AiName), "Taking the cell out renamed the AI.");
            Assert.That(Name(entMan, core), Is.EqualTo(AiName), "Taking the cell out renamed the core.");
            Assert.That(entMan.GetComponent<StationAiCoreComponent>(core).RemoteEntity, Is.EqualTo(eye), "Taking the cell out took the AI's eye away.");

            // The AI itself leaving still gives the core its own name back.
            Assert.That(containers.Remove(brain, containers.GetContainer(core, StationAiCoreComponent.Container), force: true), Is.True);
            Assert.That(Name(entMan, core), Is.Not.EqualTo(AiName), "An empty core goes by the name of the AI it had.");
            Assert.That(Name(entMan, brain), Is.EqualTo(AiName));
        });
        await pair.CleanReturnAsync();
    }

    private static string Name(IEntityManager entMan, EntityUid uid)
    {
        return entMan.GetComponent<MetaDataComponent>(uid).EntityName;
    }
}
