#nullable enable
using Content.Server.Polymorph.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.LiveFixes;

/// <summary>
/// A polymorph that transfers the inventory, cast on a body that has none (a polybolted shark), and its revert, log no
/// error. The spawn-all test caught it whenever a polybolt flew into a mob.
/// </summary>
[TestFixture]
[TestOf(typeof(PolymorphSystem))]
public sealed class WGPolymorphInventoryTest
{
    [Test]
    public async Task PolymorphOfABodyWithNoInventoryLogsNoError()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var polymorph = entMan.System<PolymorphSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var shark = entMan.SpawnEntity("MobSharkSalvage", new MapCoordinates(0, 0, map.MapId));
            var human = polymorph.PolymorphEntity(shark, "TestHumanMorph");
            Assert.That(human, Is.Not.Null, "The shark did not polymorph.");
            Assert.That(polymorph.Revert(human!.Value), Is.EqualTo(shark), "The human did not revert to the shark.");
            entMan.DeleteEntity(shark);
        });

        // A logged error fails the clean return.
        await pair.CleanReturnAsync();
    }
}
