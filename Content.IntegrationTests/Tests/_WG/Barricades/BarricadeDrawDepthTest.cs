#nullable enable
using Content.Client._WG.Barricades;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.IntegrationTests.Tests._WG.Barricades;

/// <summary>A folding barricade facing south covers mobs while it is up and lies under them while it is down (report 2634).</summary>
[TestFixture]
[TestOf(typeof(RotationDrawDepthSystem))]
public sealed class BarricadeDrawDepthTest
{
    [Test]
    public async Task FoldedBarricadeLiesUnderMobs()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();

        EntityUid barricade = default;
        await server.WaitPost(() =>
        {
            var viewer = server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player, viewer);
            barricade = server.EntMan.SpawnAttachedTo("CMBarricadeMetalDoor", map.GridCoords);
            server.System<SharedTransformSystem>().SetLocalRotation(barricade, Angle.Zero);
        });
        await pair.RunTicksSync(10);

        Assert.That(await Depth(DoorState.Closed), Is.GreaterThan((int) DrawDepth.Mobs), "Standing, it covers mobs.");

        await server.WaitAssertion(() => Assert.That(server.System<SharedDoorSystem>().SetState(barricade, DoorState.Open), Is.True));
        await pair.RunTicksSync(10);

        Assert.That(await Depth(DoorState.Open), Is.LessThan((int) DrawDepth.DeadMobs), "Folded, it lies under everybody.");

        await pair.CleanReturnAsync();

        async Task<int> Depth(DoorState state)
        {
            var depth = 0;
            await client.WaitAssertion(() =>
            {
                var uid = client.EntMan.GetEntity(server.EntMan.GetNetEntity(barricade));
                Assert.That(client.EntMan.GetComponent<DoorComponent>(uid).State, Is.EqualTo(state));
                client.System<RotationDrawDepthSystem>().FrameUpdate(0f);
                depth = client.EntMan.GetComponent<SpriteComponent>(uid).DrawDepth;
            });
            return depth;
        }
    }
}
