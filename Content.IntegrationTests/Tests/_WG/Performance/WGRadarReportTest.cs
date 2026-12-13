#nullable enable
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Drydock;
using Content.Server._Mono.Radar;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>A blip bolted to its ship is sent from its transform alone, the same as working it out in full.</summary>
[TestFixture]
[TestOf(typeof(RadarBlipSystem))]
public sealed class WGRadarReportTest
{
    [TestCase(0f, 0f)]
    [TestCase(90f, 0f)]
    [TestCase(180f, 35f)]
    public async Task BoltedBlipIsSentTheSame(float turned, float shipTurned)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var radar = server.System<RadarBlipSystem>();
            var xforms = server.System<SharedTransformSystem>();
            var physics = server.System<SharedPhysicsSystem>();
            DrydockTest.SetFloor(pair, map.Grid, 5);

            var blip = DrydockTest.SpawnAnchored(pair, map.Grid, "WallSolid", new Vector2i(3, 2));
            var xform = entMan.GetComponent<TransformComponent>(blip);
            xforms.SetLocalRotation(blip, Angle.FromDegrees(turned));
            xforms.SetWorldRotation(map.Grid, Angle.FromDegrees(shipTurned));
            physics.SetBodyType(map.Grid, BodyType.Dynamic);
            physics.SetLinearVelocity(map.Grid, new Vector2(30f, -12f));
            physics.SetAngularVelocity(map.Grid, 0.7f);
            Assert.That(xform.Anchored);

            var comp = entMan.EnsureComponent<RadarBlipComponent>(blip);
            var body = entMan.GetComponent<PhysicsComponent>(blip);
            var quick = new RadarBlipSystem.WGEntry(blip, comp, xform, body);
            var full = new RadarBlipSystem.WGEntry(blip, comp, xform, body);
            radar.WGWorkOut(quick);
            radar.WGWorkOut(full, bolted: false);

            Assert.Multiple(() =>
            {
                Assert.That(quick.Net, Is.EqualTo(entMan.GetNetEntity(blip)));
                Assert.That(quick.Coordinates, Is.EqualTo(full.Coordinates));
                Assert.That((quick.Velocity - full.Velocity).Length(), Is.LessThan(0.01f), $"Sent {quick.Velocity}, worked out {full.Velocity}.");
                Assert.That(quick.Rotation.EqualsApprox(full.Rotation, 0.001), $"Sent {quick.Rotation}, worked out {full.Rotation}.");
            });
        });

        await pair.CleanReturnAsync();
    }
}
