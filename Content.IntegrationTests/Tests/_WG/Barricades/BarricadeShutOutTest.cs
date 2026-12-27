#nullable enable
using Content.Shared._WG.Barricades;
using Content.Shared.Doors.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Barricades;

/// <summary>The Remade can't fold a barricade out of their way as a person can (report 2663).</summary>
[TestFixture]
[TestOf(typeof(BarricadeAnchorSystem))]
public sealed class BarricadeShutOutTest
{
    [Test]
    public async Task RemadeCantOpenFoldingBarricades()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var doors = server.System<SharedDoorSystem>();
            var barricades = server.System<BarricadeAnchorSystem>();
            var human = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            var remade = em.SpawnAttachedTo("WGRemadeSlasher", map.GridCoords);

            Assert.Multiple(() =>
            {
                foreach (var id in new[] { "CMBarricadeMetalDoor", "CMBarricadePlasteelDoor" })
                {
                    var barricade = em.SpawnAttachedTo(id, map.GridCoords);
                    Assert.That(barricades.ShutsOut(barricade, remade), Is.True, id);
                    Assert.That(doors.CanOpen(barricade, user: remade), Is.False, $"A Remade opens {id}.");
                    Assert.That(doors.CanOpen(barricade, user: human), Is.True, $"A person can't open {id}.");
                }
            });

            var airlock = em.SpawnAttachedTo("AirlockGlass", map.GridCoords);
            Assert.That(barricades.ShutsOut(airlock, remade), Is.False, "Real doors are left to their own rules.");
        });

        await pair.CleanReturnAsync();
    }
}
