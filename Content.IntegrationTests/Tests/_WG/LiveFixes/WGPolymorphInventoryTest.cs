#nullable enable
using Content.Server.Polymorph.Systems;
using Content.Shared.Buckle;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.LiveFixes;

/// <summary>Polymorphs handle bodies with no inventory or buckle and release seated riders.</summary>
[TestFixture]
[TestOf(typeof(PolymorphSystem))]
public sealed class WGPolymorphInventoryTest
{
    /// <summary>A polybolt can transform and restore either mob without logging a missing component.</summary>
    [TestCase("MobSharkSalvage")]
    [TestCase("SojournMobRenderMalformed")]
    public async Task PolymorphAndRevertWithoutOptionalComponents(string prototype)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var polymorph = entMan.System<PolymorphSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var original = entMan.Spawn(prototype, new MapCoordinates(0, 0, map.MapId));
            var human = polymorph.PolymorphEntity(original, "TestHumanMorph");
            Assert.That(human, Is.Not.Null);
            Assert.That(polymorph.Revert(human!.Value), Is.EqualTo(original));
            entMan.DeleteEntity(original);
        });

        // A logged error fails the clean return.
        await pair.CleanReturnAsync();
    }

    /// <summary>A seated character leaves the chair before the original body is put away.</summary>
    [Test]
    public async Task PolymorphUnbucklesRider()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var buckle = server.System<SharedBuckleSystem>();
        EntityUid rider = default;
        await server.WaitAssertion(() =>
        {
            rider = server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var chair = server.EntMan.SpawnAttachedTo("Chair", map.GridCoords);
            Assert.That(buckle.TryBuckle(rider, rider, chair), Is.True);
        });

        // Allow the chair's unbuckle delay to expire.
        await server.WaitRunTicks(pair.SecondsToTicks(0.5f));
        await server.WaitAssertion(() =>
        {
            Assert.That(buckle.IsBuckled(rider), Is.True);
            var polymorph = server.System<PolymorphSystem>();
            var human = polymorph.PolymorphEntity(rider, "TestHumanMorph");
            Assert.That(human, Is.Not.Null);
            Assert.That(buckle.IsBuckled(rider), Is.False);
            Assert.That(polymorph.Revert(human!.Value), Is.EqualTo(rider));
        });
        await pair.CleanReturnAsync();
    }
}
