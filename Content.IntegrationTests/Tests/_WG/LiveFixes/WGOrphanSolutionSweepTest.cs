#nullable enable
using Content.Server._WG.LiveFixes;
using Content.Shared.Chemistry.Components.SolutionManager;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.LiveFixes;

/// <summary>A solution entity whose owner is gone is swept away; one whose owner is alive is kept.</summary>
[TestFixture]
[TestOf(typeof(WGOrphanSolutionSweepSystem))]
public sealed class WGOrphanSolutionSweepTest
{
    [Test]
    public async Task OrphanedSolutionsAreDeleted()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid beaker = default, kept = default, orphan = default;

        await server.WaitAssertion(() =>
        {
            beaker = entMan.SpawnEntity("Beaker", new MapCoordinates(0, 0, map.MapId));
            var owner = entMan.SpawnEntity(null, new MapCoordinates(0, 0, map.MapId));
            kept = Solution(beaker);
            orphan = Solution(owner);
            entMan.DeleteEntity(owner);

            Assert.That(entMan.System<WGOrphanSolutionSweepSystem>().Sweep(), Is.GreaterThanOrEqualTo(1));
        });
        await pair.RunTicksSync(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(orphan), Is.True, "A solution whose owner is gone was kept.");
            Assert.That(entMan.Deleted(kept), Is.False, "A solution whose owner is alive was deleted.");
            entMan.DeleteEntity(kept);
            entMan.DeleteEntity(beaker);
        });

        await pair.CleanReturnAsync();

        // A loose solution entity, as one left outside its owner's container would be.
        EntityUid Solution(EntityUid owner)
        {
            var uid = entMan.SpawnEntity(null, new MapCoordinates(5, 0, map.MapId));
            var solution = entMan.AddComponent<ContainedSolutionComponent>(uid);
#pragma warning disable RA0002 // The test points the solution at its owner directly.
            solution.Container = owner;
            solution.ContainerName = "test";
#pragma warning restore RA0002
            return uid;
        }
    }
}
