#nullable enable
using Content.Server._WG.Shuttles.Systems;
using Content.Server.Shuttles.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Shuttles;

/// <summary>A dock beside a conveyor belt shows in the cargo colour, whichever of the two came first.</summary>
[TestFixture]
[TestOf(typeof(WGCargoDockSystem))]
public sealed class CargoDockColorTest
{
    [Test]
    public async Task OnlyDocksBesideABeltAreMarked()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var maps = server.System<SharedMapSystem>();
            for (var x = 0; x < 12; x++)
                maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);

            var first = Spawn("AirlockShuttle", 0);
            Spawn("ConveyorBelt", 1);
            Assert.That(Shown(first), Is.EqualTo(WGCargoDockSystem.CargoColor), "A belt laid beside a dock marks it.");

            Spawn("ConveyorBelt", 5);
            Assert.That(Shown(Spawn("AirlockShuttle", 6)), Is.EqualTo(WGCargoDockSystem.CargoColor), "A dock built beside a belt is marked.");
            Assert.That(Shown(Spawn("AirlockShuttle", 10)), Is.EqualTo(new DockingComponent().RadarColor), "A dock with no belt keeps the usual colour.");
        });
        await pair.CleanReturnAsync();

        EntityUid Spawn(string proto, int x)
        {
            var uid = em.SpawnAttachedTo(proto, new EntityCoordinates(map.Grid.Owner, new System.Numerics.Vector2(x + 0.5f, 0.5f)));
            var xform = em.GetComponent<TransformComponent>(uid);
            Assert.That(xform.Anchored, Is.True, proto);
            return uid;
        }

        Color Shown(EntityUid dock) => em.GetComponent<DockingComponent>(dock).RadarColor;
    }
}
