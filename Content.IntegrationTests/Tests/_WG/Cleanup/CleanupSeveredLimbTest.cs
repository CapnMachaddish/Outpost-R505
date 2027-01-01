#nullable enable
using System.Linq;
using Content.Server._Mono.Cleanup;
using Content.Server._WG.Augments;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Cleanup;

/// <summary>Space cleanup keeps a severed limb for the paid-for hardware anywhere on it, not only on the limb itself.</summary>
[TestFixture]
[TestOf(typeof(SpaceCleanupSystem))]
public sealed class CleanupSeveredLimbTest
{
    [Test]
    public async Task LimbKeptForItsFoot()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        var body = server.System<SharedBodySystem>();
        var space = server.System<SpaceCleanupSystem>();

        await server.WaitAssertion(() =>
        {
            var mob = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var leg = body.GetBodyChildrenOfType(mob, BodyPartType.Leg, symmetry: BodyPartSymmetry.Left).First();
            var foot = body.GetBodyChildrenOfType(mob, BodyPartType.Foot, symmetry: BodyPartSymmetry.Left).First();

            Assert.That(space.WGKept(leg.Id), Is.False, "A plain flesh leg is kept, so this test shows nothing.");

            entities.EnsureComponent<WGAugmentPaidComponent>(foot.Id);
            Assert.Multiple(() =>
            {
                Assert.That(space.WGKept(foot.Id), "A paid-for foot isn't kept.");
                Assert.That(space.WGKept(leg.Id), "A leg carrying a paid-for foot isn't kept.");
            });

            entities.DeleteEntity(mob);
        });

        await pair.CleanReturnAsync();
    }
}
